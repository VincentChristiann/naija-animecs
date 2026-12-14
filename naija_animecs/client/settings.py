"""Settings and How-to-Play screens."""
from __future__ import annotations

import pygame

from .. import __version__
from .. import paths
from . import audio
from . import theme as T
from .render import Button, draw_card, rounded, text, wrap


class Slider:
    def __init__(self, rect, key, label):
        self.rect, self.key, self.label, self.drag = pygame.Rect(rect), key, label, False

    def value_at(self, x):
        return max(0.0, min(1.0, (x - self.rect.x) / self.rect.w))

    def draw(self, surf, value):
        text(surf, self.label, (self.rect.x, self.rect.y - 26), 17, T.TEXT, True)
        text(surf, f"{int(value * 100)}%", (self.rect.right, self.rect.y - 26), 17, T.VIBE, True, "topright")
        track = pygame.Rect(self.rect.x, self.rect.centery - 5, self.rect.w, 10)
        rounded(surf, (40, 34, 66), track, 5)
        rounded(surf, T.VIBE, pygame.Rect(track.x, track.y, int(track.w * value), track.h), 5)
        pygame.draw.circle(surf, (255, 255, 255), (self.rect.x + int(self.rect.w * value), self.rect.centery), 12)


class Settings:
    def __init__(self, app):
        self.app, self.t = app, 0.0
        sv = app.save
        self.sliders = [Slider((80, 160, 420, 24), "music", "Music volume"), Slider((80, 240, 420, 24), "sfx", "Sound effects volume")]
        self.back = Button((80, 640, 140, 46), "< Back", app.goto_menu, 18)
        self.how = Button((80, 520, 300, 46), "How to play", app.goto_howto, 18, color=(40, 90, 170))
        self.fs = Button((80, 330, 300, 46), "", self.toggle_fs, 18, color=(60, 50, 110))
        self.shake = Button((80, 390, 300, 46), "", self.toggle_shake, 18, color=(60, 50, 110))
        self.reset = Button((80, 580, 300, 40), "Reset ALL progress", self.reset_click, 15, color=(110, 40, 50))
        self.confirm = 0.0

    def toggle_fs(self):
        self.app.set_fullscreen(not self.app.save.settings["fullscreen"])

    def toggle_shake(self):
        sv = self.app.save; sv.set_setting("shake", not sv.settings["shake"])

    def reset_click(self):
        if self.confirm > 0:
            self.app.save.reset(); self.confirm = 0; self.reset.label = "Progress erased"
        else:
            self.confirm = 3.0; self.reset.label = "Click again to erase story, cards and coins"

    def handle_event(self, ev):
        sv = self.app.save
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE: self.app.goto_menu()
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            for sl in self.sliders:
                if sl.rect.inflate(20, 30).collidepoint(ev.pos):
                    sl.drag = True; self._set(sl, ev.pos[0])
            for b in (self.back, self.how, self.fs, self.shake, self.reset): b.click(ev.pos)
        elif ev.type == pygame.MOUSEMOTION:
            for sl in self.sliders:
                if sl.drag: self._set(sl, ev.pos[0])
        elif ev.type == pygame.MOUSEBUTTONUP:
            for sl in self.sliders:
                if sl.drag:
                    sl.drag = False; sv.save(); audio.play("click")

    def _set(self, sl, x):
        v = round(sl.value_at(x), 2)
        self.app.save.settings[sl.key] = v
        audio.get().set_volumes(**{sl.key: v})

    def update(self, dt):
        self.t += dt
        if self.confirm > 0:
            self.confirm -= dt
            if self.confirm <= 0: self.reset.label = "Reset ALL progress"

    def draw(self, surf):
        mouse = pygame.mouse.get_pos(); sv = self.app.save
        surf.fill(T.BG)
        for y in range(0, T.H, 4):
            pygame.draw.line(surf, T.lerp((30, 24, 56), (8, 6, 18), y / T.H), (0, y), (T.W, y))
        text(surf, "SETTINGS", (80, 50), 46, (255, 215, 90), True)
        for sl in self.sliders: sl.draw(surf, sv.settings[sl.key])
        self.fs.label = f"Fullscreen: {'ON' if sv.settings['fullscreen'] else 'OFF'}   (F11)"
        self.shake.label = f"Screen shake: {'ON' if sv.settings['shake'] else 'OFF'}"
        for b in (self.fs, self.shake, self.how, self.reset, self.back): b.draw(surf, mouse)
        au = audio.get()
        status = "Audio: ready" if au.enabled and au.music_files else ("Audio: preparing music..." if au.enabled else "Audio: no sound device found")
        text(surf, status, (80, 460), 14, T.MUTED)
        text(surf, f"Naija Animecs v{__version__}", (T.W - 30, T.H - 70), 16, T.MUTED, False, "topright")
        text(surf, f"Save: {sv.path}", (T.W - 30, T.H - 46), 12, T.MUTED, False, "topright")
        text(surf, "M = mute   F11 = fullscreen   Esc = back", (T.W - 30, T.H - 26), 12, T.MUTED, False, "topright")
        # preview card on the right
        from ..roster import CARDS
        card = draw_card(CARDS["queen_amina"])
        surf.blit(pygame.transform.rotozoom(card, 4, 1.5), (760, 120))


PAGES = [
    ("The goal", ["Knock out every enemy fighter - and run them out of cards - to win.",
                  "You have a 12-card deck. Each turn you draw a card and gain +1 max Vibes (energy, up to 10).",
                  "A player is out when they have no fighters on the board, none in hand and none in the deck.",
                  "Last team standing wins. If a match stalls, Hype Fatigue deals growing damage after round 14."]),
    ("Your turn", ["1. Deploy cards from your hand by clicking them (costs Vibes). Your board holds 3 fighters.",
                   "2. Click one of your fighters, pick a move, then click a target if it needs one.",
                   "3. Each fighter acts once per turn. New fighters can act next turn.",
                   "4. Press END TURN (or Space). Right-click / Esc cancels a selection."]),
    ("Moves & status", ["Damage = move power + attacker ATK - target DEF (min 1). Shield absorbs damage first.",
                        "Moves can cost Vibes and have cooldowns. Burn hurts every turn. Stun skips a fighter's next action.",
                        "Taunt forces enemies to target that fighter. Buffs raise ATK for a few turns.",
                        "Epic, Unique and Legendary cards also have passives."]),
    ("Modes", ["Story: 8 chapters with bosses. Win to unlock cards and coins.",
               "1v1 Duel, 2v2 Team Battle (you + an ally vs two rivals), and Free For All (4 players, every one for themselves).",
               "Online: quick match or private rooms. The server checks every move; bots take over if someone leaves."]),
    ("Cards & coins", ["Rarities: Common, Rare, Epic, Unique, Legendary. Decks hold 12 cards, max 2 copies each,",
                       "and limited high rarities (only 1 Legendary).",
                       "Earn coins by winning, buy packs in the Card Shop, then build and choose your Active Deck",
                       "in Collection & Decks. Story and quick battles use the active deck. Extra copies can be sold."]),
]


class HowToPlay:
    def __init__(self, app):
        self.app, self.page, self.t = app, 0, 0.0
        self.prev = Button((80, 640, 140, 46), "< Prev", lambda: self.go(-1), 18)
        self.next = Button((240, 640, 140, 46), "Next >", lambda: self.go(1), 18, color=(0, 110, 60))
        self.back = Button((T.W - 220, 640, 140, 46), "Done", app.goto_settings, 18, color=(70, 50, 60))

    def go(self, d): self.page = max(0, min(len(PAGES) - 1, self.page + d))

    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN:
            if ev.key == pygame.K_ESCAPE: self.app.goto_settings()
            elif ev.key in (pygame.K_RIGHT, pygame.K_SPACE): self.go(1)
            elif ev.key == pygame.K_LEFT: self.go(-1)
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            for b in (self.prev, self.next, self.back): b.click(ev.pos)

    def update(self, dt): self.t += dt

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        surf.fill(T.BG)
        for y in range(0, T.H, 4):
            pygame.draw.line(surf, T.lerp((24, 34, 56), (8, 6, 18), y / T.H), (0, y), (T.W, y))
        title, lines = PAGES[self.page]
        text(surf, "HOW TO PLAY", (80, 44), 22, T.MUTED, True)
        text(surf, title, (80, 76), 52, (255, 215, 90), True)
        y = 170
        for l in lines:
            for sub in wrap(l, T.font(22), 1000):
                text(surf, sub, (80, y), 22, T.TEXT); y += 34
            y += 10
        text(surf, f"{self.page + 1} / {len(PAGES)}", (T.W // 2, 656), 16, T.MUTED, False, "center")
        self.prev.enabled = self.page > 0; self.next.enabled = self.page < len(PAGES) - 1
        for b in (self.prev, self.next, self.back): b.draw(surf, mouse)
