"""Battle scene: 1v1, 2v2 and free-for-all against bots."""
from __future__ import annotations

import math

import pygame

from .. import ai
from ..cards import Target as TG
from ..engine import BOARD_SIZE, Game, GameError, Mode
from . import audio
from . import theme as T
from .render import (CARD_H, CARD_W, Beam, Button, Floater, Particles, bar, draw_card,
                     draw_fighter, rounded, text, wrap)

MAIN_W = 1000          # board area; sidebar to the right
SIDE_X = 1010
BOT_DELAY = 0.85


class Battle:
    drive_bots = True      # NetBattle turns this off: the server drives everyone

    def __init__(self, app, mode: Mode, seed=None, game: Game | None = None, on_finish=None, label="", player_deck=None):
        self.app, self.mode, self.me = app, mode, 0
        self.on_finish, self.label, self._finished = on_finish, label, False
        n = 2 if mode is Mode.DUEL else 4
        if game is None:
            names = ["You"] + {Mode.DUEL: ["Rival"], Mode.TEAMS: ["Ally", "Rival A", "Rival B"],
                               Mode.FFA: ["Rival A", "Rival B", "Rival C"]}[mode]
            if mode is Mode.TEAMS:
                names = ["You", "Rival A", "Ally", "Rival B"]   # seats 0,2 are a team
            game = Game.new(mode, names, [False] + [True] * (n - 1), seed, player_deck=player_deck)
        self.game = game
        self.coins_won = None
        self.sel: int | None = None            # selected fighter uid
        self.pending: tuple[int, int, TG] | None = None   # (fighter uid, move idx, target kind)
        self.floaters: list = []
        self.fx = Particles()
        self.cam = 0.0                 # camera-shake amplitude (px), decays
        self._canvas = None
        self._over_sound = False
        self.beams: list = []
        self.shake: dict[int, float] = {}
        self.flash: dict[int, tuple] = {}
        self.toast = ("", 0.0)
        self.banner = ("", 0.0)
        self.t = 0.0
        self.bot_gen = None
        self.bot_timer = 0.9
        self.last_active = -1
        self.log_seen = 0
        self.rects: dict[int, pygame.Rect] = {}
        self.end_btn = Button((SIDE_X + 10, 150, 240, 46), "END TURN", self.end_turn, 22, color=(0, 110, 60))
        if on_finish:   # story battle: one Continue button, result reported via callback
            self.over_btns = [Button((540, 470, 200, 50), "Continue", self._continue, color=(0, 110, 60))]
        else:
            self.over_btns = [Button((440, 470, 180, 50), "Rematch", lambda: app.start_battle(mode)),
                              Button((640, 470, 180, 50), "Main Menu", app.goto_menu)]
        self.hand_rects: list[pygame.Rect] = []
        self.move_btns: list[tuple[Button, int]] = []
        self.rects = self.layout()      # scenes can be drawn before their first update()

    # ---------- helpers ----------
    def _continue(self):
        if not self._finished:
            self._finished = True
            self.on_finish(self.g.winner_team == self.team_of(self.me))

    @property
    def g(self) -> Game:
        return self.game

    def my_turn(self) -> bool:
        return not self.g.over and self.g.active.pid == self.me

    def say(self, msg):
        self.toast = (msg, 2.0)
        audio.play("error")

    def team_of(self, pid):
        return self.g.players[pid].team

    def relation(self, pid):
        if pid == self.me: return "you"
        return "ally" if self.team_of(pid) == self.team_of(self.me) else "foe"

    # ---------- layout ----------
    def layout(self) -> dict:
        rects: dict[int, pygame.Rect] = {}
        others = [p for p in self.g.players if p.pid != self.me]
        zw = MAIN_W // len(others)
        self.zones = {}
        for i, p in enumerate(others):
            z = pygame.Rect(i * zw + 4, 44, zw - 8, 252)
            self.zones[p.pid] = z
            fw = min(140, (z.w - 8) // BOARD_SIZE - 8); fh = int(fw * 0.78) + 70
            for j, f in enumerate(p.board):
                x = z.x + 8 + j * (fw + 8) + (z.w - 16 - BOARD_SIZE * (fw + 8)) // 2 + 4
                rects[f.uid] = pygame.Rect(x, z.y + 40, fw, fh)
        mz = pygame.Rect(4, 304, MAIN_W - 8, 250)
        self.zones[self.me] = mz
        me = self.g.players[self.me]
        fw = 152; fh = int(fw * 0.78) + 70
        total = BOARD_SIZE * (fw + 14) - 14
        for j, f in enumerate(me.board):
            rects[f.uid] = pygame.Rect(mz.centerx - total // 2 + j * (fw + 14), mz.y + 30, fw, fh)
        return rects

    # ---------- actions ----------
    def _snapshot(self):
        return {f.uid: (f.hp, f.shield, f.owner) for p in self.g.players for f in p.board}

    def _act(self, fn, src_uid=None):
        before_rects = dict(self.rects) if self.rects else self.layout()
        before = self._snapshot()
        uid_before_stun = {f.uid: f.stun for p in self.g.players for f in p.board}
        fn()
        if callable(src_uid):
            src_uid = src_uid()
        src_rect = before_rects.get(src_uid)
        self.rects = self.layout()
        after = self._snapshot()
        loud = False
        for uid, (hp, sh, owner) in before.items():
            r = before_rects.get(uid) or self.rects.get(uid)
            if r is None:
                continue
            if uid not in after:
                self.floaters.append(Floater("K.O.!", r.center, (255, 90, 90), 1.4, 34))
                self.fx.emit(r.center, (255, 120, 90), 46, 360, 1.0, 6)
                self.fx.emit(r.center, (255, 255, 255), 14, 200, 0.6, 4)
                audio.play("ko"); self.cam = max(self.cam, 12); loud = True
                if src_rect: self.beams.append(Beam(src_rect.center, r.center, (255, 90, 90)))
                continue
            nhp, nsh, _ = after[uid]
            r = self.rects.get(uid, r)
            if nhp < hp:
                dmg = hp - nhp
                self.floaters.append(Floater(f"-{dmg}", r.center, (255, 90, 90), 1.1, 26 + min(14, dmg)))
                self.shake[uid] = 0.35; self.flash[uid] = ((255, 60, 60), 0.3)
                self.fx.emit(r.center, (255, 150, 90), 10 + dmg, 260, 0.6, 4)
                if not loud:
                    audio.play("hit_big" if dmg >= 9 else "hit")
                self.cam = max(self.cam, min(10, dmg * 0.8))
                if src_rect and src_uid != uid: self.beams.append(Beam(src_rect.center, r.center, (255, 120, 80)))
            elif nhp > hp:
                self.floaters.append(Floater(f"+{nhp - hp}", r.center, (110, 255, 150)))
                self.flash[uid] = ((90, 255, 140), 0.3)
                self.fx.emit(r.center, (120, 255, 160), 12, 120, 0.9, 4, gravity=-60)
                audio.play("heal")
                if src_rect and src_uid != uid: self.beams.append(Beam(src_rect.center, r.center, (110, 255, 150)))
            if nsh > sh and nhp >= hp:
                self.floaters.append(Floater(f"+{nsh - sh} shield", (r.centerx, r.y + 30), (140, 200, 255), 1.0, 20))
                self.fx.emit(r.center, (150, 210, 255), 10, 140, 0.7, 3, gravity=0)
                audio.play("shield")
            elif nsh < sh and nhp == hp:
                self.floaters.append(Floater(f"-{sh - nsh} shield", (r.centerx, r.y + 30), (140, 200, 255), 1.0, 20))
        for uid in after:
            if uid not in before and uid in self.rects:
                r = self.rects[uid]
                legendary = self.g.find_fighter(uid).card.rarity.value in ("Legendary", "Unique")
                self.floaters.append(Floater("DEPLOYED!", r.center, (255, 230, 120), 1.2, 24))
                self.flash[uid] = ((255, 240, 160), 0.5)
                self.fx.emit(r.midbottom, (255, 230, 140), 36 if legendary else 18, 260, 1.0, 4, gravity=-120, up=120)
                audio.play("deploy")
                if legendary: self.cam = max(self.cam, 7)
        stunned = [f for p in self.g.players for f in p.board if f.stun > 0 and uid_before_stun.get(f.uid, 0) == 0]
        if stunned: audio.play("stun")

    def end_turn(self):
        if self.my_turn():
            self.sel = self.pending = None
            self.bot_gen = None
            self._act(self.g.end_turn)

    def try_play(self, idx):
        try:
            self._act(lambda: self.g.play_card(idx))
        except GameError as e:
            self.say(str(e))

    def try_move(self, uid, midx, target_uid=None):
        try:
            self._act(lambda: self.g.use_move(uid, midx, target_uid), src_uid=uid)
            self.pending = None
            f = self.g.find_fighter(uid)
            if not f or f.acted: self.sel = None
        except GameError as e:
            self.say(str(e)); self.pending = None

    def choose_move(self, uid, idx):
        f = self.g.find_fighter(uid)
        m = f.card.moves[idx]
        if not self.g.can_use(f, idx):
            if f.acted: self.say(f"{f.name} already acted")
            elif f.stun: self.say(f"{f.name} is stunned")
            elif f.cooldowns.get(idx, 0) > 0: self.say(f"{m.name} cooldown: {f.cooldowns[idx]}")
            else: self.say(f"Need {m.cost} Vibes")
            return
        if m.needs_choice:
            kind = next(e.target for e in m.effects if e.target in (TG.ENEMY, TG.ALLY))
            self.pending = (uid, idx, kind)
        else:
            self.try_move(uid, idx)

    # ---------- events ----------
    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN:
            if ev.key == pygame.K_ESCAPE:
                if self.pending or self.sel: self.pending = self.sel = None
                elif self.on_finish and not self.g.over: self.say("Finish the fight! (Story battles can't be left)")
                else: self.app.goto_menu()
            elif ev.key == pygame.K_SPACE: self.end_turn()
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 3:
            self.pending = self.sel = None
        if ev.type != pygame.MOUSEBUTTONDOWN or ev.button != 1:
            return
        pos = ev.pos
        if self.g.over:
            for b in self.over_btns:
                if b.click(pos): return
            return
        if not self.my_turn():
            return
        if self.end_btn.click(pos): return
        for b, idx in self.move_btns:
            if self.sel is not None and b.rect.collidepoint(pos):
                self.choose_move(self.sel, idx); return
        # target selection takes priority
        if self.pending:
            uid, midx, kind = self.pending
            legal = {f.uid for f in self.g.valid_targets(self.me, kind)}
            for tuid, r in self.rects.items():
                if r.collidepoint(pos) and tuid in legal:
                    self.try_move(uid, midx, tuid); return
            self.pending = None
        # hand
        for i in reversed(range(len(self.hand_rects))):
            if self.hand_rects[i].collidepoint(pos):
                self.try_play(i); return
        # own fighters
        for f in self.g.players[self.me].board:
            if self.rects.get(f.uid) and self.rects[f.uid].collidepoint(pos):
                self.sel = None if self.sel == f.uid else f.uid
                return
        self.sel = None

    # ---------- update ----------
    def update(self, dt):
        self.t += dt
        self.rects = self.layout()
        self.floaters = [f for f in self.floaters if f.update(dt)]
        self.fx.update(dt)
        self.cam = max(0.0, self.cam - dt * 28)
        self.beams = [b for b in self.beams if b.update(dt)]
        for d in (self.shake,):
            for k in list(d):
                d[k] -= dt
                if d[k] <= 0: del d[k]
        for k in list(self.flash):
            c, tl = self.flash[k]
            if tl - dt <= 0: del self.flash[k]
            else: self.flash[k] = (c, tl - dt)
        if self.toast[1] > 0: self.toast = (self.toast[0], self.toast[1] - dt)
        if self.banner[1] > 0: self.banner = (self.banner[0], self.banner[1] - dt)
        if self.g.over:
            if not self._over_sound:
                self._over_sound = True
                audio.music(None)
                audio.play("victory" if self.g.winner_team == self.team_of(self.me) else "defeat")
            if self.coins_won is None:
                self.coins_won = 0
                if not self.on_finish and self.app.remote is None and self.g.winner_team == self.team_of(self.me):
                    self.coins_won = self.app.save.record_quick_win(self.mode.value)     # accounts earn only from server-run matches
            return
        a = self.g.active
        if a.pid != self.last_active:
            self.last_active = a.pid
            self.bot_gen = None
            self.bot_timer = BOT_DELAY
            if a.pid == self.me:
                self.banner = ("YOUR TURN", 1.3)
                if self.g.turn_no > 1: audio.play("turn")
        if a.is_ai and self.drive_bots:
            self.bot_timer -= dt
            if self.bot_timer <= 0:
                if self.bot_gen is None:
                    self.bot_gen = ai.turn_steps(self.g)
                before = self.g.active.pid
                holder = {}
                try:
                    self._act(lambda: holder.setdefault("v", next(self.bot_gen)),
                              src_uid=lambda: holder["v"][1].uid if holder.get("v") and holder["v"][0] == "move" else None)
                except StopIteration:
                    self.bot_gen = None      # turn finished; next bot turn gets a fresh plan
                self.bot_timer = BOT_DELAY

    # ---------- draw ----------
    def draw(self, surf):
        shake = self.cam if self.app.save.settings.get("shake", True) else 0.0
        if shake < 0.5:
            self._draw_all(surf); return
        if self._canvas is None:
            self._canvas = pygame.Surface(surf.get_size())
        self._draw_all(self._canvas)
        import random
        surf.fill(T.BG)
        surf.blit(self._canvas, (int(random.uniform(-shake, shake)), int(random.uniform(-shake, shake))))

    def _draw_all(self, surf):
        mouse = pygame.mouse.get_pos()
        surf.fill(T.BG)
        for i in range(0, T.H, 4):   # soft vignette bands
            pygame.draw.line(surf, T.lerp((20, 16, 40), (10, 8, 20), i / T.H), (0, i), (T.W, i))
        # naija stripe
        pygame.draw.rect(surf, T.NAIJA_GREEN, (0, 0, MAIN_W, 4)); pygame.draw.rect(surf, (255, 255, 255), (0, 4, MAIN_W, 2))
        self._draw_zones(surf)
        legal = set()
        if self.pending:
            legal = {f.uid for f in self.g.valid_targets(self.me, self.pending[2])}
        hover_f = None
        for p in self.g.players:
            for f in p.board:
                r = self.rects.get(f.uid)
                if not r: continue
                off = (0, 0)
                if f.uid in self.shake:
                    off = (int(math.sin(self.t * 70) * 6), 0)
                rr = r.move(off)
                can_act = (p.pid == self.me and self.my_turn() and not f.acted and f.stun <= 0)
                draw_fighter(surf, f, rr, selected=(f.uid == self.sel), targetable=f.uid in legal,
                             ready=can_act, t=self.t, dim=f.acted and p.pid == self.me)
                if f.uid in self.flash:
                    c, tl = self.flash[f.uid]
                    ov = pygame.Surface(rr.size, pygame.SRCALPHA)
                    pygame.draw.rect(ov, (*c, int(150 * tl / 0.3)), ov.get_rect(), border_radius=10)
                    surf.blit(ov, rr)
                if r.collidepoint(mouse): hover_f = f
        for b in self.beams: b.draw(surf)
        self.fx.draw(surf)
        self._draw_hand(surf, mouse)
        self._draw_sidebar(surf, mouse)
        for fl in self.floaters: fl.draw(surf)
        # hover detail card for fighters
        if hover_f and not self.pending:
            card = draw_card(hover_f.card)
            r = self.rects[hover_f.uid]
            x = r.right + 10 if r.right + 10 + CARD_W < MAIN_W else r.x - CARD_W - 10
            y = max(8, min(T.H - CARD_H - 8, r.centery - CARD_H // 2))
            surf.blit(card, (x, y))
        if self.pending:
            text(surf, "Choose a target  (right-click / Esc to cancel)", (MAIN_W // 2, 568), 20, (255, 210, 120), True, "center")
        if self.banner[1] > 0:
            k = min(1, self.banner[1] / 0.4)
            ov = pygame.Surface((MAIN_W, 90), pygame.SRCALPHA); ov.fill((0, 0, 0, int(150 * k)))
            surf.blit(ov, (0, 330))
            text(surf, self.banner[0], (MAIN_W // 2, 375), 46, (255, 255, 255), True, "center")
        if self.toast[1] > 0:
            r = text(surf, self.toast[0], (MAIN_W // 2, 545), 20, (255, 255, 255), True, "midbottom")
            pygame.draw.rect(surf, (140, 30, 50), r.inflate(24, 12), border_radius=10)
            text(surf, self.toast[0], (MAIN_W // 2, 545), 20, (255, 255, 255), True, "midbottom", False)
        if self.g.over:
            self._draw_over(surf, mouse)

    def _draw_zones(self, surf):
        for pid, z in self.zones.items():
            p = self.g.players[pid]
            rel = self.relation(pid)
            col = {"you": (30, 90, 60), "ally": (30, 80, 90), "foe": (90, 30, 50)}[rel]
            rounded(surf, T.lerp(T.PANEL, col, .45), z, 12)
            border = (255, 230, 120) if p is self.g.active and not self.g.over else col
            rounded(surf, border, z, 12, 3 if p is self.g.active else 1)
            tag = {"you": "YOU", "ally": "ALLY", "foe": "FOE"}[rel]
            label = f"{p.name}  [{tag}]" + ("  - OUT" if p.eliminated else "")
            text(surf, label, (z.x + 12, z.y + 8), 17, T.TEXT, True)
            info = f"Deck {len(p.deck)}  Hand {len(p.hand)}  Vibes {p.vibes}/{p.max_vibes}"
            text(surf, info, (z.right - 12, z.y + 10), 13, T.VIBE, False, "topright")
            if p.eliminated:
                ov = pygame.Surface(z.size, pygame.SRCALPHA); ov.fill((0, 0, 0, 140)); surf.blit(ov, z)

    def _draw_hand(self, surf, mouse):
        me = self.g.players[self.me]
        n = len(me.hand)
        self.hand_rects = []
        if not n: return
        step = min(CARD_W + 8, (MAIN_W - CARD_W - 20) / max(1, n - 1)) if n > 1 else 0
        x0 = (MAIN_W - (CARD_W + step * (n - 1))) / 2
        rects = []
        for i in range(n):
            rects.append(pygame.Rect(int(x0 + i * step), 592, CARD_W, CARD_H))
        hov = None
        if not self.g.over and (not self.pending):
            for i in reversed(range(n)):
                visible = rects[i] if i == n - 1 else pygame.Rect(rects[i].x, rects[i].y - 120, int(step), CARD_H + 120)
                if visible.collidepoint(mouse) and mouse[1] > 440:
                    hov = i; break
        for i, c in enumerate(me.hand):
            r = rects[i].copy()
            if i == hov: r.y = T.H - CARD_H - 4
            self.hand_rects.append(pygame.Rect(r.x, r.y, int(step) if (i != hov and i < n - 1) else CARD_W, CARD_H))
        # hit-rects: only the visible strip counts unless hovered
        for i in range(n):
            if i == hov: continue
            surf.blit(draw_card(me.hand[i], affordable=me.vibes >= me.hand[i].cost), rects[i])
        if hov is not None:
            r = self.hand_rects[hov]
            surf.blit(draw_card(me.hand[hov], affordable=me.vibes >= me.hand[hov].cost), (r.x, r.y))
            self.hand_rects[hov] = pygame.Rect(r.x, r.y, CARD_W, CARD_H)

    def _draw_sidebar(self, surf, mouse):
        rounded(surf, T.PANEL, pygame.Rect(SIDE_X, 6, T.W - SIDE_X - 6, T.H - 12), 14)
        g = self.g
        text(surf, f"Turn {g.turn_no}", (SIDE_X + 14, 16), 20, T.TEXT, True)
        text(surf, self.label or self.mode.value, (T.W - 20, 20), 15, T.MUTED, False, "topright")
        me = g.players[self.me]
        text(surf, "VIBES", (SIDE_X + 14, 54), 13, T.MUTED, True)
        for i in range(10):
            r = pygame.Rect(SIDE_X + 14 + i * 24, 76, 20, 26)
            col = T.VIBE if i < me.vibes else ((70, 90, 120) if i < me.max_vibes else (40, 36, 56))
            rounded(surf, col, r, 5)
        text(surf, f"{me.vibes}/{me.max_vibes}", (T.W - 18, 54), 15, T.VIBE, True, "topright")
        text(surf, f"Active: {g.active.name}", (SIDE_X + 14, 112), 15, (255, 230, 120), True)
        self.end_btn.enabled = self.my_turn()
        self.end_btn.draw(surf, mouse)
        # moves
        self.move_btns = []
        y = 210
        f = g.find_fighter(self.sel) if self.sel is not None else None
        if f and f.owner == self.me:
            text(surf, f"{f.name} - moves", (SIDE_X + 14, y), 15, T.TEXT, True); y += 24
            for i, m in enumerate(f.card.moves):
                rect = pygame.Rect(SIDE_X + 10, y, 240, 62)
                ok = g.can_use(f, i)
                hot = ok and rect.collidepoint(mouse)
                rounded(surf, (70, 56, 130) if hot else ((46, 38, 86) if ok else (34, 30, 46)), rect, 9)
                rounded(surf, (255, 230, 120) if (self.pending and self.pending[:2] == (f.uid, i)) else (20, 14, 30), rect, 9, 2)
                cd = f.cooldowns.get(i, 0)
                text(surf, m.name, (rect.x + 8, rect.y + 5), 14, T.TEXT if ok else T.MUTED, True)
                meta = f"{m.cost}v" + (f"  CD {cd}" if cd else (f"  cd {m.cooldown}" if m.cooldown else ""))
                text(surf, meta, (rect.right - 8, rect.y + 6), 12, T.VIBE if ok else T.MUTED, False, "topright")
                for j, line in enumerate(wrap(m.description, T.font(11), 224)[:3]):
                    text(surf, line, (rect.x + 8, rect.y + 24 + j * 12), 11, T.MUTED, False)
                btn = Button(rect, "", lambda: None); self.move_btns.append((btn, i))
                y += 68
        else:
            text(surf, "Click a card to deploy it,", (SIDE_X + 14, y), 13, T.MUTED); 
            text(surf, "click a fighter to use moves.", (SIDE_X + 14, y + 16), 13, T.MUTED)
            text(surf, "Space = End Turn", (SIDE_X + 14, y + 36), 13, T.MUTED)
        # log
        ly = 440
        text(surf, "BATTLE LOG", (SIDE_X + 14, ly), 13, T.MUTED, True)
        lines = []
        for l in g.log[-40:]:
            lines += wrap(l.strip(), T.font(12), 236) if not l.startswith("---") else [l.strip("- ")]
        lines = lines[-int((T.H - ly - 36) / 14):]
        for i, l in enumerate(lines):
            text(surf, l, (SIDE_X + 14, ly + 22 + i * 14), 12, (255, 230, 120) if (l.startswith("Turn") or l.endswith(")")) and "Vibes" in l else T.MUTED, False)

    def _draw_over(self, surf, mouse):
        ov = pygame.Surface((T.W, T.H), pygame.SRCALPHA); ov.fill((0, 0, 0, 190)); surf.blit(ov, (0, 0))
        win = self.g.winner_team == self.team_of(self.me)
        text(surf, "VICTORY!" if win else "DEFEAT", (T.W // 2, 300), 96, (255, 215, 90) if win else (240, 90, 100), True, "center")
        winners = ", ".join(p.name for p in self.g.players if p.team == self.g.winner_team)
        text(surf, f"Winner: {winners}   -   {self.g.turn_no} turns", (T.W // 2, 390), 24, T.TEXT, False, "center")
        if self.coins_won:
            text(surf, f"+{self.coins_won} coins", (T.W // 2, 430), 26, (255, 215, 90), True, "center")
        for b in self.over_btns: b.draw(surf, mouse)
