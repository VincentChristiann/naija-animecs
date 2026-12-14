"""Drawing helpers: cards, fighters, bars, buttons, floating text."""
from __future__ import annotations

import math

import pygame

from . import theme as T
from .art import get_portrait

CARD_W, CARD_H = 200, 290


def wrap(text: str, fnt, width: int) -> list[str]:
    lines, cur = [], ""
    for word in text.split():
        t = f"{cur} {word}".strip()
        if fnt.size(t)[0] <= width:
            cur = t
        else:
            lines.append(cur); cur = word
    if cur:
        lines.append(cur)
    return lines


def text(surf, s, pos, size=14, color=T.TEXT, bold=False, anchor="topleft", shadow=True):
    f = T.font(size, bold)
    if shadow:
        sh = f.render(s, True, (0, 0, 0)); r = sh.get_rect(**{anchor: (pos[0] + 1, pos[1] + 1)}); surf.blit(sh, r)
    img = f.render(s, True, color)
    r = img.get_rect(**{anchor: pos}); surf.blit(img, r)
    return r


def rounded(surf, color, rect, radius=10, width=0):
    pygame.draw.rect(surf, color, rect, width, border_radius=radius)


def bar(surf, rect, frac, color, back=(40, 30, 50)):
    rounded(surf, back, rect, 4)
    if frac > 0:
        r = pygame.Rect(rect.x, rect.y, max(4, int(rect.w * min(1, frac))), rect.h)
        rounded(surf, color, r, 4)
    rounded(surf, (0, 0, 0), rect, 4, 1)


def draw_card(card, scale_rect: pygame.Rect | None = None, affordable=True) -> pygame.Surface:
    """Full card face at native 200x290."""
    s = pygame.Surface((CARD_W, CARD_H), pygame.SRCALPHA)
    frame, glow = T.RARITY[card.rarity.value]
    rounded(s, glow, s.get_rect(), 14)
    rounded(s, frame, s.get_rect().inflate(-4, -4), 12)
    inner = s.get_rect().inflate(-12, -12)
    rounded(s, (22, 18, 38), inner, 9)
    # portrait
    por = pygame.transform.smoothscale(get_portrait(card), (182, 140))
    s.blit(por, (9, 30))
    pygame.draw.rect(s, (0, 0, 0), (9, 30, 182, 140), 2)
    # header
    text(s, card.name, (100, 15), 15, T.TEXT, True, "center", False)
    # cost gem
    pygame.draw.circle(s, (0, 0, 0), (22, 22), 16)
    pygame.draw.circle(s, T.VIBE if affordable else (110, 110, 130), (22, 22), 14)
    text(s, str(card.cost), (22, 22), 18, (10, 20, 50), True, "center", False)
    # rarity ribbon
    rib = pygame.Rect(9, 156, 182, 18)
    pygame.draw.rect(s, (*glow, 235), rib)
    text(s, f"{card.rarity.value.upper()}  -  {card.archetype}", rib.center, 11, (255, 255, 255), True, "center", False)
    # stats
    y = 178
    for i, (lab, val, col) in enumerate((("HP", card.hp, T.GOOD), ("ATK", card.atk, (255, 170, 80)), ("DEF", card.defense, (140, 190, 255)))):
        x = 14 + i * 60
        text(s, lab, (x, y), 10, T.MUTED, True, "topleft", False)
        text(s, str(val), (x + 26, y - 3), 15, col, True, "topleft", False)
    # moves
    y = 200
    f11 = T.font(11)
    for m in card.moves:
        meta = (f"{m.cost}v" if m.cost else "free") + (f" cd{m.cooldown}" if m.cooldown else "")
        text(s, f"{m.name}", (14, y), 12, T.TEXT, True, "topleft", False)
        text(s, meta, (186, y + 1), 10, T.VIBE, False, "topright", False)
        y += 14
        for line in wrap(m.description, f11, 176)[:2]:
            text(s, line, (14, y), 11, T.MUTED, False, "topleft", False); y += 12
        y += 2
    if card.passive_name:
        y = max(y, 252)
        text(s, "*" + card.passive_name, (14, 262), 11, frame, True, "topleft", False)
    return s


def status_tags(f) -> list[tuple[str, tuple]]:
    t = []
    if f.shield: t.append((f"SH{f.shield}", (140, 200, 255)))
    if f.stun: t.append(("STUN", (255, 230, 90)))
    if f.burn_turns: t.append((f"BRN{f.burn_dmg}", (255, 130, 60)))
    if f.taunt: t.append(("TAUNT", (255, 120, 120)))
    if any(a > 0 for a, _ in f.buffs): t.append((f"+{sum(a for a, _ in f.buffs)}ATK", (150, 255, 150)))
    return t


def draw_fighter(surf, f, rect: pygame.Rect, *, selected=False, targetable=False, ready=False, t=0.0, dim=False):
    frame, glow = T.RARITY[f.card.rarity.value]
    rounded(surf, glow, rect, 10)
    rounded(surf, frame, rect.inflate(-3, -3), 9)
    inner = rect.inflate(-8, -8)
    rounded(surf, (22, 18, 38), inner, 7)
    ph = int(inner.w * 0.78)
    por = pygame.transform.smoothscale(get_portrait(f.card), (inner.w, ph))
    if dim:
        por.fill((120, 120, 120), special_flags=pygame.BLEND_MULT)
    surf.blit(por, inner.topleft)
    ny = inner.y + ph + 2
    nsize = 13 if rect.w >= 120 else 11
    text(surf, f.name, (inner.centerx, ny), nsize, T.TEXT, True, "midtop")
    bar(surf, pygame.Rect(inner.x + 2, ny + nsize + 5, inner.w - 4, 9), f.hp / f.max_hp, T.GOOD if f.hp > f.max_hp * .35 else T.BAD)
    text(surf, f"{f.hp}/{f.max_hp}", (inner.centerx, ny + nsize + 5), 9, (255, 255, 255), True, "midtop")
    text(surf, f"ATK {f.atk}  DEF {f.defense}", (inner.centerx, ny + nsize + 17), 10, T.MUTED, False, "midtop")
    # status tags on the portrait
    x = inner.x + 3
    for lab, col in status_tags(f)[:4]:
        r = text(surf, lab, (x, inner.y + 3), 10, (10, 10, 20), True)
        pygame.draw.rect(surf, col, r.inflate(4, 1), border_radius=3)
        text(surf, lab, (x, inner.y + 3), 10, (10, 10, 20), True, shadow=False)
        x = r.right + 6
    if ready:
        pygame.draw.circle(surf, T.GOOD, (rect.right - 10, rect.y + 10), 5)
    if selected:
        pygame.draw.rect(surf, (255, 255, 255), rect.inflate(6, 6), 3, border_radius=12)
    if targetable:
        pulse = 3 + int(2 * math.sin(t * 8))
        pygame.draw.rect(surf, (255, 80, 90), rect.inflate(pulse * 2, pulse * 2), 3, border_radius=12)


class Button:
    def __init__(self, rect, label, cb, size=20, enabled=True, color=(60, 40, 120)):
        self.rect = pygame.Rect(rect); self.label = label; self.cb = cb
        self.size = size; self.enabled = enabled; self.color = color

    def draw(self, surf, mouse):
        hot = self.enabled and self.rect.collidepoint(mouse)
        col = T.lerp(self.color, (255, 255, 255), .18 if hot else 0) if self.enabled else (50, 46, 64)
        rounded(surf, col, self.rect, 12)
        rounded(surf, (255, 255, 255) if hot else (20, 14, 30), self.rect, 12, 2)
        text(surf, self.label, self.rect.center, self.size, T.TEXT if self.enabled else T.MUTED, True, "center")

    def click(self, pos) -> bool:
        if self.enabled and self.rect.collidepoint(pos):
            self.cb(); return True
        return False


class Floater:
    """Floating combat text."""
    def __init__(self, s, pos, color, life=1.1, size=26):
        self.s, self.x, self.y, self.color, self.life, self.max, self.size = s, pos[0], pos[1], color, life, life, size

    def update(self, dt):
        self.life -= dt; self.y -= 38 * dt
        return self.life > 0

    def draw(self, surf):
        a = max(0, min(1, self.life / self.max * 1.6))
        f = T.font(self.size, True)
        img = f.render(self.s, True, self.color); sh = f.render(self.s, True, (0, 0, 0))
        img.set_alpha(int(255 * a)); sh.set_alpha(int(255 * a))
        r = img.get_rect(center=(self.x, self.y)); surf.blit(sh, r.move(2, 2)); surf.blit(img, r)


class Beam:
    """Quick energy streak from attacker to victim."""
    def __init__(self, a, b, color, life=0.35):
        self.a, self.b, self.color, self.life, self.max = a, b, color, life, life

    def update(self, dt):
        self.life -= dt; return self.life > 0

    def draw(self, surf):
        k = 1 - self.life / self.max
        head = (self.a[0] + (self.b[0] - self.a[0]) * min(1, k * 1.6), self.a[1] + (self.b[1] - self.a[1]) * min(1, k * 1.6))
        tail = (self.a[0] + (self.b[0] - self.a[0]) * max(0, k * 1.6 - .5), self.a[1] + (self.b[1] - self.a[1]) * max(0, k * 1.6 - .5))
        pygame.draw.line(surf, self.color, tail, head, 8)
        pygame.draw.line(surf, (255, 255, 255), tail, head, 3)
        pygame.draw.circle(surf, (255, 255, 255), head, 9)
