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
        import tempfile
        cls._tmp = tempfile.TemporaryDirectory()
        os.environ["NAIJA_SAVE"] = os.path.join(cls._tmp.name, "save.json")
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

    def test_story_flow_end_to_end(self):
        """intro -> battle (bot pilots us) -> outro -> reward -> map, with save written."""
        from naija_animecs.client.battle import Battle
        from naija_animecs.client.story_scenes import Dialogue, RewardScreen, StoryMap
        from naija_animecs.story import CHAPTERS
        self.app.save.reset()
        self.app.goto_story(); self.tick(2)
        self.assertIsInstance(self.app.scene, StoryMap)
        self.app.play_chapter(CHAPTERS[0])
        self.assertIsInstance(self.app.scene, Dialogue)
        for _ in range(10):       # click through intro
            if not isinstance(self.app.scene, Dialogue): break
            self.app.scene.advance(); self.tick(1)
            self.app.scene.advance()
        self.assertIsInstance(self.app.scene, Battle)
        b = self.app.scene
        b.g.players[0].is_ai = True
        for _ in range(4000):
            if b.g.over: break
            self.tick(1, 1.0)
        self.assertTrue(b.g.over)
        if b.g.winner_team == 0:
            b._continue()
            self.assertIsInstance(self.app.scene, Dialogue)
            self.app.scene.finish()
            self.assertIsInstance(self.app.scene, RewardScreen)
            self.tick(30)
            self.app.scene.on_done()
            self.assertIn(1, self.app.save.cleared)
        else:
            b._continue()
            self.assertIsInstance(self.app.scene, StoryMap)
            self.assertEqual(self.app.save.losses, 1)

    def test_every_story_screen_draws(self):
        from naija_animecs.client.story_scenes import RewardScreen
        from naija_animecs.story import CHAPTERS
        self.app.goto_story()
        for ch in CHAPTERS:
            self.app.scene.sel = ch.id; self.tick(1)
        self.app.scene = RewardScreen(self.app, ["wizkid_sun", "nigerian_mother"], CHAPTERS[7], lambda: None)
        self.tick(40)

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
