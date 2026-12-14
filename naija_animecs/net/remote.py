"""Client side of accounts: a blocking request/response connection and a Profile that mirrors the server's copy.

`RemoteProfile` has the same interface as the local `SaveData`, so the shop, deck builder and story map work
on either. Mutations that matter (packs, selling, deck switching) are server RPCs; the server decides and the
reply replaces the local copy. Deck *edits* are applied locally at once and sent after a short pause or when
the player leaves the screen, so clicking cards doesn't wait on the network."""
from __future__ import annotations

import socket
import time
from typing import Optional

from ..profile import Profile, ProfileError
from .client import connect_socket, parse_server
from .protocol import MAX_LINE, PROTOCOL, ProtocolError, decode, encode

REQUEST_TIMEOUT = 5.0
FLUSH_AFTER = 0.6          # seconds of quiet before pending deck edits are sent


class RemoteError(ProfileError):
    """The server refused a request, or couldn't be reached (message is safe to show)."""
    def __init__(self, msg, fatal=False):
        super().__init__(msg)
        self.fatal = fatal      # True: the session is gone (expired token / logged out elsewhere)


class AccountClient:
    def __init__(self, server: str, timeout: float = REQUEST_TIMEOUT):
        self.host, self.port, self.tls = parse_server(server)
        self.server = server
        self.timeout = timeout
        self.token: Optional[str] = None
        self.username: Optional[str] = None
        self._sock: Optional[socket.socket] = None
        self._rf = None
        self.welcome: dict = {}

    # ---------------------------------------------------------------- connection
    @property
    def is_open(self) -> bool:
        return self._sock is not None

    def close(self):
        rf, sock, self._rf, self._sock = self._rf, self._sock, None, None
        for obj in (rf, sock):
            try:
                if obj: obj.close()
            except OSError:
                pass

    def _open(self):
        try:
            self._sock = connect_socket(self.host, self.port, self.tls, self.timeout)
            self._sock.settimeout(self.timeout)
            self._rf = self._sock.makefile("rb")
        except OSError as e:
            self.close()
            raise RemoteError(f"Could not reach {self.host}:{self.port} ({getattr(e, 'strerror', None) or e})")
        hello = {"t": "hello", "v": PROTOCOL, "name": self.username or "Player"}
        if self.token:
            hello["token"] = self.token
        self.welcome = self._call(hello, ("welcome",))
        if self.token and self.welcome.get("auth") != "ok":
            self.close()
            self.token = None
            raise RemoteError("Your session expired - please log in again", fatal=True)

    def _send(self, msg: dict):
        try:
            self._sock.sendall(encode(msg))
        except OSError:
            self.close()
            raise RemoteError("Connection to the server was lost")

    def _recv(self) -> dict:
        try:
            line = self._rf.readline(MAX_LINE + 1)
        except (OSError, ValueError):
            self.close()
            raise RemoteError("Server not responding")
        if not line:
            self.close()
            raise RemoteError("Connection to the server was lost")
        try:
            return decode(line)
        except ProtocolError:
            self.close()
            raise RemoteError("Bad reply from the server")

    def _call(self, msg: dict, expect: tuple) -> dict:
        self._send(msg)
        while True:
            m = self._recv()
            if m["t"] == "loggedout":
                self.token = None
                self.close()
                raise RemoteError(m.get("reason") or "Logged out", fatal=True)
            if m["t"] == "error":
                raise RemoteError(str(m.get("msg", "Server error")))
            if m["t"] in expect:
                return m
            # anything else (notices, pongs) isn't an answer to this request: skip it

    def request(self, msg: dict, expect: tuple) -> dict:
        if not self.is_open:
            self._open()
        return self._call(msg, expect)

    # ---------------------------------------------------------------- account calls
    def authenticate(self, kind: str, username: str, password: str) -> dict:
        """kind: 'login' | 'register'. Returns the server's `auth` message (token + profile)."""
        self.close(); self.token = None; self.username = username
        self._open()
        m = self._call({"t": kind, "username": username, "password": password}, ("auth",))
        self.token, self.username = m["token"], m["username"]
        return m

    def resume(self, token: str, username: str) -> dict:
        self.close(); self.token, self.username = token, username
        self._open()
        return self.request({"t": "profile"}, ("profile",))

    def logout(self):
        try:
            if self.is_open and self.token:
                self._call({"t": "logout"}, ("loggedout",))
        except RemoteError:
            pass
        self.token = None
        self.close()

    def change_password(self, old: str, new: str):
        m = self.request({"t": "passwd", "old": old, "new": new}, ("auth",))
        self.token = m["token"]
        return m


class RemoteProfile(Profile):
    def __init__(self, client: AccountClient, data: dict):
        super().__init__()
        self.client = client
        self.username = client.username or ""
        self.apply(data)
        self._dirty: dict[int, float] = {}       # deck slot -> time of last local edit
        self.last_error = ""

    @property
    def token(self) -> Optional[str]:
        return self.client.token

    def _rpc(self, msg: dict, expect: tuple) -> dict:
        self.flush()
        m = self.client.request(msg, expect)
        if "profile" in m:
            self.apply(m["profile"])
        return m

    # ---- authoritative operations (server decides)
    def buy_pack(self, key: str, rng=None) -> list[str]:
        return self._rpc({"t": "buy_pack", "pack": key}, ("pack",))["cards"]

    def sell_extras(self) -> int:
        return self._rpc({"t": "sell_extras"}, ("sold",))["coins"]

    def new_deck(self) -> int:
        self._rpc({"t": "deck_new"}, ("profile",))
        return len(self.decks) - 1

    def delete_deck(self, i: int):
        self._rpc({"t": "deck_delete", "i": i}, ("profile",))

    def set_active(self, i: int, require_legal: bool = True):
        self._rpc({"t": "deck_active", "i": i}, ("profile",))

    def auto_fill(self, i: int):
        self._rpc({"t": "deck_auto", "i": i}, ("profile",))

    def refresh(self):
        self._rpc({"t": "profile"}, ("profile",))

    # ---- deck edits: local first, synced shortly after
    def set_deck(self, i: int, cards: list[str], name: Optional[str] = None, strict: bool = True):
        super().set_deck(i, cards, name, strict=True)
        self._dirty[i] = time.monotonic()

    def flush(self):
        """Send pending deck edits now. On failure the server's copy wins (the edit is dropped)."""
        pending, self._dirty = self._dirty, {}
        for i in sorted(pending):
            if i >= len(self.decks):
                continue
            d = self.decks[i]
            try:
                m = self.client.request({"t": "deck_set", "i": i, "cards": d["cards"], "name": d["name"]}, ("profile",))
                self.apply(m["profile"])
            except RemoteError as e:
                self.last_error = str(e)
                try:
                    self.apply(self.client.request({"t": "profile"}, ("profile",))["profile"])
                except RemoteError:
                    pass
                raise

    def tick(self):
        """Call each frame: sends deck edits once the player pauses. Errors are kept in `last_error`."""
        if self._dirty and time.monotonic() - max(self._dirty.values()) > FLUSH_AFTER:
            try:
                self.flush()
            except RemoteError:
                pass
