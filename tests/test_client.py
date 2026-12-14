"""Headless smoke tests for the pygame client (skipped without pygame)."""
import os
import unittest

os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
try:
    import pygame
    HAVE = True
except ImportError:
    HAVE = False

from naija_animecs.engine import Mode
from naija_animecs.roster import CARDS


@unittest.skipUnless(HAVE, "pygame not installed")
class ClientTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        from naija_animecs.client.app import App
        cls.app = App()

    def tick(self, n=1, dt=0.05):
        for _ in range(n):
            self.app.scene.update(dt)
        self.app.scene.draw(self.app.screen)

    def test_menu_renders(self):
        self.app.goto_menu(); self.tick(3)

    def test_every_card_renders(self):
        from naija_animecs.client.render import draw_card
        for c in CARDS.values():
            self.assertEqual(draw_card(c).get_size(), (200, 290))

    def test_full_games_through_ui(self):
        """Human seat just ends turn; bots play at accelerated speed. Must finish, no exceptions."""
        for mode in Mode:
            self.app.start_battle(mode, seed=4)
            b = self.app.scene
            for _ in range(6000):
                if b.g.over:
                    break
                if b.my_turn():
                    b.end_turn()
                self.tick(1, 1.0)
            self.assertTrue(b.g.over, mode)
            self.tick(2)   # draws game-over overlay

    def test_click_deploy_and_attack(self):
        self.app.start_battle(Mode.DUEL, seed=2); b = self.app.scene
        self.tick(30)
        b.g.players[0].hand = [CARDS["pidgin_poet"]]
        b.g.players[0].vibes = 6
        self.tick(2)
        r = b.hand_rects[0]
        b.handle_event(pygame.event.Event(pygame.MOUSEBUTTONDOWN, button=1, pos=(r.x + 10, r.y + 10)))
        self.assertEqual(len(b.g.players[0].board), 1)


if __name__ == "__main__":
    unittest.main()
