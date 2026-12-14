"""Authoritative game server. Run standalone:

    python -m naija_animecs.net.server --host 0.0.0.0 --port 7777

or embedded inside the game client ("Host a game"). The server owns the Game object; clients only
send actions, which are validated by the engine itself, and receive per-player views (opponent hands
stay hidden). Deck LEGALITY is checked (12 cards, max 2 copies, rarity caps); card OWNERSHIP is not,
because collections live in local save files (see README)."""
from __future__ import annotations

import argparse
import asyncio
import logging
import random
import string
import threading
import time
from typing import Optional

from .. import ai, economy
from ..engine import Game, GameError, Mode, Player, apply_action, build_deck
from ..roster import CARDS
from .protocol import (MAX_LINE, MODES, PROTOCOL, SEATS, ProtocolError, clean_name, decode, encode, view_of)

log = logging.getLogger("naija.server")
ALL_OWNED = {c: 99 for c in CARDS}      # legality check only (see module docstring)
CODE_CHARS = "".join(c for c in string.ascii_uppercase if c not in "IO")
IDLE_TIMEOUT = 600
MAX_MSGS_PER_SEC = 40


class Conn:
    def __init__(self, reader, writer, cid):
        self.reader, self.writer, self.cid = reader, writer, cid
        self.name = ""
        self.hello = False
        self.room: Optional["Room"] = None
        self.seat: Optional[int] = None
        self.queue_mode: Optional[Mode] = None
        self.deck: list[str] = []
        self.timeouts = 0
        self.alive = True
        self._window = (0.0, 0)
        self.max_rate = MAX_MSGS_PER_SEC

    async def send(self, msg: dict):
        if not self.alive:
            return
        try:
            self.writer.write(encode(msg))
            await self.writer.drain()
        except (ConnectionError, OSError, RuntimeError):
            self.alive = False

    def rate_ok(self) -> bool:
        now = time.monotonic()
        start, n = self._window
        if now - start > 1.0:
            self._window = (now, 1); return True
        self._window = (start, n + 1)
        return n + 1 <= self.max_rate


def validate_deck(ids) -> list[str]:
    if not isinstance(ids, list) or not all(isinstance(c, str) for c in ids):
        raise GameError("Deck must be a list of card ids")
    errs = economy.check_deck(ids, ALL_OWNED)
    if errs:
        raise GameError("Illegal deck: " + errs[0])
    return ids


class Room:
    def __init__(self, server: "Server", code: str, mode: Mode, host: Conn):
        self.server, self.code, self.mode = server, code, mode
        self.seats: list[Optional[Conn]] = [None] * SEATS[mode]
        self.host = host
        self.state = "lobby"          # lobby -> playing -> done
        self.game: Optional[Game] = None
        self.task: Optional[asyncio.Task] = None
        self.lock = asyncio.Lock()
        self.wake = asyncio.Event()
        self.log_sent = 0

    # ---- membership
    def humans(self) -> list[Conn]:
        return [c for c in self.seats if c is not None]

    def add(self, conn: Conn) -> bool:
        for i, s in enumerate(self.seats):
            if s is None:
                self.seats[i] = conn; conn.seat = i; conn.room = self; return True
        return False

    def team_of_seat(self, i: int) -> int:
        return i % 2 if self.mode is Mode.TEAMS else i

    def lobby_msg(self, conn: Conn) -> dict:
        return {"t": "room", "code": self.code, "mode": self.mode.value, "you": conn.seat,
                "host": self.seats.index(self.host) if self.host in self.seats else -1,
                "seats": [{"name": c.name if c else None, "team": self.team_of_seat(i)} for i, c in enumerate(self.seats)]}

    async def broadcast_lobby(self):
        for c in self.humans():
            await c.send(self.lobby_msg(c))

    async def notice(self, text: str):
        for c in self.humans():
            await c.send({"t": "notice", "msg": text})

    async def remove(self, conn: Conn, reason: str = "left"):
        if conn not in self.seats:
            return
        seat = conn.seat
        if self.state == "lobby":
            self.seats[seat] = None
            conn.room, conn.seat = None, None
            if not self.humans():
                self.server.drop_room(self); return
            if conn is self.host:
                self.host = self.humans()[0]
            await self.broadcast_lobby()
        else:
            # mid-game: a bot takes over the seat; the game goes on for everyone else
            conn.room = None
            self.seats[seat] = None
            if self.game and not self.game.over:
                self.game.players[seat].is_ai = True
                self.game.players[seat].name += " (bot)"
                await self.notice(f"{conn.name} {reason}; a bot took over.")
                self.wake.set()
            if not self.humans():
                self.server.drop_room(self)

    # ---- starting
    async def start(self, fill_bots: bool):
        if self.state != "lobby":
            raise GameError("Game already started")
        if not self.humans():
            raise GameError("Nobody in room")
        if None in self.seats and not fill_bots:
            raise GameError("Room isn't full - wait for players or fill with bots")
        rng = random.Random()
        players, bots = [], 0
        for i, c in enumerate(self.seats):
            if c is None:
                bots += 1
                players.append(Player(i, f"Bot {bots}", self.team_of_seat(i), build_deck(rng), is_ai=True))
            else:
                players.append(Player(i, c.name, self.team_of_seat(i), [CARDS[x] for x in c.deck]))
        self.game = Game(players, rng.randrange(1 << 30))
        self.state = "playing"
        self.log_sent = 0
        self._deadline = time.monotonic() + self.server.turn_secs
        for c in self.humans():
            c.timeouts = 0
            await c.send({"t": "start", "seat": c.seat, "view": view_of(self.game, c.seat),
                          "log": self._new_log(), "turn_secs": self.server.turn_secs, "mode": self.mode.value})
        self.log_sent = len(self.game.log)
        self.task = asyncio.create_task(self._run())

    def _new_log(self) -> list[str]:
        out = self.game.log[self.log_sent:]
        return list(out)

    async def _broadcast_state(self, src=None, by=None, act=None, left=None):
        new = self._new_log()
        self.log_sent = len(self.game.log)
        kind = "over" if self.game.over else "state"
        for c in self.humans():
            msg = {"t": kind, "view": view_of(self.game, c.seat), "log": new, "src": src, "by": by, "act": act,
                   "left": left}
            if self.game.over:
                msg["winner"] = self.game.winner_team
                msg["you_won"] = self.game.players[c.seat].team == self.game.winner_team
            await c.send(msg)

    # ---- play
    async def action(self, conn: Conn, msg: dict):
        if self.state != "playing" or conn.seat is None:
            raise GameError("No game in progress")
        async with self.lock:
            g = self.game
            if g.over or g.active.pid != conn.seat:
                raise GameError("Not your turn")
            f = apply_action(g, msg)
            conn.timeouts = 0
            await self._broadcast_state(src=f.uid if (f and msg.get("a") == "move") else None, by=conn.seat, act=msg.get("a"),
                                        left=self._left())
        self.wake.set()

    def _left(self) -> float:
        return max(0.0, self._deadline - time.monotonic())

    async def _run(self):
        g = self.game
        turn_seen = -1
        self._deadline = time.monotonic() + self.server.turn_secs
        try:
            while not g.over:
                if g.turn_no != turn_seen:
                    turn_seen = g.turn_no
                    self._deadline = time.monotonic() + self.server.turn_secs
                p = g.active
                if p.is_ai:
                    await asyncio.sleep(self.server.bot_delay)
                    async with self.lock:
                        if g.over or not g.active.is_ai or g.active is not p:
                            continue
                        act = ai.next_action(g)
                        try:
                            f = apply_action(g, act)
                        except GameError:
                            g.end_turn(); act, f = {"a": "end"}, None
                        await self._broadcast_state(src=f.uid if (f and act["a"] == "move") else None, by=p.pid,
                                                    act=act["a"], left=self._left())
                    continue
                self.wake.clear()
                remaining = self._deadline - time.monotonic()
                try:
                    await asyncio.wait_for(self.wake.wait(), timeout=max(0.01, remaining))
                except asyncio.TimeoutError:
                    async with self.lock:
                        if g.over or g.active is not p or g.turn_no != turn_seen:
                            continue
                        c = self.seats[p.pid]
                        g.end_turn()
                        if c:
                            c.timeouts += 1
                            await self.notice(f"{p.name} ran out of time.")
                            if c.timeouts >= 3:
                                p.is_ai = True; p.name += " (bot)"
                                await self.notice(f"{c.name} is AFK; a bot took over.")
                                self.seats[p.pid] = None; c.room = None
                                await c.send({"t": "left", "reason": "AFK: removed from the match"})
                        await self._broadcast_state(by=p.pid, act="timeout", left=self.server.turn_secs)
        except asyncio.CancelledError:
            raise
        except Exception:
            log.exception("room %s crashed", self.code)
            await self.notice("Server error: match aborted.")
        finally:
            self.state = "done"
            await asyncio.sleep(0.2)
            for c in list(self.humans()):
                c.room, c.seat = None, None
            self.server.drop_room(self)


class Server:
    def __init__(self, host="127.0.0.1", port=7777, turn_secs=60.0, bot_delay=0.8, max_clients=200, max_rooms=100,
                 max_msgs_per_sec=MAX_MSGS_PER_SEC):
        self.max_msgs_per_sec = max_msgs_per_sec
        self.host, self.port = host, port
        self.turn_secs, self.bot_delay = turn_secs, bot_delay
        self.max_clients, self.max_rooms = max_clients, max_rooms
        self.rooms: dict[str, Room] = {}
        self.queues: dict[Mode, list[Conn]] = {m: [] for m in Mode}
        self.conns: set[Conn] = set()
        self._cid = 0
        self._srv: Optional[asyncio.base_events.Server] = None

    async def start(self):
        self._srv = await asyncio.start_server(self._handle, self.host, self.port, limit=MAX_LINE)
        self.port = self._srv.sockets[0].getsockname()[1]
        log.info("listening on %s:%s", self.host, self.port)

    async def stop(self):
        for r in list(self.rooms.values()):
            if r.task: r.task.cancel()
        for c in list(self.conns):
            c.alive = False
            try: c.writer.close()
            except Exception: pass
        if self._srv:
            self._srv.close()
            await self._srv.wait_closed()

    def drop_room(self, room: Room):
        self.rooms.pop(room.code, None)
        if room.task and not room.task.done() and room.task is not asyncio.current_task():
            room.task.cancel()

    def _new_code(self) -> str:
        while True:
            code = "".join(random.choice(CODE_CHARS) for _ in range(4))
            if code not in self.rooms:
                return code

    # ---- connection lifecycle
    async def _handle(self, reader, writer):
        if len(self.conns) >= self.max_clients:
            writer.close(); return
        self._cid += 1
        conn = Conn(reader, writer, self._cid)
        conn.max_rate = self.max_msgs_per_sec
        self.conns.add(conn)
        try:
            while conn.alive:
                try:
                    line = await asyncio.wait_for(reader.readline(), IDLE_TIMEOUT)
                except (asyncio.TimeoutError, ValueError, asyncio.LimitOverrunError):
                    break
                if not line:
                    break
                if not conn.rate_ok():
                    await conn.send({"t": "error", "msg": "Too many messages"}); break
                try:
                    msg = decode(line)
                except ProtocolError as e:
                    await conn.send({"t": "error", "msg": str(e)}); continue
                try:
                    await self._dispatch(conn, msg)
                except GameError as e:
                    await conn.send({"t": "error", "msg": str(e)})
                except Exception:
                    log.exception("handler error")
                    await conn.send({"t": "error", "msg": "Server error"})
        except (ConnectionError, OSError):
            pass
        finally:
            await self._disconnect(conn)

    async def _disconnect(self, conn: Conn):
        conn.alive = False
        self.conns.discard(conn)
        self._unqueue(conn)
        if conn.room:
            await conn.room.remove(conn, "disconnected")
        try:
            conn.writer.close()
        except Exception:
            pass

    def _unqueue(self, conn: Conn):
        if conn.queue_mode is not None:
            q = self.queues[conn.queue_mode]
            if conn in q: q.remove(conn)
            conn.queue_mode = None

    # ---- message handling
    async def _dispatch(self, conn: Conn, msg: dict):
        t = msg["t"]
        if t == "ping":
            await conn.send({"t": "pong"}); return
        if t == "hello":
            if msg.get("v") != PROTOCOL:
                raise GameError(f"Protocol mismatch (server v{PROTOCOL}). Update your game.")
            conn.name = clean_name(msg.get("name"))
            conn.hello = True
            await conn.send({"t": "welcome", "v": PROTOCOL, "you": conn.name}); return
        if not conn.hello:
            raise GameError("Say hello first")
        if t == "action":
            if not conn.room: raise GameError("Not in a game")
            await conn.room.action(conn, msg); return
        if t == "leave":
            self._unqueue(conn)
            if conn.room:
                await conn.room.remove(conn, "left the match")
            await conn.send({"t": "left", "reason": "ok"}); return
        if conn.room and conn.room.state == "playing":
            raise GameError("Finish or leave your current match first")
        if t in ("create_room", "join_room", "quick_match"):
            if conn.room: raise GameError("Already in a room - leave first")
            self._unqueue(conn)
            conn.deck = validate_deck(msg.get("deck"))
        if t == "create_room":
            mode = self._mode(msg)
            if len(self.rooms) >= self.max_rooms: raise GameError("Server is full")
            room = Room(self, self._new_code(), mode, conn)
            self.rooms[room.code] = room
            room.add(conn)
            await room.broadcast_lobby()
        elif t == "join_room":
            code = str(msg.get("code", "")).strip().upper()
            room = self.rooms.get(code)
            if not room or room.state != "lobby": raise GameError("No open room with that code")
            if not room.add(conn): raise GameError("Room is full")
            await room.broadcast_lobby()
        elif t == "seat":
            room = conn.room
            if not room or room.state != "lobby": raise GameError("Not in a lobby")
            i = msg.get("i")
            if isinstance(i, bool) or not isinstance(i, int) or not 0 <= i < len(room.seats) or room.seats[i] is not None:
                raise GameError("Seat unavailable")
            room.seats[conn.seat] = None; room.seats[i] = conn; conn.seat = i
            await room.broadcast_lobby()
        elif t == "start":
            room = conn.room
            if not room or room.state != "lobby": raise GameError("Not in a lobby")
            if conn is not room.host: raise GameError("Only the host can start")
            await room.start(bool(msg.get("fill_bots")))
        elif t == "quick_match":
            mode = self._mode(msg)
            q = self.queues[mode]
            q.append(conn); conn.queue_mode = mode
            need = SEATS[mode]
            if len(q) >= need:
                group = q[:need]; del q[:need]
                for c in group: c.queue_mode = None
                room = Room(self, self._new_code(), mode, group[0])
                self.rooms[room.code] = room
                for c in group: room.add(c)
                await room.start(False)
            else:
                for c in q:
                    await c.send({"t": "queue", "mode": mode.value, "have": len(q), "need": need})
        elif t == "queue_bots":
            mode = conn.queue_mode
            if mode is None: raise GameError("You are not in a queue")
            self._unqueue(conn)
            room = Room(self, self._new_code(), mode, conn)
            self.rooms[room.code] = room
            room.add(conn)
            await room.start(True)
        elif t == "cancel_queue":
            self._unqueue(conn)
            await conn.send({"t": "left", "reason": "queue cancelled"})
        else:
            raise GameError(f"Unknown message type: {t}")

    @staticmethod
    def _mode(msg) -> Mode:
        m = MODES.get(msg.get("mode"))
        if m is None: raise GameError("Unknown mode")
        return m


# ---------------------------------------------------------------- embedding & CLI
class ServerThread:
    """Run a Server on a background thread (used by the client's 'Host a game')."""
    def __init__(self, host="0.0.0.0", port=7777, **kw):
        self.server = Server(host, port, **kw)
        self._loop: Optional[asyncio.AbstractEventLoop] = None
        self._ready = threading.Event()
        self.error: Optional[str] = None
        self._thread = threading.Thread(target=self._run, daemon=True)

    @property
    def port(self) -> int:
        return self.server.port

    def start(self, timeout=5.0) -> bool:
        self._thread.start()
        self._ready.wait(timeout)
        return self.error is None and self._ready.is_set()

    def _run(self):
        self._loop = asyncio.new_event_loop()
        asyncio.set_event_loop(self._loop)
        try:
            self._loop.run_until_complete(self.server.start())
        except OSError as e:
            self.error = str(e); self._ready.set(); return
        self._ready.set()
        self._loop.run_forever()

    def stop(self):
        if self._loop:
            fut = asyncio.run_coroutine_threadsafe(self.server.stop(), self._loop)
            try: fut.result(3)
            except Exception: pass
            self._loop.call_soon_threadsafe(self._loop.stop)


def main(argv=None):
    ap = argparse.ArgumentParser(description="Naija Animecs game server")
    ap.add_argument("--host", default="0.0.0.0")
    ap.add_argument("--port", type=int, default=7777)
    ap.add_argument("--turn-secs", type=float, default=60.0)
    a = ap.parse_args(argv)
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(name)s %(message)s")

    async def run():
        srv = Server(a.host, a.port, a.turn_secs)
        await srv.start()
        await asyncio.Event().wait()

    try:
        asyncio.run(run())
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
