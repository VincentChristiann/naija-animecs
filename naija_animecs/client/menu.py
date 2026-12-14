"""Title / mode-select screen."""
from __future__ import annotations

import math
import random

import pygame

from ..engine import Mode
from ..roster import CARDS
from .. import __version__
from . import theme as T
from .art import PH, PW, get_portrait
from .render import Button, rounded, text


class Menu:
    def __init__(self, app):
        self.app = app
        self.t = 0.0
        rng = random.Random(7)
        cards = list(CARDS.values())
        self.tiles = [(rng.choice(cards), rng.randrange(T.W), rng.randrange(T.H), rng.uniform(.3, .9), rng.uniform(20, 60)) for _ in range(14)]
        x, w = 80, 360
        defs = [("Story Mode", app.goto_story, (160, 110, 20)),
                ("1v1  Duel", lambda: app.start_battle(Mode.DUEL), (0, 120, 70)),
                ("2v2  Team Battle", lambda: app.start_battle(Mode.TEAMS), (40, 90, 170)),
                ("Free For All  (4 players)", lambda: app.start_battle(Mode.FFA), (160, 60, 90)),
                ("Online Play", app.goto_online, (20, 110, 130)),
                ("Collection & Decks", app.goto_decks, (90, 60, 150)),
                ("Card Shop", app.goto_shop, (150, 90, 30)),
                ("Settings", app.goto_settings, (60, 60, 90)),
                ("Quit", app.quit, (70, 50, 60))]
        self.buttons = []
        for i, (label, cb, col) in enumerate(defs):
            if i < 7:
                self.buttons.append(Button((x, 250 + i * 52, w, 44), label, cb, 22, color=col))
            else:    # Settings + Quit share the last row
                self.buttons.append(Button((x + (i - 7) * (w // 2 + 6), 250 + 7 * 52, w // 2 - 6, 42), label, cb, 18, color=col))
        self.acct_btn = Button((T.W - 250, 56, 230, 30), "", app.goto_account, 14, color=(50, 44, 96))
        self.showcase = [CARDS["wizkid_sun"], CARDS["nigerian_mother"], CARDS["afro_beat_king"], CARDS["jagabaan_ghost"]]

    def handle_event(self, ev):
        if ev.type == pygame.MOUSEBUTTONDOWN and ev.button == 1:
            for b in self.buttons + [self.acct_btn]:
                if b.click(ev.pos): return

    def update(self, dt):
        self.t += dt

    def draw(self, surf):
        mouse = pygame.mouse.get_pos()
        surf.fill(T.BG)
        for card, x, y, sp, drift in self.tiles:
            img = pygame.transform.smoothscale(get_portrait(card), (PW, PH)); img.set_alpha(70)
            surf.blit(img, ((x + self.t * drift) % (T.W + PW) - PW, (y + math.sin(self.t * sp) * 20)))
        ov = pygame.Surface((T.W, T.H), pygame.SRCALPHA); ov.fill((10, 8, 22, 175)); surf.blit(ov, (0, 0))
        for i, c in enumerate((T.NAIJA_GREEN, (255, 255, 255), T.NAIJA_GREEN)):
            pygame.draw.rect(surf, c, (80, 60 + i * 8, 360, 8))
        text(surf, "NAIJA", (78, 92), 78, (255, 255, 255), True)
        text(surf, "ANIMECS", (80, 162), 62, (255, 215, 90), True)
        text(surf, "Collect. Battle. Naija no dey carry last.", (82, 236), 15, T.MUTED)
        for b in self.buttons: b.draw(surf, mouse)
        # showcase fan of legendary/unique cards
        from .render import draw_card
        for i, c in enumerate(self.showcase):
            card = draw_card(c)
            bob = math.sin(self.t * 1.4 + i) * 6
            rot = (i - 1.5) * 7
            card = pygame.transform.rotozoom(card, -rot, 1.0)
            surf.blit(card, card.get_rect(center=(640 + i * 150, 390 + abs(i - 1.5) * 18 + bob)))
        from .deck_builder import coin_text
        coin_text(surf, self.app.profile.coins, (T.W - 20, 20), size=24)
        a = self.app
        if a.remote is not None:
            self.acct_btn.label, self.acct_btn.color = f"@{a.remote.username}  (online)", (0, 100, 70)
        elif a.save.account:
            self.acct_btn.label, self.acct_btn.color = f"@{a.save.account['username']}  (offline)", (120, 80, 20)
        else:
            self.acct_btn.label, self.acct_btn.color = "Log in / Register", (50, 44, 96)
        self.acct_btn.draw(surf, mouse)
        text(surf, f"v{__version__}", (T.W - 16, T.H - 24), 12, T.MUTED, False, "topright")
