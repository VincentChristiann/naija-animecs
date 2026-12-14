"""Authoritative game server. Run standalone:

    python -m naija_animecs.net.server --host 0.0.0.0 --port 7777

or embedded inside the game client ("Host a game"). The server owns the Game object; clients only
send actions, which are validated by the engine itself, and receive per-player views (opponent hands
stay hidden).

Accounts (optional, see accounts.py): a logged-in player's collection, coins, decks and story progress live
in the server database. Their matches use the saved active deck (ownership checked), and rewards are paid by
the server. Guests (no account) can still play with a legal deck unless the server is started with
require_accounts; guest decks are legal-checked only, since their collection is a local file the server
can't see."""
from __future__ import annotations

import argparse
import asyncio
import logging
import os
import random
import ssl
import string
import threading
import time
from typing import Optional

from .. import ai, economy, paths
from ..engine import Game, GameError, Mode, Player, apply_action, build_deck
from ..profile import ProfileError
from ..roster import CARDS
from ..story import CHAPTERS, build_game
from .accounts import (DUMMY_HASH, AccountStore, AuthError, Throttle, check_password, check_username, hash_password,
                       verify_password)
from .protocol import (MAX_LINE, MODES, PROTOCOL, SEATS, ProtocolError, clean_name, decode, encode, view_of)

log = logging.getLogger("naija.server")
ALL_OWNED = {c: 99 for c in CARDS}      # legality check only (see module docstring)
CODE_CHARS = "".join(c for c in string.ascii_uppercase if c not in "IO")
IDLE_TIMEOUT = 600
MAX_MSGS_PER_SEC = 40
DAILY_COIN_CAP = 600       # per account per day from repeatable sources (matches, story replays)
PROFILE_MSGS = {"profile", "buy_pack", "sell_extras", "deck_set", "deck_new", "deck_delete", "deck_active", "deck_auto"}


class Conn:
    def __init__(self, reader, writer, cid):
        self.reader, self.writer, self.cid = reader, writer, cid
        self.name = ""
        self.hello = False
        self.room: Optional["Room"] = None
        self.seat: Optional[int] = None
        self.queue_mode: Optional[Mode] = None
        self.deck: list[str] = []
        self.account_id: Optional[int] = None
        self.token: Optional[str] = None
        self.ip = ""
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
        self.story = None             # Chapter when this room is a server-run story battle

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
                self.server.forfeit(conn)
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
        await self.launch(Game(players, rng.randrange(1 << 30)))

    async def launch(self, game: Game):
        """Begin play with a prepared Game (used by normal starts and by story chapters)."""
        self.game = game
        self.state = "playing"
        self.log_sent = 0
        self._deadline = time.monotonic() + self.server.turn_secs
        for c in self.humans():
            c.timeouts = 0
            await c.send({"t": "start", "seat": c.seat, "view": view_of(self.game, c.seat),
                          "log": self._new_log(), "turn_secs": self.server.turn_secs, "mode": self.mode.value,
                          "story": self.story.id if self.story else None})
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

    async def _grant_rewards(self):
        """Pay out accounts still seated when the game ends (leavers were already charged a loss)."""
        store, g = self.server.store, self.game
        if store is None or g is None or not g.over:
            return
        for i, c in enumerate(self.seats):
            if c is None or c.account_id is None:
                continue
            won = g.players[i].team == g.winner_team
            prof = store.profile(c.account_id)
            msg = {"t": "rewards", "won": won, "coins": 0, "new": [], "chapter": None, "first": False}
            cap = self.server.daily_cap
            if self.story is not None:
                ch = self.story
                msg.update(chapter=ch.id, first=ch.id not in prof.cleared)
                if won:
                    msg["new"], msg["coins"] = prof.clear_chapter(ch, cap)
                else:
                    prof.record_loss()
            elif won:
                msg["coins"] = prof.record_quick_win(self.mode.value, cap)
            else:
                prof.record_loss()
            msg["profile"] = prof.to_dict()
            await c.send(msg)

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
                                self.server.forfeit(c)
                                self.seats[p.pid] = None; c.room = None
                                await c.send({"t": "left", "reason": "AFK: removed from the match"})
                        await self._broadcast_state(by=p.pid, act="timeout", left=self.server.turn_secs)
            await self._grant_rewards()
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
                 max_msgs_per_sec=MAX_MSGS_PER_SEC, store: Optional[AccountStore] = None, require_accounts=False,
                 allow_register=True, daily_cap: Optional[int] = DAILY_COIN_CAP, ssl_context=None,
                 register_limit: int = 5):
        self.store, self.require_accounts, self.allow_register = store, require_accounts, allow_register
        self.daily_cap, self.ssl_context = daily_cap, ssl_context
        # Failed logins per 10 min. Keyed by (username, IP) so a stranger can't lock YOU out of your own account;
        # the looser per-username and per-IP caps slow down guessing spread over many addresses / many names.
        self.login_fail_user = Throttle(5, 600)
        self.login_fail_name = Throttle(60, 600)
        self.login_fail_ip = Throttle(20, 600)
        self.register_ip = Throttle(register_limit, 3600)     # new accounts per IP per hour
        self._hash_slots = asyncio.Semaphore(4)      # scrypt uses ~16 MB each; bound the concurrency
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
        self._srv = await asyncio.start_server(self._handle, self.host, self.port, limit=MAX_LINE, ssl=self.ssl_context)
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
        peer = writer.get_extra_info("peername")
        conn.ip = peer[0] if peer else "?"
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
                except (GameError, AuthError, ProfileError) as e:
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
            conn.hello = True
            conn.name = clean_name(msg.get("name"))
            auth = "none"
            token = msg.get("token")
            if token is not None:
                who = self.store.authenticate(token) if self.store else None
                if who:
                    self._bind(conn, who[0], who[1], token); auth = "ok"
                else:
                    auth = "invalid"
            if conn.account_id is None and self.store and self.store.credentials(conn.name):
                conn.name = clean_name(conn.name[:9] + " (guest)")     # don't let a guest pose as an account
            await conn.send(self._welcome(conn, auth)); return
        if not conn.hello:
            raise GameError("Say hello first")
        if t in ("register", "login", "passwd", "logout", "delete_account") or t in PROFILE_MSGS or t == "story_start":
            if self.store is None:
                raise GameError("This server doesn't have accounts")
        if t in ("register", "login"):
            await self._auth(conn, msg); return
        if t == "logout":
            if conn.room or conn.queue_mode is not None:
                raise GameError("Leave your match first")
            if conn.token and self.store: self.store.revoke(conn.token)
            self._unbind(conn)
            await conn.send({"t": "loggedout", "reason": "ok"}); return
        if t in ("passwd", "delete_account"):
            await self._manage_account(conn, msg); return
        if t in PROFILE_MSGS:
            await self._profile_op(conn, msg); return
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
        if t in ("create_room", "join_room", "quick_match", "story_start"):
            if conn.room: raise GameError("Already in a room - leave first")
            if self.require_accounts and conn.account_id is None:
                raise GameError("This server requires an account - log in first")
            if conn.account_id is not None and self._account_busy(conn):
                raise GameError("You're already in a match or queue on another connection")
            self._unqueue(conn)
            conn.deck = self._deck_for(conn, msg)
        if t == "story_start":
            await self._story_start(conn, msg); return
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

    # ---- accounts
    def _welcome(self, conn: Conn, auth: str) -> dict:
        return {"t": "welcome", "v": PROTOCOL, "you": conn.name, "auth": auth,
                "account": conn.name if conn.account_id is not None else None,
                "accounts": self.store is not None, "register": self.store is not None and self.allow_register,
                "require": self.require_accounts}

    def _bind(self, conn: Conn, account_id: int, display: str, token: str):
        conn.account_id, conn.name, conn.token = account_id, display, token

    def _unbind(self, conn: Conn):
        conn.account_id, conn.token = None, None

    def _account_busy(self, conn: Conn) -> bool:
        return any(c is not conn and c.account_id == conn.account_id and (c.room is not None or c.queue_mode is not None)
                   for c in self.conns)

    def forfeit(self, conn: Conn):
        """A seated account leaves a live match: that counts as a loss (stops rage-quit farming of rewards)."""
        if self.store is not None and conn.account_id is not None:
            self.store.profile(conn.account_id).record_loss()

    def _deck_for(self, conn: Conn, msg) -> list[str]:
        if conn.account_id is not None:            # the server's own copy: ownership is guaranteed
            prof = self.store.profile(conn.account_id)
            errs = prof.deck_errors()
            if errs:
                raise GameError("Your active deck isn't legal: " + errs[0])
            return list(prof.deck["cards"])
        return validate_deck(msg.get("deck"))

    async def _hashed(self, fn, *a):
        async with self._hash_slots:
            return await asyncio.get_running_loop().run_in_executor(None, fn, *a)

    async def _auth(self, conn: Conn, msg: dict):
        if conn.room or conn.queue_mode is not None:
            raise GameError("Leave your match first")
        if conn.account_id is not None:
            raise GameError("Already logged in")
        username = check_username(msg.get("username"))
        password = msg.get("password")
        if msg["t"] == "register":
            if not self.allow_register:
                raise GameError("Registration is closed on this server")
            if self.register_ip.blocked(conn.ip):
                raise GameError("Too many new accounts from your address - try later")
            check_password(password, username)
            self.register_ip.hit(conn.ip)
            if self.store.credentials(username):
                raise AuthError("That username is taken")
            pw = await self._hashed(hash_password, password)
            aid = self.store.create_account(username, pw)
        else:
            if not isinstance(password, str) or len(password) > 128:
                raise AuthError("Wrong username or password")
            key = username.lower()
            pair = f"{key}|{conn.ip}"
            if self.login_fail_user.blocked(pair) or self.login_fail_name.blocked(key) or self.login_fail_ip.blocked(conn.ip):
                raise AuthError("Too many failed attempts - wait a few minutes")
            row = self.store.credentials(username)
            ok = await self._hashed(verify_password, password, row[2] if row else DUMMY_HASH)
            if not row or not ok:
                self.login_fail_user.hit(pair); self.login_fail_name.hit(key); self.login_fail_ip.hit(conn.ip)
                raise AuthError("Wrong username or password")
            self.login_fail_user.reset(pair)
            aid = row[0]
        display = self.store.credentials(username)[1]
        token = self.store.issue_token(aid)
        self._bind(conn, aid, display, token)
        await conn.send({"t": "auth", "username": display, "token": token, "profile": self.store.profile(aid).to_dict()})

    async def _manage_account(self, conn: Conn, msg: dict):
        if conn.account_id is None:
            raise GameError("Log in first")
        aid = conn.account_id
        old = msg.get("old") if msg["t"] == "passwd" else msg.get("password")
        if self.login_fail_user.blocked("acct:%d" % aid):
            raise AuthError("Too many failed attempts - wait a few minutes")
        if not isinstance(old, str) or not await self._hashed(verify_password, old, self.store.password_hash(aid) or DUMMY_HASH):
            self.login_fail_user.hit("acct:%d" % aid)
            raise AuthError("Wrong password")
        others = [c for c in self.conns if c is not conn and c.account_id == aid]
        if msg["t"] == "passwd":
            new = check_password(msg.get("new"), conn.name)
            self.store.set_password(aid, await self._hashed(hash_password, new))
            token = self.store.issue_token(aid)
            conn.token = token
            await conn.send({"t": "auth", "username": conn.name, "token": token, "profile": self.store.profile(aid).to_dict()})
            reason = "Password changed - please log in again"
        else:
            if conn.room or conn.queue_mode is not None:
                raise GameError("Leave your match first")
            self.store.delete_account(aid)
            self._unbind(conn)
            await conn.send({"t": "loggedout", "reason": "Account deleted"})
            reason = "Account deleted"
        for c in others:
            self._unbind(c)
            await c.send({"t": "loggedout", "reason": reason})

    async def _profile_op(self, conn: Conn, msg: dict):
        if conn.account_id is None:
            raise GameError("Log in first")
        t, p = msg["t"], self.store.profile(conn.account_id)
        reply = {"t": "profile"}
        if t == "buy_pack":
            reply = {"t": "pack", "cards": p.buy_pack(str(msg.get("pack")))}
        elif t == "sell_extras":
            reply = {"t": "sold", "coins": p.sell_extras()}
        elif t == "deck_set":
            p.set_deck(msg.get("i"), msg.get("cards"), msg.get("name"), strict=True)
        elif t == "deck_new":
            p.new_deck()
        elif t == "deck_delete":
            p.delete_deck(msg.get("i"))
        elif t == "deck_active":
            p.set_active(msg.get("i"), require_legal=True)
        elif t == "deck_auto":
            p.auto_fill(msg.get("i"))
        reply["profile"] = p.to_dict()
        await conn.send(reply)

    async def _story_start(self, conn: Conn, msg: dict):
        if conn.account_id is None:
            raise GameError("Story mode online needs an account")
        cid = msg.get("chapter")
        ch = next((c for c in CHAPTERS if c.id == cid and not isinstance(cid, bool)), None)
        if ch is None:
            raise GameError("No such chapter")
        prof = self.store.profile(conn.account_id)
        if not prof.unlocked(ch.id):
            raise GameError("That chapter is still locked")
        if len(self.rooms) >= self.max_rooms: raise GameError("Server is full")
        deck = [CARDS[c] for c in conn.deck]
        game = build_game(ch, prof.collection, random.randrange(1 << 30), deck=deck)
        game.players[0].name = conn.name
        room = Room(self, self._new_code(), ch.mode, conn)
        room.story = ch
        self.rooms[room.code] = room
        room.add(conn)
        await room.launch(game)

    @staticmethod
    def _mode(msg) -> Mode:
        m = MODES.get(msg.get("mode"))
        if m is None: raise GameError("Unknown mode")
        return m


# ---------------------------------------------------------------- embedding & CLI
class ServerThread:
    """Run a Server on a background thread (used by the client's 'Host a game')."""
    def __init__(self, host="0.0.0.0", port=7777, db: Optional[str] = None, **kw):
        self._own_store = AccountStore(db) if db else None       # `db`: SQLite path -> accounts enabled
        if self._own_store is not None:
            kw.setdefault("store", self._own_store)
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
        if self._own_store is not None:
            self._own_store.close()


def main(argv=None):
    ap = argparse.ArgumentParser(description="Naija Animecs game server")
    ap.add_argument("--host", default="0.0.0.0")
    ap.add_argument("--port", type=int, default=7777)
    ap.add_argument("--turn-secs", type=float, default=60.0)
    ap.add_argument("--db", default=os.path.join(paths.user_dir(), "server.db"), help="accounts database (SQLite)")
    ap.add_argument("--no-accounts", action="store_true", help="guest play only; no database")
    ap.add_argument("--require-accounts", action="store_true", help="refuse guests: every player must log in")
    ap.add_argument("--no-register", action="store_true", help="existing accounts only; close new sign-ups")
    ap.add_argument("--daily-cap", type=int, default=DAILY_COIN_CAP, help="max coins per account per day from matches/replays")
    ap.add_argument("--tls-cert", help="PEM certificate (enables TLS together with --tls-key)")
    ap.add_argument("--tls-key", help="PEM private key")
    a = ap.parse_args(argv)
    if a.require_accounts and a.no_accounts:
        ap.error("--require-accounts needs accounts enabled")
    ctx = None
    if a.tls_cert or a.tls_key:
        if not (a.tls_cert and a.tls_key):
            ap.error("--tls-cert and --tls-key go together")
        ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        ctx.minimum_version = ssl.TLSVersion.TLSv1_2
        ctx.load_cert_chain(a.tls_cert, a.tls_key)
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(name)s %(message)s")

    async def run():
        store = None if a.no_accounts else AccountStore(a.db)
        srv = Server(a.host, a.port, a.turn_secs, store=store, require_accounts=a.require_accounts,
                     allow_register=not a.no_register, daily_cap=a.daily_cap, ssl_context=ctx)
        await srv.start()
        log.info("accounts: %s%s", "off" if store is None else f"on ({a.db})", ", TLS on" if ctx else ", TLS OFF (passwords are sent in clear text)")
        await asyncio.Event().wait()

    try:
        asyncio.run(run())
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
