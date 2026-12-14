"""Online play scenes: connect/menu, lobby, matchmaking queue, and the networked battle."""
from __future__ import annotations

import math
import os
import socket
import time

import pygame

from ..engine import Mode
from .. import paths
from ..net.client import NetClient, parse_address, parse_server
from ..net.clientgame import ClientGame
from ..net.protocol import MODES
from ..net.remote import RemoteError
from ..net.server import ServerThread
from . import theme as T
from .battle import SIDE_X, Battle
from .render import Button, rounded, text

MODE_COL = {"1v1": (0, 120, 70), "2v2": (40, 90, 170), "free-for-all": (160, 60, 90)}
TEAM_COL = [(30, 110, 80), (130, 50, 70), (30, 100, 130), (120, 90, 30)]


def lan_ip() -> str:
    """Best-guess LAN address (no packets are sent)."""
    try:
        s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        s.connect(("10.255.255.255", 1))
        ip = s.getsockname()[0]; s.close(); return ip
    except OSError:
        return "127.0.0.1"


class TextInput:
    def __init__(self, rect, value="", max_len=40, placeholder="", upper=False, mask=False):
        self.rect, self.value, self.max_len, self.placeholder, self.upper = pygame.Rect(rect), value, max_len, placeholder, upper
        self.mask = mask
        self.focus = False

    def handle(self, ev) -> bool:
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            self.focus = self.rect.collidepoint(ev.pos)
        elif ev.type == pygame.KEYDOWN and self.focus:
            if ev.key == pygame.K_BACKSPACE: self.value = self.value[:-1]
            elif ev.key in (pygame.K_RETURN, pygame.K_TAB): return True
            elif ev.unicode and ev.unicode.isprintable() and len(self.value) < self.max_len:
                self.value += ev.unicode.upper() if self.upper else ev.unicode
        return False

    def draw(self, surf, label, t):
        text(surf, label, (self.rect.x, self.rect.y - 20), 13, T.MUTED, True)
        rounded(surf, (14, 10, 30), self.rect, 8)
        rounded(surf, (255, 230, 120) if self.focus else (80, 70, 120), self.rect, 8, 2)
        shown = ("*" * len(self.value) if self.mask else self.value) or self.placeholder
        r = text(surf, shown, (self.rect.x + 10, self.rect.centery), 18, T.TEXT if self.value else T.MUTED, False, "midleft")
        if self.focus and int(t * 2) % 2 == 0 and self.value:
            pygame.draw.line(surf, T.TEXT, (r.right + 2, self.rect.y + 8), (r.right + 2, self.rect.bottom - 8), 2)
        elif self.focus and not self.value and int(t * 2) % 2 == 0:
            pygame.draw.line(surf, T.TEXT, (self.rect.x + 10, self.rect.y + 8), (self.rect.x + 10, self.rect.bottom - 8), 2)


def _bg(surf, t):
    surf.fill(T.BG)
    for y in range(0, T.H, 4):
        pygame.draw.line(surf, T.lerp((18, 34, 52), (8, 6, 18), y / T.H), (0, y), (T.W, y))
    for i in range(24):
        pygame.draw.circle(surf, (120, 200, 255), (int((i * 173 + t * (6 + i % 4 * 3)) % T.W), int((i * 89 + math.sin(t + i) * 20) % T.H)), 1 + i % 2)


class NetScene:
    """Base: owns nothing; polls app.net each frame and dispatches messages."""
    def __init__(self, app):
        self.app, self.t = app, 0.0
        self.status = ("", (255, 255, 255))

    def say(self, msg, bad=False):
        self.status = (msg, (255, 120, 120) if bad else (150, 255, 170))

    def update(self, dt):
        self.t += dt
        net = self.app.net
        if net is None:
            return
        for m in net.poll():
            if m["t"] == "disconnected":
                self.app.drop_net()
                self.app.goto_online(m["reason"], bad=True) if not isinstance(self, OnlineMenu) else self.say(m["reason"], True)
                return
            self.on_msg(m)

    def on_msg(self, m): ...


class OnlineMenu(NetScene):
    HOST_PORT = 7777
    def __init__(self, app, message="", bad=False):
        super().__init__(app)
        sv = app.save
        self.acct = app.remote is not None         # logged in: name and server come from the account
        self.name = TextInput((80, 150, 300, 42), app.remote.username if self.acct else sv.player_name, 16)
        self.addr = TextInput((80, 230, 300, 42), app.remote.client.server if self.acct else sv.server, 60, "host:port  or  tls://host")
        self.code = TextInput((80, 584, 150, 42), "", 4, "CODE", upper=True)
        self.create_mode = "1v1"
        self.hosting = app.hosted is not None
        self.busy = False
        self.pending: str | None = None
        if message: self.say(message, bad)
        b = lambda y, label, cb, col, w=300, x=80, h=44, size=18: Button((x, y, w, h), label, cb, size, color=col)
        self.btns = [
            b(330, "Quick Match  1v1", lambda: self.quick("1v1"), MODE_COL["1v1"]),
            b(380, "Quick Match  2v2", lambda: self.quick("2v2"), MODE_COL["2v2"]),
            b(430, "Quick Match  Free-for-all", lambda: self.quick("free-for-all"), MODE_COL["free-for-all"]),
            b(500, "Create private room", self.create, (90, 60, 150), 210),
            b(500, "", self.cycle_mode, (50, 40, 90), 80, 300),
            b(584, "Join", self.join, (150, 90, 30), 140, 240),
            b(648, "< Back", self.back, (70, 50, 60), 120, 80, 40, 16),
        ]
        self.host_btn = Button((640, 330, 360, 44), "", self.toggle_host, 17, color=(0, 100, 100))
        self.acct_btn = Button((T.W - 300, 40, 260, 40), "", app.goto_account, 16, color=(60, 50, 110))

    @property
    def typing(self) -> bool:
        return any(t.focus for t in (self.name, self.addr, self.code))

    # ---- helpers
    def cycle_mode(self):
        ms = list(MODES); self.create_mode = ms[(ms.index(self.create_mode) + 1) % len(ms)]

    def deck_ids(self):
        deck = self.app.profile.active_deck_cards()
        if deck is None:
            self.say("Your active deck isn't legal - fix it in Collection & Decks first.", True); return None
        return [c.id for c in deck]

    def ensure_net(self) -> bool:
        if self.app.net is not None and not self.app.net.closed:
            return True
        r = self.app.remote
        try:
            host, port, tls = parse_server(r.client.server if r else self.addr.value)
        except ValueError as e:
            self.say(str(e), True); return False
        sv = self.app.save
        if r:
            try:
                r.flush()                                  # the server builds your deck from its own saved copy
            except RemoteError as e:
                self.say(str(e), True); return False
            name, token = r.username, r.token
        else:
            name, token = (self.name.value.strip() or "Player"), None
            sv.player_name, sv.server = name, self.addr.value.strip(); sv.save()
        self.app.net = NetClient(host, port, name, token=token, tls=tls)
        self.say(f"Connecting to {host}:{port} ...")
        return True

    def send_when_ready(self, msg):
        deck = self.deck_ids()
        if deck is None or not self.ensure_net(): return
        self.pending = msg["t"]
        self.app.net.send(dict(msg, deck=deck))

    def quick(self, mode): self.send_when_ready({"t": "quick_match", "mode": mode})
    def create(self): self.send_when_ready({"t": "create_room", "mode": self.create_mode})

    def join(self):
        code = self.code.value.strip().upper()
        if len(code) != 4: self.say("Enter the 4-letter room code", True); return
        self.send_when_ready({"t": "join_room", "code": code})

    def toggle_host(self):
        app = self.app
        if app.hosted:
            app.drop_net(); app.hosted.stop(); app.hosted = None; self.hosting = False
            self.say("Server stopped."); return
        th = ServerThread("0.0.0.0", self.HOST_PORT, db=os.path.join(paths.user_dir(), "hosted_server.db"))
        if not th.start():
            self.say(f"Couldn't start server: {th.error}", True); return
        app.hosted = th; self.hosting = True
        self.addr.value = f"127.0.0.1:{th.port}"
        msg = f"Hosting! Friends on your network use {lan_ip()}:{th.port}"
        if app.remote is not None:
            msg += f" - to play on it yourself, log in to 127.0.0.1:{th.port} from Account."
        self.say(msg)

    def back(self):
        self.app.drop_net(); self.app.goto_menu()

    # ---- events
    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE: self.back(); return
        for ti in ((self.code,) if self.acct else (self.name, self.addr, self.code)):
            if ti.handle(ev) and ti is self.code: self.join()
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            for b in self.btns + [self.host_btn, self.acct_btn]:
                if b.click(ev.pos): return

    def on_msg(self, m):
        t = m["t"]
        if t == "welcome":
            if m.get("auth") == "invalid":
                self.app.logout(); self.app.account_note = "Your session expired - log in again"
                self.app.goto_account("Your session expired - please log in again.", True); return
            self.say(f"Connected as {m['you']}." + (" (guest)" if self.app.remote is None and m.get("accounts") else ""))
            if m.get("require") and self.app.remote is None:
                self.say("This server requires an account - log in first.", True)
        elif t == "error": self.say(m["msg"], True)
        elif t == "room": self.app.scene = Lobby(self.app, m)
        elif t == "queue": self.app.scene = Queue(self.app, m)
        elif t == "start": self.app.start_net_battle(m)

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        _bg(surf, self.t)
        text(surf, "ONLINE PLAY", (80, 50), 46, (255, 215, 90), True)
        text(surf, "Real opponents. Same rules. Server checks every move.", (82, 104), 15, T.MUTED)
        r = self.app.remote
        self.acct_btn.label = f"@{r.username}" if r else ("Account (offline)" if self.app.save.account else "Log in / Register")
        self.acct_btn.draw(surf, mouse)
        if self.acct:
            text(surf, "PLAYING AS", (80, 130), 13, T.MUTED, True)
            text(surf, f"@{r.username}", (80, 150), 26, T.TEXT, True)
            text(surf, "SERVER", (80, 210), 13, T.MUTED, True)
            text(surf, r.client.server, (80, 230), 18, T.TEXT)
            text(surf, "Server-side deck, ownership checked", (80, 262), 13, T.MUTED)
        else:
            self.name.draw(surf, "YOUR NAME (GUEST)", self.t); self.addr.draw(surf, "SERVER ADDRESS", self.t)
        text(surf, "PRIVATE ROOM", (80, 476), 13, T.MUTED, True)
        text(surf, "QUICK MATCH", (80, 308), 13, T.MUTED, True)
        self.btns[4].label = {"1v1": "1v1", "2v2": "2v2", "free-for-all": "FFA"}[self.create_mode]
        self.code.draw(surf, "HAVE A CODE?", self.t)
        for b in self.btns: b.draw(surf, mouse)
        # host panel
        panel = pygame.Rect(600, 150, 600, 330)
        rounded(surf, T.PANEL, panel, 14)
        text(surf, "HOST A GAME FROM THIS PC", (panel.x + 20, panel.y + 18), 18, (255, 215, 90), True)
        port = self.app.hosted.port if self.app.hosted else self.HOST_PORT
        for i, l in enumerate(["Run the server inside the game - no setup.",
                               "Click Start, then everyone (including you) connects to it:",
                               f"  - you:  127.0.0.1:{port}",
                               f"  - friends on your Wi-Fi/LAN:  {lan_ip()}:{port}",
                               f"For the internet, forward TCP port {port} on your router,",
                               "or run a dedicated server:  python -m naija_animecs.net.server"]):
            text(surf, l, (panel.x + 20, panel.y + 56 + i * 24), 14, T.MUTED if i != 3 else T.TEXT)
        self.host_btn.rect.topleft = (panel.x + 20, panel.y + 230)
        self.host_btn.label = "Stop hosting" if self.hosting else "Start hosting on this PC"
        self.host_btn.color = (140, 50, 50) if self.hosting else (0, 100, 100)
        self.host_btn.draw(surf, mouse)
        text(surf, self.status[0], (80, 712), 16, self.status[1], True)
        net = self.app.net
        if net and not net.closed:
            text(surf, "connected" if net.connected else "connecting...", (T.W - 24, 24), 14, T.GOOD if net.connected else T.MUTED, True, "topright")


class Queue(NetScene):
    def __init__(self, app, msg):
        super().__init__(app)
        self.mode, self.have, self.need = msg["mode"], msg["have"], msg["need"]
        self.waited = 0.0
        self.bots = Button((T.W // 2 - 150, 470, 300, 50), "Play vs bots now", lambda: app.net.send({"t": "queue_bots"}), 20, color=(0, 110, 60))
        self.cancel = Button((T.W // 2 - 90, 540, 180, 44), "Cancel", self.do_cancel, 17, color=(90, 50, 60))

    def do_cancel(self):
        self.app.net.send({"t": "cancel_queue"})

    def update(self, dt):
        self.waited += dt
        super().update(dt)

    def on_msg(self, m):
        t = m["t"]
        if t == "queue": self.have, self.need = m["have"], m["need"]
        elif t == "start": self.app.start_net_battle(m)
        elif t == "left": self.app.goto_online("Left the queue.")
        elif t == "error": self.say(m["msg"], True)

    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE: self.do_cancel()
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            self.bots.click(ev.pos) or self.cancel.click(ev.pos)

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        _bg(surf, self.t)
        text(surf, "FINDING A MATCH", (T.W // 2, 200), 48, (255, 215, 90), True, "center")
        text(surf, f"{self.mode}   -   {self.have}/{self.need} players", (T.W // 2, 270), 26, T.TEXT, True, "center")
        for i in range(self.need):
            ang = self.t * 2 + i * math.tau / self.need
            col = T.GOOD if i < self.have else (60, 56, 80)
            pygame.draw.circle(surf, col, (int(T.W // 2 + math.cos(ang) * 60), int(380 + math.sin(ang) * 40)), 14)
        text(surf, f"waiting {int(self.waited)}s", (T.W // 2, 440), 15, T.MUTED, False, "center")
        self.bots.draw(surf, mouse); self.cancel.draw(surf, mouse)
        text(surf, self.status[0], (T.W // 2, 620), 16, self.status[1], True, "center")


class Lobby(NetScene):
    def __init__(self, app, room):
        super().__init__(app)
        self.room = room
        self.start_btn = Button((T.W // 2 - 260, 600, 240, 52), "Start match", lambda: app.net.send({"t": "start"}), 20, color=(0, 120, 70))
        self.bots_btn = Button((T.W // 2 + 20, 600, 260, 52), "Start with bots", lambda: app.net.send({"t": "start", "fill_bots": True}), 20, color=(40, 90, 170))
        self.leave = Button((20, 20, 120, 40), "< Leave", self.do_leave, 16)
        self.seat_rects: list[pygame.Rect] = []

    def do_leave(self):
        self.app.net.send({"t": "leave"})

    def on_msg(self, m):
        t = m["t"]
        if t == "room": self.room = m
        elif t == "start": self.app.start_net_battle(m)
        elif t == "left": self.app.goto_online("Left the room.")
        elif t == "error": self.say(m["msg"], True)
        elif t == "notice": self.say(m["msg"])

    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE: self.do_leave()
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            if self.leave.click(ev.pos): return
            if self.is_host():
                if self.start_btn.click(ev.pos) or self.bots_btn.click(ev.pos): return
            for i, r in enumerate(self.seat_rects):
                if r.collidepoint(ev.pos) and self.room["seats"][i]["name"] is None:
                    self.app.net.send({"t": "seat", "i": i}); return

    def is_host(self): return self.room["host"] == self.room["you"]

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        r = self.room
        _bg(surf, self.t)
        text(surf, "ROOM CODE", (T.W // 2, 50), 18, T.MUTED, True, "center")
        text(surf, r["code"], (T.W // 2, 76), 90, (255, 215, 90), True, "midtop")
        text(surf, f"{r['mode']}  -  tell friends this code (and the server address if it isn't a public one)", (T.W // 2, 190), 15, T.MUTED, False, "center")
        self.seat_rects = []
        n = len(r["seats"])
        for i, s in enumerate(r["seats"]):
            rect = pygame.Rect(T.W // 2 - 260, 240 + i * 72, 520, 62)
            self.seat_rects.append(rect)
            col = TEAM_COL[s["team"] % 4] if r["mode"] != "2v2" else TEAM_COL[s["team"]]
            rounded(surf, T.lerp(T.PANEL, col, .5 if s["name"] else .15), rect, 12)
            rounded(surf, (255, 230, 120) if i == r["you"] else (20, 14, 30), rect, 12, 2)
            label = s["name"] or ("(open seat - click to move here)" if rect.collidepoint(mouse) else "(open seat)")
            tag = f"  {'HOST' if i == r['host'] else ''}{'  YOU' if i == r['you'] else ''}"
            text(surf, f"{i + 1}.  {label}", (rect.x + 18, rect.centery), 22, T.TEXT if s["name"] else T.MUTED, True, "midleft")
            if s["name"]: text(surf, tag, (rect.right - 16, rect.centery), 14, (255, 230, 120), True, "midright")
            if r["mode"] == "2v2": text(surf, f"Team {s['team'] + 1}", (rect.right - 16, rect.y + 8), 12, T.TEXT, True, "topright")
        full = all(s["name"] for s in r["seats"])
        if self.is_host():
            self.start_btn.enabled = full; self.start_btn.draw(surf, mouse); self.bots_btn.draw(surf, mouse)
        else:
            text(surf, "Waiting for the host to start...", (T.W // 2, 620), 22, T.MUTED, True, "center")
        self.leave.draw(surf, mouse)
        text(surf, self.status[0], (T.W // 2, 700), 16, self.status[1], True, "center")


class NetBattle(Battle):
    drive_bots = False

    def __init__(self, app, start_msg, on_finish=None, leave=None, label=""):
        game = ClientGame()
        game.apply(start_msg["view"], start_msg.get("log"))
        mode = Mode(start_msg.get("mode", "1v1"))
        super().__init__(app, mode, game=game, on_finish=on_finish or (lambda won: app.goto_online()),
                         label=label or f"Online {mode.value}")
        self.leave = leave or app.goto_online      # called with a message when the match is abandoned
        self.rewards = None                        # the server's payout message (accounts only)
        self.me = start_msg["seat"]
        self.awaiting = False
        self.await_t = 0.0
        self.turn_secs = start_msg.get("turn_secs", 60)
        self.left, self.left_at = self.turn_secs, time.monotonic()
        self.dead = ""
        self.esc_t = 0.0
        self.last_active = -1

    # ---- sending instead of mutating
    def my_turn(self):
        return super().my_turn() and not self.awaiting and not self.dead

    def _send(self, msg):
        self.app.net.send(dict(msg, t="action")); self.awaiting = True; self.await_t = 0.0

    def end_turn(self):
        if self.my_turn():
            self.sel = self.pending = None; self._send({"a": "end"})

    def try_play(self, idx):
        me = self.g.players[self.me]
        if idx >= len(me.hand): return
        card = me.hand[idx]
        if len(me.board) >= 3: return self.say("Your board is full")
        if me.vibes < card.cost: return self.say(f"Need {card.cost} Vibes, you have {me.vibes}")
        self._send({"a": "play", "i": idx})

    def try_move(self, uid, midx, target_uid=None):
        self.pending = None
        self._send({"a": "move", "f": uid, "m": midx, "tg": target_uid})

    # ---- network
    def handle_event(self, ev):
        if self.dead:
            if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1: self.over_btns[0].click(ev.pos)
            return
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE and not self.g.over and not (self.pending or self.sel):
            if self.esc_t > 0:
                self.app.net.send({"t": "leave"}); self.leave("You forfeited the match."); return
            self.esc_t = 2.5; self.say("Press Esc again to forfeit the match"); return
        super().handle_event(ev)

    def update(self, dt):
        self.esc_t = max(0.0, self.esc_t - dt)
        if self.awaiting:
            self.await_t += dt
            if self.await_t > 6: self.awaiting = False
        net = self.app.net
        for m in (net.poll() if net else []):
            self._on_msg(m)
        super().update(dt)

    def _on_msg(self, m):
        t = m["t"]
        if t in ("state", "over"):
            self.awaiting = False
            self.pending = None
            if m.get("left") is not None: self.left, self.left_at = m["left"], time.monotonic()
            self._act(lambda: self.g.apply(m["view"], m.get("log")), src_uid=m.get("src"))
            if self.sel is not None and not self.g.find_fighter(self.sel): self.sel = None
            if t == "over":
                self.coins_won = 0
                if self.app.remote is None:            # guests keep their local economy; accounts are paid by the server
                    if m.get("you_won"): self.coins_won = self.app.save.record_quick_win(self.mode.value)
                    else: self.app.save.losses += 1; self.app.save.save()
        elif t == "rewards":
            self.rewards = m; self.coins_won = m.get("coins", 0)
            if self.app.remote is not None and m.get("profile"): self.app.remote.apply(m["profile"])
        elif t == "error": self.awaiting = False; self.say(m["msg"])
        elif t == "notice": self.say(m["msg"]); self.g.log.append("!! " + m["msg"])
        elif t == "left": self.leave(m.get("reason", "Left the match"))
        elif t == "disconnected":
            self.dead = m["reason"]; self.app.drop_net()
            self.over_btns[0].label = "Back"

    def draw(self, surf):
        super().draw(surf)
        if self.g.over or self.dead:
            if self.dead:
                ov = pygame.Surface((T.W, 140), pygame.SRCALPHA); ov.fill((0, 0, 0, 220)); surf.blit(ov, (0, 300))
                text(surf, "Connection lost", (T.W // 2, 340), 40, (255, 120, 120), True, "center")
                text(surf, self.dead, (T.W // 2, 392), 16, T.MUTED, False, "center")
                for b in self.over_btns: b.draw(surf, pygame.mouse.get_pos())
            return
        left = max(0, int(self.left - (time.monotonic() - self.left_at)))
        col = (255, 110, 110) if left <= 10 else T.MUTED
        text(surf, f"{left}s", (T.W - 18, 112), 16, col, True, "topright")
