"""Threaded TCP client for the pygame UI (and tests). Non-blocking from the caller's side:
construct, `send()` immediately (queued until connected), and `poll()` once per frame."""
from __future__ import annotations

import os
import queue
import socket
import ssl
import threading

from .protocol import MAX_LINE, PROTOCOL, ProtocolError, decode, encode


def parse_address(text: str, default_port=7777) -> tuple[str, int]:
    return parse_server(text)[:2]


def parse_server(text: str, default_port=7777) -> tuple[str, int, bool]:
    """'host', 'host:port' or 'tls://host[:port]' -> (host, port, use_tls)."""
    text = (text or "").strip()
    tls = text.lower().startswith("tls://")
    if tls:
        text = text[6:]
    if not text:
        raise ValueError("Enter a server address")
    host, sep, port = text.rpartition(":")
    if not sep:
        return text, default_port, tls
    if not port.isdigit() or not 0 < int(port) < 65536:
        raise ValueError("Bad port")
    return host or "127.0.0.1", int(port), tls


def tls_context() -> ssl.SSLContext:
    """Verifying client context. NAIJA_CA_FILE trusts a private/self-signed server certificate."""
    ctx = ssl.create_default_context(cafile=os.environ.get("NAIJA_CA_FILE") or None)
    ctx.minimum_version = ssl.TLSVersion.TLSv1_2
    return ctx


def connect_socket(host: str, port: int, tls: bool, timeout: float) -> socket.socket:
    sock = socket.create_connection((host, port), timeout=timeout)
    if tls:
        try:
            sock = tls_context().wrap_socket(sock, server_hostname=host)
        except (ssl.SSLError, OSError):
            sock.close(); raise
    sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
    return sock


class NetClient:
    def __init__(self, host: str, port: int, name: str = "Player", connect_timeout: float = 4.0,
                 token: str | None = None, tls: bool = False):
        self.host, self.port, self.name, self.tls = host, port, name, tls
        self.inbox: "queue.Queue[dict]" = queue.Queue()
        self.connected = False
        self.closed = False
        self._sock: socket.socket | None = None
        self._lock = threading.RLock()
        hello = {"t": "hello", "name": name, "v": PROTOCOL}
        if token:
            hello["token"] = token
        self._pending: list[bytes] = [encode(hello)]
        self._timeout = connect_timeout
        self._thread = threading.Thread(target=self._run, daemon=True)
        self._thread.start()

    # ---- public
    def send(self, msg: dict):
        data = encode(msg)
        with self._lock:
            if not self.connected:
                if not self.closed:
                    self._pending.append(data)
                return
            try:
                self._sock.sendall(data)
            except OSError:
                self._finish("Connection lost")

    def poll(self) -> list[dict]:
        out = []
        while True:
            try:
                out.append(self.inbox.get_nowait())
            except queue.Empty:
                return out

    def close(self):
        self._finish("closed", notify=False)

    # ---- internals
    def _finish(self, reason: str, notify=True):
        with self._lock:
            if self.closed:
                return
            self.closed, self.connected = True, False
            sock = self._sock
        if sock:
            try: sock.shutdown(socket.SHUT_RDWR)
            except OSError: pass
            try: sock.close()
            except OSError: pass
        if notify:
            self.inbox.put({"t": "disconnected", "reason": reason})

    def _run(self):
        try:
            sock = connect_socket(self.host, self.port, self.tls, self._timeout)
        except OSError as e:
            self._finish(f"Could not connect to {self.host}:{self.port} ({e.strerror or e})")
            return
        sock.settimeout(None)
        with self._lock:
            if self.closed:
                sock.close(); return
            self._sock = sock
            self.connected = True
            try:
                for data in self._pending:
                    sock.sendall(data)
            except OSError:
                pass
            self._pending.clear()
        buf = b""
        try:
            while True:
                chunk = sock.recv(65536)
                if not chunk:
                    break
                buf += chunk
                while b"\n" in buf:
                    line, buf = buf.split(b"\n", 1)
                    if line.strip():
                        try:
                            self.inbox.put(decode(line))
                        except ProtocolError:
                            pass
                if len(buf) > MAX_LINE:
                    break
        except OSError:
            pass
        self._finish("Disconnected from server")
