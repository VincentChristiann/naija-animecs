"""Procedural anime-style portraits. Every card id maps to a stable, unique look.
Rendered at 2x and smooth-scaled for clean edges. Real illustrations can later
replace these: drop assets/cards/<card_id>.png and `get_portrait` will use it."""
from __future__ import annotations

import math
import os
import random
import zlib

import pygame

from .theme import ELEMENT, lerp

PW, PH = 220, 170          # portrait size
_cache: dict = {}
ASSET_DIR = os.path.join(os.path.dirname(__file__), "..", "..", "assets", "cards")

SKIN = [(92, 58, 40), (121, 80, 55), (150, 102, 70), (74, 46, 34)]
HAIR = [(20, 16, 24), (35, 25, 20), (70, 30, 120), (230, 60, 110), (40, 120, 230), (240, 200, 60), (230, 230, 240)]
EYES = [(255, 200, 40), (60, 220, 150), (90, 170, 255), (255, 90, 120), (190, 110, 255)]


def _gradient(surf, top, bot):
    h = surf.get_height()
    for y in range(h):
        pygame.draw.line(surf, lerp(top, bot, y / h), (0, y), (surf.get_width(), y))


def _poly(surf, col, pts, outline=(20, 14, 30), w=3):
    pygame.draw.polygon(surf, col, pts)
    pygame.draw.polygon(surf, outline, pts, w)


def _build(card_id: str, element: str, archetype: str, rarity: str) -> pygame.Surface:
    rng = random.Random(zlib.crc32(card_id.encode()))
    S = 2
    w, h = PW * S, PH * S
    s = pygame.Surface((w, h))
    top, bot, outfit, accent = ELEMENT[element]
    _gradient(s, top, bot)
    # speed lines / aura rays
    cx, cy = w // 2, int(h * 0.55)
    for i in range(18):
        a = rng.random() * math.tau
        l1, l2 = 90 * S, 260 * S
        pygame.draw.line(s, lerp(top, accent, .55),
                         (cx + math.cos(a) * l1, cy + math.sin(a) * l1),
                         (cx + math.cos(a) * l2, cy + math.sin(a) * l2), rng.choice((2, 3, 5)) * S // 2)
    for _ in range(14):   # sparkles
        x, y, r = rng.randrange(w), rng.randrange(h), rng.choice((2, 3, 5)) * S
        pygame.draw.circle(s, accent, (x, y), r // 2)

    skin, hair, eye = rng.choice(SKIN), rng.choice(HAIR), rng.choice(EYES)
    ol = (20, 14, 30)
    # body / outfit
    body = [(cx - 78 * S, h), (cx - 56 * S, cy + 36 * S), (cx + 56 * S, cy + 36 * S), (cx + 78 * S, h)]
    _poly(s, outfit, body, ol, 4 * S // 2)
    pygame.draw.polygon(s, lerp(outfit, accent, .5), [(cx - 18 * S, cy + 36 * S), (cx, cy + 62 * S), (cx + 18 * S, cy + 36 * S)])
    # neck
    pygame.draw.rect(s, lerp(skin, (0, 0, 0), .2), (cx - 12 * S, cy + 18 * S, 24 * S, 24 * S))
    # back hair
    style = rng.choice(("spiky", "long", "afro", "braids", "puffs"))
    if style == "afro":
        pygame.draw.circle(s, hair, (cx, cy - 14 * S), 66 * S); pygame.draw.circle(s, ol, (cx, cy - 14 * S), 66 * S, 3 * S)
    elif style == "long":
        _poly(s, hair, [(cx - 58 * S, cy - 30 * S), (cx - 66 * S, cy + 70 * S), (cx + 66 * S, cy + 70 * S), (cx + 58 * S, cy - 30 * S)], ol, 3 * S)
    elif style == "puffs":
        for sx in (-1, 1):
            pygame.draw.circle(s, hair, (cx + sx * 52 * S, cy - 48 * S), 24 * S)
            pygame.draw.circle(s, ol, (cx + sx * 52 * S, cy - 48 * S), 24 * S, 3 * S)
    elif style == "braids":
        for k in range(-4, 5):
            x = cx + k * 12 * S
            pygame.draw.line(s, ol, (x, cy - 30 * S), (x + k * 3 * S, cy + 60 * S), 9 * S)
            pygame.draw.line(s, hair, (x, cy - 30 * S), (x + k * 3 * S, cy + 60 * S), 6 * S)
    # face
    face = pygame.Rect(0, 0, 100 * S, 108 * S); face.center = (cx, cy)
    pygame.draw.ellipse(s, skin, face); pygame.draw.ellipse(s, ol, face, 3 * S)
    # fringe
    if style == "spiky":
        pts = [(cx - 54 * S, cy - 6 * S)]
        for i in range(7):
            x = cx - 54 * S + i * 18 * S
            pts += [(x + 6 * S, cy - 74 * S - rng.randrange(18) * S), (x + 14 * S, cy - 26 * S)]
        pts += [(cx + 54 * S, cy - 6 * S), (cx + 40 * S, cy - 50 * S), (cx - 40 * S, cy - 50 * S)]
        _poly(s, hair, pts, ol, 3 * S)
    else:
        pts = [(cx - 52 * S, cy - 4 * S), (cx - 46 * S, cy - 52 * S), (cx, cy - 62 * S), (cx + 46 * S, cy - 52 * S), (cx + 52 * S, cy - 4 * S),
               (cx + 30 * S, cy - 32 * S), (cx + 8 * S, cy - 16 * S), (cx - 8 * S, cy - 34 * S), (cx - 30 * S, cy - 14 * S)]
        _poly(s, hair, pts, ol, 3 * S)
    # eyes: big anime eyes with highlights
    for sx in (-1, 1):
        ex, ey = cx + sx * 24 * S, cy + 8 * S
        er = pygame.Rect(0, 0, 26 * S, 34 * S); er.center = (ex, ey)
        pygame.draw.ellipse(s, (255, 255, 255), er)
        ir = pygame.Rect(0, 0, 20 * S, 28 * S); ir.center = (ex, ey + S)
        pygame.draw.ellipse(s, eye, ir)
        pygame.draw.ellipse(s, lerp(eye, (0, 0, 0), .55), ir.inflate(-8 * S, -6 * S).move(0, 3 * S))
        pygame.draw.ellipse(s, ol, er, 3 * S)
        pygame.draw.circle(s, (255, 255, 255), (ex - 4 * S, ey - 6 * S), 4 * S)
        pygame.draw.circle(s, (255, 255, 255), (ex + 4 * S, ey + 6 * S), 2 * S)
        pygame.draw.line(s, ol, (ex - 16 * S, ey - 20 * S), (ex + 14 * S, ey - 22 * S - sx * 4 * S), 4 * S)  # brow
        pygame.draw.circle(s, lerp(skin, (255, 90, 90), .35), (ex + sx * 6 * S, ey + 26 * S), 7 * S)        # blush
    # mouth: varies with rarity/personality
    mood = rng.choice(("smile", "grin", "smirk"))
    my = cy + 40 * S
    if mood == "grin":
        pygame.draw.ellipse(s, (90, 20, 30), pygame.Rect(cx - 13 * S, my - 6 * S, 26 * S, 16 * S))
        pygame.draw.ellipse(s, ol, pygame.Rect(cx - 13 * S, my - 6 * S, 26 * S, 16 * S), 3 * S)
    elif mood == "smirk":
        pygame.draw.arc(s, ol, pygame.Rect(cx - 8 * S, my - 10 * S, 28 * S, 20 * S), math.pi * 1.05, math.pi * 1.9, 3 * S)
    else:
        pygame.draw.arc(s, ol, pygame.Rect(cx - 12 * S, my - 12 * S, 24 * S, 20 * S), math.pi * 1.1, math.pi * 1.9, 3 * S)
    # archetype accessories
    a = archetype.lower()
    if any(k in a for k in ("star", "legend", "dj", "rapper", "superstar")):   # headphones
        pygame.draw.arc(s, ol, pygame.Rect(cx - 62 * S, cy - 78 * S, 124 * S, 110 * S), 0.1, math.pi - 0.1, 9 * S)
        pygame.draw.arc(s, accent, pygame.Rect(cx - 62 * S, cy - 78 * S, 124 * S, 110 * S), 0.1, math.pi - 0.1, 5 * S)
        for sx in (-1, 1):
            pygame.draw.ellipse(s, accent, (cx + sx * 56 * S - 10 * S, cy - 12 * S, 20 * S, 34 * S))
            pygame.draw.ellipse(s, ol, (cx + sx * 56 * S - 10 * S, cy - 12 * S, 20 * S, 34 * S), 3 * S)
    if any(k in a for k in ("dancer", "actress", "mother")):                # gele headwrap
        _poly(s, accent, [(cx - 50 * S, cy - 52 * S), (cx - 20 * S, cy - 92 * S), (cx + 24 * S, cy - 88 * S), (cx + 56 * S, cy - 50 * S), (cx, cy - 66 * S)], ol, 3 * S)
    if any(k in a for k in ("politician", "founder", "enforcer")):          # shades
        pygame.draw.rect(s, ol, (cx - 46 * S, cy - 2 * S, 92 * S, 24 * S), border_radius=8 * S)
        pygame.draw.line(s, accent, (cx - 38 * S, cy + 2 * S), (cx - 20 * S, cy + 2 * S), 3 * S)
    if "footballer" in a or "racer" in a or "wrestler" in a:               # headband
        pygame.draw.rect(s, (0, 150, 70) if "foot" in a else accent, (cx - 52 * S, cy - 40 * S, 104 * S, 12 * S))
    if "healer" in a or "elder" in a:                                      # beads
        for k in range(7):
            pygame.draw.circle(s, accent, (cx - 30 * S + k * 10 * S, cy + 46 * S + int(8 * S * math.sin(k / 6 * math.pi))), 4 * S)
    # rarity flourishes
    if rarity in ("Epic", "Unique", "Legendary"):
        for _ in range(26):
            x, y = rng.randrange(w), rng.randrange(h)
            r = rng.choice((3, 4, 6)) * S
            pygame.draw.polygon(s, (255, 255, 255), [(x, y - r), (x + r // 3, y - r // 3), (x + r, y), (x + r // 3, y + r // 3), (x, y + r), (x - r // 3, y + r // 3), (x - r, y), (x - r // 3, y - r // 3)])
    if rarity == "Legendary":
        pygame.draw.circle(s, (255, 235, 150), (cx, cy - 92 * S), 28 * S, 3 * S)  # halo
    return pygame.transform.smoothscale(s, (PW, PH))


def get_portrait(card) -> pygame.Surface:
    if card.id in _cache:
        return _cache[card.id]
    path = os.path.join(ASSET_DIR, f"{card.id}.png")
    if os.path.exists(path):
        surf = pygame.transform.smoothscale(pygame.image.load(path).convert(), (PW, PH))
    else:
        surf = _build(card.id, card.element, card.archetype, card.rarity.value)
    _cache[card.id] = surf
    return surf
