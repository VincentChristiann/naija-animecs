"""Account screens: log in / register / manage, plus the link scene that starts a server-run story chapter."""
from __future__ import annotations

import threading

import pygame

from .. import economy
from ..net.client import NetClient, parse_server
from ..net.remote import AccountClient, RemoteError, RemoteProfile
from ..roster import CARDS
from . import theme as T
from .online import TextInput, _bg
from .render import Button, rounded, text, wrap


class Task:
    """Runs a blocking call on a thread so the window stays responsive; poll `done` each frame."""
    def __init__(self, fn, *args):
        self.result, self.error, self.done = None, None, False
        threading.Thread(target=self._run, args=(fn, args), daemon=True).start()

    def _run(self, fn, args):
        try:
            self.result = fn(*args)
        except Exception as e:           # RemoteError and anything unexpected both end up as a message
            self.error = e
        self.done = True


def is_private_host(host: str) -> bool:
    return host in ("localhost", "127.0.0.1", "::1") or host.startswith(("192.168.", "10.")) or \
        (host.startswith("172.") and host.split(".")[1:2] and host.split(".")[1].isdigit() and 16 <= int(host.split(".")[1]) <= 31)


class AccountScreen:
    def __init__(self, app, message="", bad=False):
        self.app, self.t = app, 0.0
        self.status = (message, (255, 120, 120) if bad else (150, 255, 170))
        self.task: Task | None = None
        self.task_kind = ""
        self.server = TextInput((80, 150, 360, 42), app.save.account.get("server") or app.save.server, 60, "host:port  or  tls://host")
        self.user = TextInput((80, 230, 360, 42), app.save.account.get("username", ""), 16, "username")
        self.pw = TextInput((80, 310, 360, 42), "", 128, "password", mask=True)
        self.old = TextInput((80, 460, 360, 42), "", 128, "current password", mask=True)
        self.new = TextInput((80, 540, 360, 42), "", 128, "new password (8+ characters)", mask=True)
        self.changing = False
        mk = lambda rect, label, cb, col, size=18: Button(rect, label, cb, size, color=col)
        self.b_login = mk((80, 380, 170, 46), "Log in", lambda: self.submit("login"), (0, 120, 70))
        self.b_reg = mk((270, 380, 170, 46), "Register", lambda: self.submit("register"), (40, 90, 170))
        self.b_back = mk((80, 656, 120, 40), "< Back", self.back, (70, 50, 60), 16)
        self.b_out = mk((80, 300, 200, 46), "Log out", self.do_logout, (110, 50, 60))
        self.b_pw = mk((300, 300, 220, 46), "Change password", self.toggle_pw, (60, 50, 110), 16)
        self.b_upd = mk((80, 600, 200, 44), "Update password", self.do_passwd, (0, 120, 70), 16)
        self.b_retry = mk((80, 380, 170, 46), "Reconnect", self.retry, (20, 110, 130))
        self.b_forget = mk((270, 380, 170, 46), "Forget login", self.forget, (110, 50, 60), 16)

    # ---- state
    @property
    def typing(self) -> bool:
        return any(i.focus for i in (self.server, self.user, self.pw, self.old, self.new))

    @property
    def busy(self) -> bool:
        return self.task is not None

    def say(self, msg, bad=False):
        self.status = (msg, (255, 120, 120) if bad else (150, 255, 170))

    def back(self):
        self.app.goto_menu()

    # ---- actions
    def submit(self, kind):
        if self.busy: return
        try:
            parse_server(self.server.value)
        except ValueError as e:
            self.say(str(e), True); return
        name, pw, server = self.user.value.strip(), self.pw.value, self.server.value.strip()
        if not name or not pw:
            self.say("Enter a username and password", True); return
        self.app.drop_net()
        def work():
            client = AccountClient(server)
            m = client.authenticate(kind, name, pw)
            return RemoteProfile(client, m["profile"]), server
        self.task, self.task_kind = Task(work), kind
        self.say("Contacting server..." if kind == "login" else "Creating your account...")

    def do_logout(self):
        if self.busy: return
        self.app.logout()
        self.say("Logged out. Your local save is untouched.")

    def retry(self):
        self.app.resume_account(); self.say("Reconnecting...")

    def forget(self):
        self.app.save.account = {}; self.app.save.save(); self.app.account_note = ""
        self.say("Saved login removed.")

    def toggle_pw(self):
        self.changing = not self.changing

    def do_passwd(self):
        if self.busy or self.app.remote is None: return
        client, old, new = self.app.remote.client, self.old.value, self.new.value
        self.task, self.task_kind = Task(client.change_password, old, new), "passwd"
        self.say("Updating password...")

    # ---- loop
    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE and not self.typing:
            self.back(); return
        remote, saved = self.app.remote, self.app.save.account
        fields = [self.old, self.new] if remote and self.changing else ([] if remote or saved else [self.server, self.user, self.pw])
        for i, f in enumerate(fields):
            if f.handle(ev):
                if ev.key == pygame.K_TAB and fields:
                    f.focus = False; fields[(i + 1) % len(fields)].focus = True
                elif f is self.pw: self.submit("login")
                elif f is self.new: self.do_passwd()
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            if self.b_back.click(ev.pos): return
            if remote:
                for b in (self.b_out, self.b_pw) + ((self.b_upd,) if self.changing else ()):
                    if b.click(ev.pos): return
            elif saved:
                for b in (self.b_retry, self.b_forget):
                    if b.click(ev.pos): return
            else:
                for b in (self.b_login, self.b_reg):
                    if b.click(ev.pos): return

    def update(self, dt):
        self.t += dt
        tk = self.task
        if tk is not None and tk.done:
            self.task = None
            if tk.error is not None:
                self.say(str(tk.error), True)
            elif self.task_kind in ("login", "register"):
                remote, server = tk.result
                self.app.set_login(remote, server)
                self.pw.value = ""
                self.say(f"Welcome, {remote.username}!" if self.task_kind == "login" else
                         f"Account created. Welcome, {remote.username}! You start with {economy.COIN} {remote.coins} and a starter deck.")
            elif self.task_kind == "passwd":
                self.app.set_login(self.app.remote, self.app.remote.client.server)    # new token
                self.old.value = self.new.value = ""; self.changing = False
                self.say("Password updated. Other devices were signed out.")
        if self.app.remote is None and self.app.account_note and not self.busy and not self.status[0]:
            self.say(self.app.account_note, True)
        self.b_login.enabled = self.b_reg.enabled = not self.busy

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        _bg(surf, self.t)
        text(surf, "ACCOUNT", (80, 50), 46, (255, 215, 90), True)
        text(surf, "Your cards, coins, decks and story progress are kept by the server.", (82, 104), 15, T.MUTED)
        remote, saved = self.app.remote, self.app.save.account
        if remote:
            self._draw_manage(surf, remote)
        elif saved:
            text(surf, f"Saved login: {saved['username']}", (80, 160), 24, T.TEXT, True)
            text(surf, f"on {saved['server']}", (80, 196), 16, T.MUTED)
            text(surf, self.app.account_note or "Not connected right now.", (80, 250), 16, (255, 190, 110))
            for b in (self.b_retry, self.b_forget): b.draw(surf, mouse)
        else:
            self.server.draw(surf, "SERVER", self.t); self.user.draw(surf, "USERNAME", self.t); self.pw.draw(surf, "PASSWORD", self.t)
            for b in (self.b_login, self.b_reg): b.draw(surf, mouse)
            self._draw_security_note(surf)
        self.b_back.draw(surf, mouse)
        msg, col = self.status
        for i, line in enumerate(wrap(msg, T.font(16), 900)[:2]) if msg else []:
            text(surf, line, (230, 658 + i * 22), 16, col)
        self._draw_info(surf)

    def _draw_security_note(self, surf):
        try:
            host, _, tls = parse_server(self.server.value)
        except ValueError:
            return
        if tls:
            text(surf, "Encrypted connection (TLS).", (80, 500), 14, (150, 255, 170))
        elif is_private_host(host):
            text(surf, "Local network connection (not encrypted).", (80, 500), 14, T.MUTED)
        else:
            for i, line in enumerate(wrap("Not encrypted: your password would cross the internet in plain text. "
                                          "Use a password you don't use anywhere else, or a tls:// server.", T.font(14), 380)):
                text(surf, line, (80, 500 + i * 20), 14, (255, 190, 110))

    def _draw_manage(self, surf, r):
        text(surf, f"Signed in as {r.username}", (80, 150), 28, T.TEXT, True)
        text(surf, f"on {r.client.server}", (80, 190), 15, T.MUTED)
        mouse = pygame.mouse.get_pos()
        for b in (self.b_out, self.b_pw): b.draw(surf, mouse)
        if self.changing:
            self.old.draw(surf, "CURRENT PASSWORD", self.t); self.new.draw(surf, "NEW PASSWORD", self.t)
            self.b_upd.draw(surf, mouse)

    def _draw_info(self, surf):
        x, y = 700, 150
        rounded(surf, (22, 18, 44), pygame.Rect(x - 20, y - 24, 520, 440), 14)
        r = self.app.remote
        if r:
            text(surf, "YOUR PROFILE", (x, y), 14, T.MUTED, True)
            owned = sum(1 for c in CARDS if r.collection.get(c, 0) > 0)
            rows = [("Coins", f"{economy.COIN} {r.coins}"), ("Cards", f"{owned}/{len(CARDS)} unique, {sum(r.collection.values())} total"),
                    ("Record", f"{r.wins} wins / {r.losses} losses"), ("Story", f"{len(r.cleared)} of 8 chapters cleared"),
                    ("Decks", f"{len(r.decks)} saved, #{r.active + 1} active")]
            for i, (k, v) in enumerate(rows):
                text(surf, k, (x, y + 40 + i * 38), 15, T.MUTED, True)
                text(surf, v, (x + 120, y + 38 + i * 38), 19, T.TEXT, True)
            lines = ["Packs, selling, decks and story rewards are all decided by the server.",
                     "Story chapters and online matches run on the server while you're signed in; "
                     "offline battles from the main menu pay no coins."]
        else:
            text(surf, "WHY AN ACCOUNT?", (x, y), 14, T.MUTED, True)
            lines = ["Keep your collection, coins and decks safe on a server and use them from any computer.",
                     "The server checks every card you play, so nobody can cheat with cards they don't own.",
                     "Story mode and online matches pay out server-side.",
                     "Playing without an account still works: your local save is separate and untouched.",
                     "Hosting a game from the Online menu lets friends register on your computer."]
        yy = y + (240 if r else 36)
        for ln in lines:
            for sub in wrap(ln, T.font(15), 470):
                text(surf, sub, (x, yy), 15, T.TEXT); yy += 22
            yy += 10


class StoryLink:
    """Asks the server to run a story chapter, then hands over to the networked battle."""
    typing = False

    def __init__(self, app, ch, after):
        self.app, self.ch, self.after, self.t = app, ch, after, 0.0
        self.err = ""
        r = app.remote
        try:
            r.flush()
        except RemoteError as e:
            self.err = str(e)
        host, port, tls = parse_server(r.client.server)
        app.drop_net()
        app.net = NetClient(host, port, r.username, token=r.token, tls=tls)
        app.net.send({"t": "story_start", "chapter": ch.id})

    def _fail(self, msg):
        self.app.drop_net(); self.app.goto_story(msg)

    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE:
            self._fail("Cancelled.")

    def update(self, dt):
        self.t += dt
        if self.err:
            self._fail(self.err); return
        for m in (self.app.net.poll() if self.app.net else []):
            t = m["t"]
            if t == "welcome" and m.get("auth") != "ok":
                self.app.logout(); self.app.account_note = "Your session expired - log in again"
                self._fail("Your session expired. Log in again from the Account screen."); return
            if t == "error":
                self._fail(m["msg"]); return
            if t == "disconnected":
                self._fail(m["reason"]); return
            if t == "start":
                from .online import NetBattle
                holder = []
                def done(won, h=holder):
                    nb = h[0]
                    if nb.rewards is None:
                        self.app.drop_net(); self.app.goto_story("Connection lost before the result was recorded.")
                    else:
                        self.app.drop_net(); self.after(nb.rewards["won"], nb.rewards)
                nb = NetBattle(self.app, m, on_finish=done, leave=lambda msg: (self.app.drop_net(), self.app.goto_story(msg)),
                               label=f"Ch.{self.ch.id} {self.ch.title}")
                holder.append(nb)
                self.app.scene = nb
                return

    def draw(self, surf):
        _bg(surf, self.t)
        dots = "." * (int(self.t * 3) % 4)
        text(surf, f"Chapter {self.ch.id}: {self.ch.title}", (T.W // 2, 300), 34, (255, 215, 90), True, "center")
        text(surf, "Asking the server to set up the battle" + dots, (T.W // 2, 360), 20, T.TEXT, False, "center")
        text(surf, "Esc to cancel", (T.W // 2, 410), 14, T.MUTED, False, "center")
