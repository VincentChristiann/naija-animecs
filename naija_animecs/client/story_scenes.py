"""Story mode scenes: chapter map, dialogue, reward reveal."""
from __future__ import annotations

import math

import pygame

from ..engine import Mode
from ..roster import CARDS
from ..story import CAST, CHAPTERS, HERO, Chapter, auto_deck, build_game
from . import audio
from . import theme as T
from .art import get_portrait
from .render import Button, draw_card, rounded, text, wrap

MODE_LABEL = {Mode.DUEL: "1v1 DUEL", Mode.TEAMS: "2v2 TEAM", Mode.FFA: "FREE-FOR-ALL"}
MODE_COL = {Mode.DUEL: (0, 120, 70), Mode.TEAMS: (40, 90, 170), Mode.FFA: (160, 60, 90)}


def _backdrop(surf, t, tint=(20, 16, 44)):
    surf.fill(T.BG)
    for y in range(0, T.H, 4):
        pygame.draw.line(surf, T.lerp(tint, (8, 6, 18), y / T.H), (0, y), (T.W, y))
    for i in range(30):   # drifting fireflies
        x = (i * 211 + t * (8 + i % 5 * 3)) % T.W
        y = (i * 97 + math.sin(t * .6 + i) * 30) % T.H
        pygame.draw.circle(surf, (255, 240, 170), (int(x), int(y)), 1 + i % 2)


class Dialogue:
    """Visual-novel style conversation. Click / Space to advance, Esc to skip."""
    def __init__(self, app, lines, place, on_done, title=""):
        self.app, self.lines, self.place, self.on_done, self.title = app, lines, place, on_done, title
        self.i, self.chars, self.t = 0, 0.0, 0.0
        self.done = False

    def _full(self):
        return len(self.lines[self.i][1])

    def advance(self):
        if self.chars < self._full():
            self.chars = self._full()
        elif self.i + 1 < len(self.lines):
            self.i += 1; self.chars = 0
        else:
            self.finish()

    def finish(self):
        if not self.done:
            self.done = True
            self.on_done()

    def handle_event(self, ev):
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1: self.advance()
        elif ev.type == pygame.KEYDOWN:
            if ev.key in (pygame.K_SPACE, pygame.K_RETURN): self.advance()
            elif ev.key == pygame.K_ESCAPE: self.finish()

    def update(self, dt):
        self.t += dt
        self.chars = min(self._full(), self.chars + dt * 55)

    def draw(self, surf):
        _backdrop(surf, self.t, (36, 20, 56))
        text(surf, self.place, (T.W // 2, 26), 20, T.MUTED, True, "center")
        if self.title: text(surf, self.title, (T.W // 2, 54), 30, (255, 215, 90), True, "center")
        speaker, line = self.lines[self.i]
        # show everyone who has spoken so far, highlight the current speaker
        seen = []
        for s, _ in self.lines[: self.i + 1]:
            if s in CAST and s not in seen: seen.append(s)
        seen = seen[-2:]
        if "Tunde" not in seen and speaker != "Tunde":
            pass
        for s in seen:
            hero = s == "Tunde"
            r = pygame.Rect(0, 0, 360, 280); r.midbottom = (300 if hero else T.W - 300, 520)
            img = pygame.transform.smoothscale(get_portrait(CAST[s]), r.size)
            if s != speaker:
                img.fill((110, 110, 130), special_flags=pygame.BLEND_MULT)
            else:
                r.y -= 8 + int(math.sin(self.t * 4) * 3)
            rounded(surf, (0, 0, 0), r.inflate(10, 10), 14)
            surf.blit(img, r)
            pygame.draw.rect(surf, (255, 230, 120) if s == speaker else (60, 50, 90), r.inflate(10, 10), 3, border_radius=14)
        box = pygame.Rect(60, 540, T.W - 120, 170)
        rounded(surf, (18, 14, 34), box, 16); rounded(surf, (255, 230, 120), box, 16, 2)
        tag = pygame.Rect(box.x + 24, box.y - 20, 240, 36)
        rounded(surf, (90, 50, 150), tag, 10)
        text(surf, speaker, tag.center, 20, T.TEXT, True, "center")
        shown = line[: int(self.chars)]
        for j, l in enumerate(wrap(shown, T.font(24), box.w - 60)[:4]):
            text(surf, l, (box.x + 30, box.y + 28 + j * 32), 24, T.TEXT)
        if self.chars >= self._full():
            text(surf, "click to continue  >", (box.right - 24, box.bottom - 30), 15, (255, 230, 120), False, "bottomright")
        text(surf, "Esc: skip", (T.W - 16, T.H - 22), 12, T.MUTED, False, "topright")


class RewardScreen:
    def __init__(self, app, card_ids, chapter, on_done, coins=0):
        self.coins = coins
        self.app, self.cards, self.ch, self.on_done, self.t = app, [CARDS[c] for c in card_ids], chapter, on_done, 0.0
        self.btn = Button((T.W // 2 - 110, 650, 220, 54), "Continue", on_done, 22, color=(0, 110, 60))
        audio.play("victory"); self._coin_played = False

    def handle_event(self, ev):
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1: self.btn.click(ev.pos)
        if ev.type == pygame.KEYDOWN and ev.key in (pygame.K_SPACE, pygame.K_RETURN): self.on_done()

    def update(self, dt):
        self.t += dt
        if self.coins and not self._coin_played and self.t > 1.2:
            self._coin_played = True; audio.play("coin")

    def draw(self, surf):
        _backdrop(surf, self.t, (50, 40, 20))
        text(surf, "CHAPTER COMPLETE!", (T.W // 2, 60), 54, (255, 215, 90), True, "center")
        text(surf, f"{self.ch.title}", (T.W // 2, 112), 22, T.MUTED, False, "center")
        if self.cards:
            text(surf, "NEW CARD" + ("S" if len(self.cards) > 1 else "") + " UNLOCKED", (T.W // 2, 160), 26, T.TEXT, True, "center")
        n = len(self.cards)
        for i, c in enumerate(self.cards):
            k = min(1, max(0, self.t * 1.5 - i * 0.4))
            img = draw_card(c)
            w = max(2, int(img.get_width() * 1.2 * abs(math.cos((1 - k) * math.pi / 2))))
            img = pygame.transform.smoothscale(img, (w, int(img.get_height() * 1.2)))
            cx = T.W // 2 + (i - (n - 1) / 2) * 280
            r = img.get_rect(center=(cx, 400 + math.sin(self.t * 2 + i) * 5))
            glow = pygame.Surface((r.w + 60, r.h + 60), pygame.SRCALPHA)
            pygame.draw.ellipse(glow, (*T.RARITY[c.rarity.value][0], 70), glow.get_rect())
            surf.blit(glow, glow.get_rect(center=r.center))
            surf.blit(img, r)
        if not self.cards:
            text(surf, "No new cards (replay)", (T.W // 2, 380), 24, T.MUTED, False, "center")
        if self.coins:
            text(surf, f"+{self.coins} coins", (T.W // 2, 615), 28, (255, 215, 90), True, "center")
        self.btn.draw(surf, pygame.mouse.get_pos())


class StoryMap:
    NODE_POS = [(150, 540), (300, 400), (470, 520), (640, 380), (790, 520), (930, 380), (1060, 500), (1170, 330)]

    def __init__(self, app, message=""):
        self.app, self.t, self.sel, self.msg = app, 0.0, None, (message, 3.5 if message else 0)
        self.sel = app.profile.next_chapter if not app.profile.complete else None
        self.confirm_reset = 0.0
        self.start_btn = Button((T.W - 300, 650, 250, 54), "START CHAPTER", self.start, 22, color=(0, 120, 70))
        self.back_btn = Button((20, 20, 110, 38), "< Menu", app.goto_menu, 16)
        self.deck_btn = Button((560, 592, 150, 26), "Edit deck", lambda: app.goto_decks(app.goto_story), 13, color=(40, 90, 170))
        self.reset_btn = Button((T.W - 150, 20, 130, 38), "Reset save", self.reset, 14, color=(90, 40, 50))

    def reset(self):
        if self.confirm_reset > 0:
            self.app.save.reset(); self.app.goto_story()
        else:
            self.confirm_reset = 3.0; self.reset_btn.label = "Sure? click"

    def start(self):
        if not self.sel: return
        errs = self.app.profile.deck_errors()
        if errs:
            self.msg = (f"Your active deck isn't ready: {errs[0]}", 3.5); return
        self.app.play_chapter(CHAPTERS[self.sel - 1])

    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE: self.app.goto_menu()
        if ev.type != pygame.MOUSEBUTTONDOWN or ev.button != 1: return
        if self.back_btn.click(ev.pos) or (self.app.remote is None and self.reset_btn.click(ev.pos)) or self.deck_btn.click(ev.pos): return
        if self.sel and self.start_btn.click(ev.pos): return
        for ch, pos in zip(CHAPTERS, self.NODE_POS):
            if math.dist(ev.pos, pos) < 34 and self.app.profile.unlocked(ch.id):
                self.sel = ch.id; return
            if math.dist(ev.pos, pos) < 34:
                self.msg = (f"Clear chapter {ch.id - 1} first!", 2.0)

    def update(self, dt):
        self.t += dt
        if self.msg[1] > 0: self.msg = (self.msg[0], self.msg[1] - dt)
        if self.confirm_reset > 0:
            self.confirm_reset -= dt
            if self.confirm_reset <= 0: self.reset_btn.label = "Reset save"

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        _backdrop(surf, self.t, (18, 40, 40))
        text(surf, "THE ROAD TO LEGEND", (T.W // 2, 30), 40, (255, 215, 90), True, "center")
        sv = self.app.profile
        if self.app.remote is not None:
            text(surf, f"Online as @{self.app.remote.username} - chapters run on the server", (20, 740), 13, (150, 255, 170))
        text(surf, f"Cleared {len(sv.cleared)}/{len(CHAPTERS)}   |   Cards owned {sum(sv.collection.values())}   |   W {sv.wins} - L {sv.losses}",
             (T.W // 2, 72), 15, T.MUTED, False, "center")
        pts = self.NODE_POS
        for a, b in zip(pts, pts[1:]):
            pygame.draw.line(surf, (50, 70, 70), a, b, 10)
        for (a, b), ch in zip(zip(pts, pts[1:]), CHAPTERS):
            if ch.id in sv.cleared:
                pygame.draw.line(surf, T.NAIJA_GREEN, a, b, 10)
        for ch, p in zip(CHAPTERS, pts):
            cleared, unlocked = ch.id in sv.cleared, sv.unlocked(ch.id)
            r = 40 if ch.boss else 32
            col = T.NAIJA_GREEN if cleared else ((255, 200, 70) if unlocked else (60, 56, 76))
            if unlocked and not cleared:
                r += int(3 * math.sin(self.t * 4))
            if ch.id == self.sel:
                pygame.draw.circle(surf, (255, 255, 255), p, r + 8, 3)
            pygame.draw.circle(surf, (0, 0, 0), p, r + 3)
            pygame.draw.circle(surf, col, p, r)
            text(surf, "X" if False else ("OK" if cleared else str(ch.id)), p, 22 if not cleared else 20, (10, 10, 20), True, "center", False)
            if ch.boss:
                text(surf, "BOSS", (p[0], p[1] - r - 14), 13, (255, 110, 110), True, "center")
            text(surf, ch.place.split(",")[0], (p[0], p[1] + r + 14), 13, T.TEXT if unlocked else T.MUTED, False, "center")
        # deck strip
        d = sv.deck
        errs = sv.deck_errors()
        text(surf, f"YOUR STORY DECK: {d['name']}", (30, 598), 13, T.MUTED, True)
        if errs: text(surf, "  - " + errs[0], (300, 598), 13, T.BAD, True)
        deck_cards = sorted((CARDS[c] for c in d["cards"]), key=lambda c: (-c.rarity.order, c.cost))
        for i, c in enumerate(deck_cards):
            r = pygame.Rect(30 + i * 62, 620, 58, 80)
            col = T.RARITY[c.rarity.value][0]
            rounded(surf, col, r, 6)
            surf.blit(pygame.transform.smoothscale(get_portrait(c), (50, 38)), (r.x + 4, r.y + 4))
            text(surf, c.name.split()[0][:7], (r.centerx, r.y + 44), 10, (10, 10, 20), True, "center", False)
            text(surf, str(c.cost), (r.centerx, r.y + 62), 14, (10, 10, 20), True, "center", False)
            if r.collidepoint(mouse):
                surf.blit(draw_card(c), (min(r.x, T.W - 210), r.y - 300))
        # briefing panel
        if self.sel:
            self._briefing(surf, CHAPTERS[self.sel - 1], mouse)
        self.back_btn.draw(surf, mouse); self.app.remote is None and self.reset_btn.draw(surf, mouse); self.deck_btn.draw(surf, mouse)
        if self.msg[1] > 0:
            text(surf, self.msg[0], (T.W // 2, 112), 22, (255, 210, 120), True, "center")

    def _briefing(self, surf, ch: Chapter, mouse):
        # top-left panel so it never covers the road
        box = pygame.Rect(30, 90, 470, 214)
        rounded(surf, (24, 20, 46), box, 14); rounded(surf, MODE_COL[ch.mode], box, 14, 2)
        text(surf, f"Ch.{ch.id}  {ch.title}", (box.x + 16, box.y + 12), 26, T.TEXT, True)
        text(surf, ch.place, (box.x + 16, box.y + 46), 14, T.MUTED)
        badge = pygame.Rect(box.right - 150, box.y + 44, 134, 24)
        rounded(surf, MODE_COL[ch.mode], badge, 8); text(surf, MODE_LABEL[ch.mode], badge.center, 13, T.TEXT, True, "center", False)
        for j, l in enumerate(wrap(ch.blurb, T.font(15), box.w - 32)[:3]):
            text(surf, l, (box.x + 16, box.y + 72 + j * 20), 15, T.TEXT)
        text(surf, "Rule: " + ch.rule, (box.x + 16, box.y + 128), 13, (255, 210, 120))
        foes = ", ".join(f.name for f in ch.foes)
        text(surf, "Foes: " + foes, (box.x + 16, box.y + 152), 13, (255, 150, 150))
        sv = self.app.profile
        if ch.id in sv.cleared:
            text(surf, "Replay: no new rewards", (box.x + 16, box.bottom - 12), 12, T.MUTED, False, "bottomleft")
        else:
            text(surf, "Rewards: " + ", ".join(CARDS[c].name for c in ch.rewards), (box.x + 16, box.bottom - 12), 12, T.GOOD, False, "bottomleft")
        self.start_btn.rect = pygame.Rect(box.right + 14, box.y + 150, 230, 54)
        self.start_btn.draw(surf, mouse)
