"""Collection browser + deck builder."""
from __future__ import annotations

from collections import Counter

import pygame

from .. import economy
from ..cards import Rarity
from ..engine import DECK_SIZE
from ..roster import CARDS
from ..save import MAX_DECKS
from . import audio
from . import theme as T
from .art import get_portrait
from .render import Button, draw_card, rounded, text

TILE_W, TILE_H, GAP = 118, 150, 8
GRID = pygame.Rect(20, 118, 780, 590)
PANEL = pygame.Rect(820, 70, 440, 670)


def coin_text(surf, amount, pos, anchor="topright", size=20):
    text(surf, f"{economy.COIN} {amount}", pos, size, (255, 215, 90), True, anchor)


class DeckBuilder:
    @property
    def save(self):                 # the active profile: server copy when logged in, else the local save
        return self.app.profile

    def __init__(self, app, back):
        self.app, self.back = app, back
        self.filter: Rarity | None = None
        self.scroll = 0
        self.toast = ("", 0.0)
        self.t = 0.0
        self.tile_rects: list[tuple[pygame.Rect, object]] = []
        self.row_rects: list[tuple[pygame.Rect, str]] = []
        self.tab_rects: list[tuple[pygame.Rect, int]] = []
        self.back_btn = Button((20, 16, 120, 40), "< Back", self.back, 16)
        self.btns = {
            "active": Button((PANEL.x + 12, PANEL.bottom - 108, 200, 40), "Set as Active", self.set_active, 16, color=(0, 110, 60)),
            "auto": Button((PANEL.x + 224, PANEL.bottom - 108, 204, 40), "Auto-fill best", self.auto, 16, color=(40, 90, 170)),
            "clear": Button((PANEL.x + 12, PANEL.bottom - 58, 200, 40), "Clear deck", self.clear, 16, color=(90, 60, 60)),
            "del": Button((PANEL.x + 224, PANEL.bottom - 58, 204, 40), "Delete deck", self.delete, 16, color=(90, 40, 50)),
        }
        self.viewing = self.save.active

    # ---- deck ops
    @property
    def cards(self) -> list[str]:
        return self.save.decks[self.viewing]["cards"]

    def say(self, msg): self.toast = (msg, 2.2); audio.play("error")

    def add(self, card):
        cards = list(self.cards)
        own = self.save.collection.get(card.id, 0)
        n = cards.count(card.id)
        if own == 0: return self.say("You don't own this card yet - open packs!")
        if len(cards) >= DECK_SIZE: return self.say("Deck is full (12). Right-click a card to remove one.")
        if n >= min(economy.MAX_COPIES, own): return self.say(f"Max {min(economy.MAX_COPIES, own)} copies (you own {own})")
        rar = sum(1 for c in cards if CARDS[c].rarity is card.rarity)
        if rar >= card.rarity.deck_limit: return self.say(f"Deck limit: {card.rarity.deck_limit} {card.rarity.value}")
        if self._try(self.save.set_deck, self.viewing, cards + [card.id]): audio.play("click")

    def remove(self, cid):
        cards = list(self.cards)
        if cid in cards:
            cards.remove(cid); self._try(self.save.set_deck, self.viewing, cards)

    def set_active(self):
        errs = self.save.deck_errors(self.viewing)
        if errs: return self.say("Fix the deck first: " + errs[0])
        if self._try(self.save.set_active, self.viewing): self.say("Active deck set! Story and quick battles use it.")

    def auto(self):
        if self._try(self.save.auto_fill, self.viewing): self.say("Filled with your strongest cards.")

    def clear(self): self._try(self.save.set_deck, self.viewing, [])

    def _try(self, fn, *a) -> bool:
        """Run a profile change; a refusal from the server (or no connection) becomes a toast."""
        try:
            fn(*a); return True
        except ValueError as e:
            self.say(str(e)); return False

    def delete(self):
        try:
            self.save.delete_deck(self.viewing); self.viewing = min(self.viewing, len(self.save.decks) - 1)
        except ValueError as e:
            self.say(str(e))

    # ---- events
    def visible_cards(self):
        cs = sorted(CARDS.values(), key=lambda c: (self.save.collection.get(c.id, 0) == 0, -c.rarity.order, c.cost, c.name))
        return [c for c in cs if self.filter is None or c.rarity is self.filter]

    def handle_event(self, ev):
        if ev.type == pygame.KEYDOWN and ev.key == pygame.K_ESCAPE:
            self.back(); return
        if ev.type == pygame.MOUSEWHEEL:
            self.scroll -= ev.y * 50; return
        if ev.type != pygame.MOUSEBUTTONDOWN: return
        pos = ev.pos
        if ev.button == 1:
            if self.back_btn.click(pos): return
            for b in self.btns.values():
                if b.click(pos): return
            for r, i in self.tab_rects:
                if r.collidepoint(pos):
                    if i == -2:
                        try: self.viewing = self.save.new_deck()
                        except ValueError as e: self.say(str(e))
                    else:
                        self.viewing = i
                    return
            for r, key in getattr(self, "filter_rects", []):
                if r.collidepoint(pos):
                    self.filter = key; self.scroll = 0; return
            if GRID.collidepoint(pos):
                for r, c in self.tile_rects:
                    if r.collidepoint(pos): self.add(c); return
            for r, cid in self.row_rects:
                if r.collidepoint(pos): self.remove(cid); return
        elif ev.button == 3 and GRID.collidepoint(pos):
            for r, c in self.tile_rects:
                if r.collidepoint(pos): self.remove(c.id); return

    def update(self, dt):
        self.t += dt
        if self.toast[1] > 0: self.toast = (self.toast[0], self.toast[1] - dt)
        err = getattr(self.save, "last_error", "")
        if err:                                      # a background deck sync was refused: the server's copy was restored
            self.save.last_error = ""
            self.viewing = min(self.viewing, len(self.save.decks) - 1)
            self.say(err)

    # ---- drawing
    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        surf.fill(T.BG)
        for y in range(0, T.H, 4):
            pygame.draw.line(surf, T.lerp((22, 18, 46), (8, 6, 18), y / T.H), (0, y), (T.W, y))
        text(surf, "COLLECTION & DECKS", (T.W // 2 - 140, 10), 30, (255, 215, 90), True, "midtop")
        owned = sum(1 for c in CARDS if self.save.collection.get(c, 0) > 0)
        text(surf, f"{owned}/{len(CARDS)} cards discovered", (T.W // 2 - 140, 46), 13, T.MUTED, False, "midtop")
        coin_text(surf, self.save.coins, (T.W - 24, 22))
        self.back_btn.draw(surf, mouse)
        self._draw_filters(surf, mouse)
        self._draw_grid(surf, mouse)
        self._draw_panel(surf, mouse)
        if self.toast[1] > 0:
            r = text(surf, self.toast[0], (410, 100), 17, (255, 255, 255), True, "midtop")
            pygame.draw.rect(surf, (140, 30, 50), r.inflate(24, 10), border_radius=8)
            text(surf, self.toast[0], (410, 100), 17, (255, 255, 255), True, "midtop", False)

    def _draw_filters(self, surf, mouse):
        self.filter_rects = []
        x = 150
        for key, label in [(None, "All")] + [(r, r.value) for r in Rarity]:
            r = pygame.Rect(x, 70, 96 if key else 60, 30)
            on = self.filter is key
            col = T.RARITY[key.value][1] if key else (70, 60, 120)
            rounded(surf, col if on else T.lerp(col, (20, 16, 36), .6), r, 8)
            if on: rounded(surf, (255, 255, 255), r, 8, 2)
            text(surf, label, r.center, 13, T.TEXT, True, "center", False)
            self.filter_rects.append((r, key)); x += r.w + 6

    def _draw_grid(self, surf, mouse):
        cards = self.visible_cards()
        cols = GRID.w // (TILE_W + GAP)
        rows = (len(cards) + cols - 1) // cols
        content = rows * (TILE_H + GAP)
        self.scroll = max(0, min(self.scroll, max(0, content - GRID.h)))
        rounded(surf, (18, 14, 34), GRID.inflate(8, 8), 10)
        clip = surf.get_clip(); surf.set_clip(GRID)
        self.tile_rects = []
        hover = None
        in_deck = Counter(self.cards)
        for i, c in enumerate(cards):
            r = pygame.Rect(GRID.x + (i % cols) * (TILE_W + GAP) + 4, GRID.y + (i // cols) * (TILE_H + GAP) - self.scroll + 4, TILE_W, TILE_H)
            if r.bottom < GRID.y or r.y > GRID.bottom: continue
            own = self.save.collection.get(c.id, 0)
            self._tile(surf, c, r, own, in_deck[c.id])
            self.tile_rects.append((r, c))
            if r.collidepoint(mouse) and GRID.collidepoint(mouse): hover = (r, c)
        surf.set_clip(clip)
        if content > GRID.h:   # scrollbar
            h = max(30, GRID.h * GRID.h // content); y = GRID.y + (GRID.h - h) * self.scroll // max(1, content - GRID.h)
            pygame.draw.rect(surf, (90, 80, 140), (GRID.right + 2, y, 5, h), border_radius=3)
        if hover:
            r, c = hover
            card = draw_card(c)
            if self.save.collection.get(c.id, 0) == 0: card.fill((90, 90, 90), special_flags=pygame.BLEND_MULT)
            x = r.right + 8 if r.right + 208 < T.W - 440 else r.x - 208
            surf.blit(card, (max(8, x), max(8, min(T.H - 298, r.y - 60))))

    def _tile(self, surf, c, r, own, ndeck):
        frame, glow = T.RARITY[c.rarity.value]
        rounded(surf, glow, r, 9); rounded(surf, frame if own else (70, 66, 86), r.inflate(-3, -3), 8)
        inner = r.inflate(-8, -8)
        rounded(surf, (22, 18, 38), inner, 6)
        por = pygame.transform.smoothscale(get_portrait(c), (inner.w, int(inner.w * .72)))
        if not own: por.fill((40, 40, 50), special_flags=pygame.BLEND_MULT)
        surf.blit(por, inner.topleft)
        if not own:
            text(surf, "?", (inner.centerx, inner.y + por.get_height() // 2), 40, (160, 156, 190), True, "center")
        text(surf, c.name if own else "Locked", (inner.centerx, inner.y + por.get_height() + 4), 12, T.TEXT if own else T.MUTED, True, "midtop")
        text(surf, f"{c.rarity.value}", (inner.centerx, inner.bottom - 30), 11, frame if own else T.MUTED, False, "midtop")
        pygame.draw.circle(surf, (0, 0, 0), (r.x + 16, r.y + 16), 12)
        pygame.draw.circle(surf, T.VIBE if own else (90, 90, 110), (r.x + 16, r.y + 16), 10)
        text(surf, str(c.cost), (r.x + 16, r.y + 16), 14, (10, 20, 50), True, "center", False)
        if own:
            b = pygame.Rect(r.right - 34, r.y + 6, 28, 20)
            rounded(surf, (0, 0, 0), b, 6); text(surf, f"x{own}", b.center, 13, (255, 215, 90), True, "center", False)
            if ndeck:
                d = pygame.Rect(r.x + 8, r.bottom - 22, r.w - 16, 16)
                rounded(surf, (0, 120, 70), d, 5); text(surf, f"in deck: {ndeck}", d.center, 11, T.TEXT, True, "center", False)

    def _draw_panel(self, surf, mouse):
        rounded(surf, T.PANEL, PANEL, 14)
        self.tab_rects = []
        x = PANEL.x + 10
        for i, d in enumerate(self.save.decks):
            r = pygame.Rect(x, PANEL.y + 10, 78, 32)
            on = i == self.viewing
            rounded(surf, (70, 56, 130) if on else (36, 30, 62), r, 8)
            if on: rounded(surf, (255, 255, 255), r, 8, 2)
            label = ("* " if i == self.save.active else "") + str(i + 1)
            text(surf, label, r.center, 15, T.TEXT, True, "center", False)
            self.tab_rects.append((r, i)); x += r.w + 6
        if len(self.save.decks) < MAX_DECKS:
            r = pygame.Rect(x, PANEL.y + 10, 40, 32)
            rounded(surf, (30, 90, 60), r, 8); text(surf, "+", r.center, 22, T.TEXT, True, "center", False)
            self.tab_rects.append((r, -2))
        d = self.save.decks[self.viewing]
        title = d["name"] + ("   (ACTIVE)" if self.viewing == self.save.active else "")
        text(surf, title, (PANEL.x + 14, PANEL.y + 54), 20, (255, 215, 90) if self.viewing == self.save.active else T.TEXT, True)
        n = len(d["cards"])
        text(surf, f"{n}/{DECK_SIZE}", (PANEL.right - 14, PANEL.y + 56), 20, T.GOOD if n == DECK_SIZE else T.BAD, True, "topright")
        # rows
        self.row_rects = []
        counts = Counter(d["cards"])
        order = sorted(counts, key=lambda c: (-CARDS[c].rarity.order, CARDS[c].cost, CARDS[c].name))
        y = PANEL.y + 88
        for cid in order:
            c = CARDS[cid]; r = pygame.Rect(PANEL.x + 10, y, PANEL.w - 20, 24)
            hot = r.collidepoint(mouse)
            rounded(surf, T.lerp(T.RARITY[c.rarity.value][1], (20, 16, 36), .35 if not hot else .1), r, 6)
            pygame.draw.circle(surf, T.VIBE, (r.x + 14, r.centery), 9)
            text(surf, str(c.cost), (r.x + 14, r.centery), 12, (10, 20, 50), True, "center", False)
            text(surf, c.name, (r.x + 32, r.centery), 14, T.TEXT, True, "midleft", False)
            text(surf, f"x{counts[cid]}", (r.right - 10, r.centery), 14, (255, 215, 90), True, "midright", False)
            self.row_rects.append((r, cid)); y += 27
        if not order:
            text(surf, "Click cards on the left to add them.", (PANEL.x + 14, y + 10), 14, T.MUTED)
        # curve + rarity
        cy = PANEL.y + 88 + 12 * 27 + 12
        text(surf, "ENERGY CURVE", (PANEL.x + 14, cy - 6), 11, T.MUTED, True)
        curve = Counter(min(6, CARDS[c].cost) for c in d["cards"])
        for k in range(1, 7):
            h = min(46, curve[k] * 7)
            pygame.draw.rect(surf, T.VIBE, (PANEL.x + 16 + (k - 1) * 22, cy + 66 - h, 16, h))
            if curve[k]: text(surf, str(curve[k]), (PANEL.x + 24 + (k - 1) * 22, cy + 64 - h), 10, T.TEXT, True, "midbottom", False)
            text(surf, str(k) + ("+" if k == 6 else ""), (PANEL.x + 24 + (k - 1) * 22, cy + 68), 10, T.MUTED, False, "midtop")
        rc = Counter(CARDS[c].rarity for c in d["cards"])
        for i, r in enumerate(Rarity):
            text(surf, f"{r.value[:3]} {rc[r]}/{r.deck_limit}", (PANEL.x + 165 + (i % 2) * 130, cy + (i // 2) * 18), 12,
                 T.BAD if rc[r] > r.deck_limit else T.RARITY[r.value][0], True)
        errs = self.save.deck_errors(self.viewing)
        for i, e in enumerate(errs[:2]):
            text(surf, e, (PANEL.x + 14, PANEL.bottom - 144 + i * 16), 12, T.BAD)
        if not errs:
            text(surf, "Deck is legal!", (PANEL.x + 14, PANEL.bottom - 144), 13, T.GOOD, True)
        for k, b in self.btns.items():
            b.enabled = not (k == "active" and self.viewing == self.save.active)
            b.draw(surf, mouse)
