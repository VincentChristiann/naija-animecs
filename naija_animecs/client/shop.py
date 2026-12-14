"""Card shop and pack-opening scenes."""
from __future__ import annotations

import math
import random

import pygame

from .. import economy
from ..cards import Rarity
from ..roster import CARDS
from . import audio
from . import theme as T
from .deck_builder import coin_text
from .render import Button, draw_card, rounded, text

PACK_W, PACK_H = 200, 280
FLIP_TIME = 0.4


def draw_pack(surf, pack, center, t=0.0, scale=1.0, shake=0.0):
    """Procedural foil pack: gradient body, green-white-green band, crest."""
    key = pack.key
    top, bot = ((0, 150, 70), (0, 60, 40)) if key == "street" else ((255, 205, 70), (150, 70, 10))
    w, h = int(PACK_W * scale), int(PACK_H * scale)
    s = pygame.Surface((w, h), pygame.SRCALPHA)
    for y in range(h):
        pygame.draw.line(s, T.lerp(top, bot, y / h), (0, y), (w, y))
    band = int(h * .14)
    for i, c in enumerate(((0, 150, 70), (255, 255, 255), (0, 150, 70))):
        pygame.draw.rect(s, c, (0, int(h * .62) + i * band // 2, w, band // 2 + 1))
    for k in range(0, w + h, 26):   # foil shimmer
        a = (math.sin(t * 2 + k * .05) + 1) * 20
        pygame.draw.line(s, (255, 255, 255, int(30 + a)), (k, 0), (k - h // 2, h), 8)
    pygame.draw.circle(s, (20, 14, 30), (w // 2, int(h * .32)), int(46 * scale))
    pygame.draw.circle(s, (255, 215, 90), (w // 2, int(h * .32)), int(40 * scale), 4)
    text(s, "N", (w // 2, int(h * .32)), int(48 * scale), (255, 215, 90), True, "center", False)
    text(s, pack.name.upper(), (w // 2, int(h * .12)), int(20 * scale), (255, 255, 255), True, "center")
    text(s, f"{pack.size} CARDS", (w // 2, int(h * .9)), int(16 * scale), (255, 255, 255), True, "center")
    mask = pygame.Surface((w, h), pygame.SRCALPHA)
    pygame.draw.rect(mask, (255, 255, 255, 255), (0, 0, w, h), border_radius=14)
    s.blit(mask, (0, 0), special_flags=pygame.BLEND_RGBA_MULT)
    pygame.draw.rect(s, (255, 255, 255), (0, 0, w, h), 3, border_radius=14)
    r = s.get_rect(center=(center[0] + math.sin(t * 60) * shake, center[1]))
    surf.blit(s, r)
    return r


class Shop:
    @property
    def save(self):                 # the active profile: server copy when logged in, else the local save
        return self.app.profile

    def __init__(self, app):
        self.app, self.t = app, 0.0
        self.toast = ("", 0.0)
        self.back_btn = Button((20, 16, 120, 40), "< Menu", app.goto_menu, 16)
        self.sell_btn = Button((T.W // 2 - 190, 660, 380, 50), "", self.sell, 17, color=(120, 80, 20))
        self.pack_rects: dict[str, pygame.Rect] = {}

    def sell(self):
        try:
            gain = self.save.sell_extras()
        except ValueError as e:                     # server refused / unreachable
            self.toast = (str(e), 3.0); audio.play("error"); return
        self.toast = (f"Sold duplicates for {economy.COIN} {gain}" if gain else "No duplicates to sell", 2.5)
        if gain: audio.play("coin")

    def buy(self, key):
        pack = economy.PACKS[key]
        if self.save.coins < pack.price:
            self.toast = (f"Not enough coins - win battles to earn more! (need {economy.COIN} {pack.price})", 3.0)
            audio.play("error"); return
        before = dict(self.save.collection)
        try:
            cards = self.save.buy_pack(key)
        except ValueError as e:
            self.toast = (str(e), 3.0); audio.play("error"); return
        self.app.scene = PackOpening(self.app, pack, cards, before)

    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE: self.app.goto_menu()
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            if self.back_btn.click(ev.pos) or self.sell_btn.click(ev.pos): return
            for k, r in self.pack_rects.items():
                if r.collidepoint(ev.pos): self.buy(k); return

    def update(self, dt):
        self.t += dt
        if self.toast[1] > 0: self.toast = (self.toast[0], self.toast[1] - dt)

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        surf.fill(T.BG)
        for y in range(0, T.H, 4):
            pygame.draw.line(surf, T.lerp((40, 24, 56), (8, 6, 18), y / T.H), (0, y), (T.W, y))
        text(surf, "CARD SHOP", (T.W // 2, 22), 44, (255, 215, 90), True, "midtop")
        coin_text(surf, self.save.coins, (T.W - 24, 22), size=26)
        self.back_btn.draw(surf, mouse)
        self.pack_rects = {}
        for i, (key, pack) in enumerate(economy.PACKS.items()):
            cx = T.W // 2 + (i - .5) * 460
            hot = False
            r0 = pygame.Rect(0, 0, PACK_W, PACK_H); r0.center = (cx, 290)
            hot = r0.collidepoint(mouse)
            r = draw_pack(surf, pack, (cx, 290 - (10 if hot else 0) + math.sin(self.t * 2 + i) * 4), self.t, 1.05 if hot else 1.0)
            self.pack_rects[key] = r0
            text(surf, pack.name, (cx, 450), 26, T.TEXT, True, "midtop")
            text(surf, pack.blurb, (cx, 484), 14, T.MUTED, False, "midtop")
            odds = "  ".join(f"{k.value[:3]} {int(v)}%" for k, v in
                             ((k, 100 * w / sum(pack.weights.values())) for k, w in pack.weights.items()) if v >= 1)
            text(surf, odds, (cx, 506), 12, T.MUTED, False, "midtop")
            can = self.save.coins >= pack.price
            b = pygame.Rect(0, 0, 200, 44); b.center = (cx, 560)
            rounded(surf, (0, 120, 70) if can else (60, 54, 76), b, 12)
            rounded(surf, (255, 255, 255) if hot else (20, 14, 30), b, 12, 2)
            text(surf, f"Buy  {economy.COIN} {pack.price}", b.center, 20, T.TEXT if can else T.MUTED, True, "center")
            self.pack_rects[key] = r0.union(b)
        left = economy.PITY_EVERY - self.save.pity
        text(surf, f"Street Pack luck: an Epic or better is guaranteed within {max(1, left)} pack{'s' if left != 1 else ''}",
             (T.W // 2, 612), 14, (255, 215, 90), False, "midtop")
        ex = economy.extras(self.save.collection)
        val = economy.sell_value(ex)
        self.sell_btn.label = (f"Sell {sum(ex.values())} duplicate cards  (+{economy.COIN} {val})" if ex else "No duplicates to sell")
        self.sell_btn.enabled = bool(ex)
        self.sell_btn.draw(surf, mouse)
        text(surf, "Duplicates = copies beyond 2 of a card (decks can't use them).", (T.W // 2, 718), 12, T.MUTED, False, "midtop")
        if self.toast[1] > 0:
            text(surf, self.toast[0], (T.W // 2, 100), 20, (255, 210, 120), True, "midtop")


class PackOpening:
    def __init__(self, app, pack, cards, collection_before):
        self.app, self.pack, self.ids = app, pack, cards
        self.cards = [CARDS[c] for c in cards]
        seen = dict(collection_before)
        self.is_new = []
        for c in cards:        # first copy of a card you didn't own is NEW
            self.is_new.append(seen.get(c, 0) == 0)
            seen[c] = seen.get(c, 0) + 1
        self.t = 0.0
        self._shake_next = 0.0
        self.stage = "pack"       # pack -> burst -> reveal
        self.stage_t = 0.0
        self.flip: list[float | None] = [None] * len(cards)    # flip start time
        self.particles: list[list] = []
        self.rng = random.Random()
        self.btn_all = Button((T.W // 2 - 270, 660, 200, 50), "Reveal all", self.reveal_all, 18)
        self.btn_again = Button((T.W // 2 - 20, 660, 250, 50), "", self.again, 18, color=(0, 110, 60))
        self.btn_done = Button((T.W // 2 + 250, 660, 130, 50), "Done", app.goto_shop, 18)

    def again(self):
        if self.app.profile.coins >= self.pack.price:
            before = dict(self.app.profile.collection)
            try:
                cards = self.app.profile.buy_pack(self.pack.key)
            except ValueError as e:
                self.app.goto_shop(); self.app.scene.toast = (str(e), 3.0); audio.play("error"); return
            self.app.scene = PackOpening(self.app, self.pack, cards, before)

    def reveal_all(self):
        for i in range(len(self.flip)):
            if self.flip[i] is None: self._flip(i)

    def _flip(self, i):
        if self.flip[i] is None:
            self.flip[i] = self.t
            r = self.cards[i].rarity
            audio.play({Rarity.COMMON: "flip", Rarity.RARE: "flip_rare", Rarity.EPIC: "flip_epic"}.get(r, "flip_legend"))

    def all_flipped(self):
        return all(f is not None and self.t - f >= FLIP_TIME for f in self.flip)

    def card_rect(self, i):
        n = len(self.cards)
        w, h = 176, 255
        return pygame.Rect(T.W // 2 + (i - (n - 1) / 2) * (w + 14) - w // 2, 250, w, h)

    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE and self.stage == "reveal": self.app.goto_shop(); return
        if ev.type != pygame.MOUSEBUTTONDOWN or ev.button != 1: return
        if self.stage == "pack":
            self.stage, self.stage_t = "burst", 0.0; audio.play("pack_burst"); return
        if self.stage != "reveal": return
        if self.btn_all.click(ev.pos): return
        if self.all_flipped():
            if self.btn_again.click(ev.pos) or self.btn_done.click(ev.pos): return
        for i in range(len(self.cards)):
            if self.card_rect(i).collidepoint(ev.pos): self._flip(i); return

    def _burst(self, pos, rarity: Rarity):
        n = {Rarity.COMMON: 0, Rarity.RARE: 14, Rarity.EPIC: 40, Rarity.UNIQUE: 70, Rarity.LEGENDARY: 140}[rarity]
        col = T.RARITY[rarity.value][0]
        for _ in range(n):
            a = self.rng.random() * math.tau; sp = self.rng.uniform(80, 420 if rarity is Rarity.LEGENDARY else 300)
            self.particles.append([pos[0], pos[1], math.cos(a) * sp, math.sin(a) * sp - 60, self.rng.uniform(.6, 1.4), col, self.rng.randint(2, 5)])

    def update(self, dt):
        self.t += dt; self.stage_t += dt
        if self.stage == "pack":
            if self.stage_t >= self._shake_next:
                audio.play("pack_shake"); self._shake_next += 0.7
            if self.stage_t > 2.2:
                self.stage, self.stage_t = "burst", 0.0; audio.play("pack_burst")
        if self.stage == "burst" and self.stage_t > 0.7:
            self.stage, self.stage_t = "reveal", 0.0
        for i, f in enumerate(self.flip):    # fire the burst at the flip midpoint, once
            if f is not None and self.t - f >= FLIP_TIME / 2 and f >= 0:
                self.flip[i] = f if f < 1e8 else f
                if not hasattr(self, "_fired"): self._fired = set()
                if i not in self._fired:
                    self._fired.add(i)
                    self._burst(self.card_rect(i).center, self.cards[i].rarity)
        for p in self.particles:
            p[0] += p[2] * dt; p[1] += p[3] * dt; p[3] += 300 * dt; p[4] -= dt
        self.particles = [p for p in self.particles if p[4] > 0]

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        surf.fill(T.BG)
        for y in range(0, T.H, 4):
            pygame.draw.line(surf, T.lerp((50, 30, 70), (8, 6, 18), y / T.H), (0, y), (T.W, y))
        if self.stage == "pack":
            k = self.stage_t / 2.2
            draw_pack(surf, self.pack, (T.W // 2, 380), self.t, 1.4 + k * .1, shake=2 + k * 14)
            text(surf, "Opening...  (click to skip)", (T.W // 2, 640), 18, T.MUTED, False, "center")
        elif self.stage == "burst":
            k = self.stage_t / 0.7
            glow = pygame.Surface((T.W, T.H), pygame.SRCALPHA)
            pygame.draw.circle(glow, (255, 255, 255, int(255 * (1 - k))), (T.W // 2, 380), int(80 + k * 900))
            surf.blit(glow, (0, 0))
        else:
            text(surf, self.pack.name, (T.W // 2, 24), 34, (255, 215, 90), True, "midtop")
            n_unflipped = sum(1 for f in self.flip if f is None)
            text(surf, "Click a card to reveal it" if n_unflipped else "Pack opened!", (T.W // 2, 70), 18, T.MUTED, False, "midtop")
            for i, c in enumerate(self.cards):
                self._draw_card_slot(surf, i, c, mouse)
            for p in self.particles:
                pygame.draw.circle(surf, p[5], (int(p[0]), int(p[1])), p[6])
            self.btn_all.enabled = any(f is None for f in self.flip)
            self.btn_all.draw(surf, mouse)
            if self.all_flipped():
                can = self.app.profile.coins >= self.pack.price
                self.btn_again.label = f"Open another  ({economy.COIN} {self.pack.price})"
                self.btn_again.enabled = can
                self.btn_again.draw(surf, mouse); self.btn_done.draw(surf, mouse)
                coin_text(surf, self.app.profile.coins, (T.W - 24, 22))

    def _draw_card_slot(self, surf, i, c, mouse):
        r = self.card_rect(i)
        f = self.flip[i]
        k = 0.0 if f is None else min(1.0, (self.t - f) / FLIP_TIME)
        rar = c.rarity
        frame = T.RARITY[rar.value][0]
        if k == 0 or k < .5:
            # face-down: back with a faint rarity-coloured edge for Rare+ (teaser)
            w = r.w if k == 0 else max(2, int(r.w * (1 - k * 2)))
            back = pygame.Surface((r.w, r.h), pygame.SRCALPHA)
            rounded(back, (30, 24, 60), back.get_rect(), 14)
            tint = frame if rar.order >= 2 else (90, 80, 140)
            rounded(back, tint, back.get_rect(), 14, 4)
            for j in range(3):
                pygame.draw.polygon(back, (0, 150, 70) if j != 1 else (255, 255, 255),
                                    [(r.w // 2, 40 + j * 12), (r.w - 30 - j * 6, r.h // 2), (r.w // 2, r.h - 40 - j * 12), (30 + j * 6, r.h // 2)], 3)
            text(back, "?", (r.w // 2, r.h // 2), 56, (255, 215, 90), True, "center", False)
            if rar.order >= 3 and f is None:     # shimmering hint for Unique+
                glow = pygame.Surface((r.w + 40, r.h + 40), pygame.SRCALPHA)
                pygame.draw.rect(glow, (*frame, 60 + int(40 * math.sin(self.t * 5))), glow.get_rect(), border_radius=24)
                surf.blit(glow, (r.x - 20, r.y - 20))
            img = pygame.transform.smoothscale(back, (w, r.h))
            surf.blit(img, img.get_rect(center=r.center).move(0, -8 if r.collidepoint(mouse) and f is None else 0))
        else:
            w = max(2, int(r.w * (k - .5) * 2))
            glow = pygame.Surface((r.w + 50, r.h + 50), pygame.SRCALPHA)
            a = {Rarity.COMMON: 0, Rarity.RARE: 40, Rarity.EPIC: 70, Rarity.UNIQUE: 90, Rarity.LEGENDARY: 120}[rar]
            if a: pygame.draw.rect(glow, (*frame, a + int(20 * math.sin(self.t * 4))), glow.get_rect(), border_radius=26)
            surf.blit(glow, (r.x - 25, r.y - 25))
            face = pygame.transform.smoothscale(draw_card(c), (w, r.h))
            surf.blit(face, face.get_rect(center=r.center))
            if k >= 1:
                if self.is_new[i]:
                    tag = pygame.Rect(0, 0, 70, 24); tag.midtop = (r.centerx, r.bottom + 8)
                    rounded(surf, (230, 60, 90), tag, 8); text(surf, "NEW!", tag.center, 16, T.TEXT, True, "center", False)
                else:
                    text(surf, "duplicate", (r.centerx, r.bottom + 10), 13, T.MUTED, False, "midtop")
