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

    def _click(self, pos, button=1):
        self.app.scene.handle_event(pygame.event.Event(pygame.MOUSEBUTTONDOWN, button=button, pos=pos))

    def test_shop_buy_open_and_reveal(self):
        from naija_animecs.client.shop import PackOpening, Shop
        self.app.save.reset(); self.app.save.coins = 500
        self.app.goto_shop(); self.tick(3)
        self.assertIsInstance(self.app.scene, Shop)
        self._click(self.app.scene.pack_rects["street"].center)
        self.assertIsInstance(self.app.scene, PackOpening)
        self.assertEqual(self.app.save.coins, 400)
        sc = self.app.scene
        self.tick(60, 0.05)                       # pack shakes, bursts, reveal stage
        self.assertEqual(sc.stage, "reveal")
        for i in range(5): self._click(sc.card_rect(i).center)
        self.tick(20, 0.05)
        self.assertTrue(sc.all_flipped())
        self._click(sc.btn_again.rect.center)     # open another
        self.assertEqual(self.app.save.coins, 300)
        self.assertEqual(sum(self.app.save.collection.values()), 12 + 10)

    def test_shop_blocks_when_broke(self):
        from naija_animecs.client.shop import Shop
        self.app.save.reset(); self.app.save.coins = 50
        self.app.goto_shop(); self.tick(2)
        self._click(self.app.scene.pack_rects["street"].center)
        self.assertIsInstance(self.app.scene, Shop)
        self.assertEqual(self.app.save.coins, 50)

    def test_deck_builder_add_remove_activate(self):
        self.app.save.reset()
        self.app.goto_decks(); self.tick(2)
        b = self.app.scene
        r, c = next((r, c) for r, c in b.tile_rects if self.app.save.collection.get(c.id))
        self._click(r.center, 3); self.tick(1)                                 # right-click removes
        self.assertEqual(len(self.app.save.deck["cards"]), 11)
        self._click(r.center); self.tick(1)                                    # left-click adds back
        self.assertEqual(len(self.app.save.deck["cards"]), 12)
        self._click(r.center); self.tick(1)                                    # full -> toast, no change
        self.assertEqual(len(self.app.save.deck["cards"]), 12)
        self.assertGreater(b.toast[1], 0)
        locked = next((r, c) for r, c in b.tile_rects if not self.app.save.collection.get(c.id))
        before = list(self.app.save.deck["cards"])
        self._click(locked[0].center); self.assertEqual(self.app.save.deck["cards"], before)
        idx = self.app.save.new_deck(); b.viewing = idx; self.tick(1)
        self.app.save.auto_fill(idx); self.tick(1)
        b.btns["active"].cb(); self.assertEqual(self.app.save.active, idx)

    def test_story_uses_active_deck_and_blocks_illegal(self):
        from naija_animecs.client.battle import Battle
        from naija_animecs.client.story_scenes import Dialogue, StoryMap
        from naija_animecs.story import CHAPTERS
        sv = self.app.save; sv.reset()
        sv.set_deck(0, ["danfo_drift"] * 2)                    # illegal
        self.app.goto_story(); self.tick(1)
        self.app.scene.start()
        self.assertIsInstance(self.app.scene, StoryMap)         # blocked
        sv.auto_fill(0)
        sv.set_deck(0, [c for c in sv.deck["cards"]])          # legal again
        self.app.play_chapter(CHAPTERS[0]); self.app.scene.finish()
        b = self.app.scene
        self.assertIsInstance(b, Battle)
        ids = sorted(c.id for p in b.g.players[:1] for c in p.deck + p.hand)
        self.assertEqual(ids, sorted(sv.deck["cards"]))

    def test_quick_battle_uses_active_deck_and_pays_coins(self):
        sv = self.app.save; sv.reset(); coins = sv.coins
        self.app.start_battle(Mode.DUEL, seed=1); b = self.app.scene
        mine = sorted(c.id for c in b.g.players[0].deck + b.g.players[0].hand)
        self.assertEqual(mine, sorted(sv.deck["cards"]))
        b.g.players[0].is_ai = True
        for _ in range(4000):
            if b.g.over: break
            self.tick(1, 1.0)
        self.tick(3)
        if b.g.winner_team == 0:
            self.assertEqual(sv.coins, coins + 20)
        else:
            self.assertEqual(sv.coins, coins)

    def test_menu_and_new_buttons_present(self):
        self.app.goto_menu(); self.tick(1)
        labels = [b.label for b in self.app.scene.buttons]
        self.assertIn("Card Shop", labels); self.assertIn("Collection & Decks", labels)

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
