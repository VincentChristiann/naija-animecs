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

    # ---------------- online ----------------
    def _wait(self, pred, secs=8.0):
        import time
        end = time.time() + secs
        while time.time() < end:
            self.tick(1, 0.02); time.sleep(0.003)
            if pred(): return True
        return False

    def _go_online_hosting(self):
        from naija_animecs.client import online
        online.OnlineMenu.HOST_PORT = 0        # random free port: no clashes
        self.app.save.reset(); self.app.goto_online(); self.tick(2)
        self.app.scene.toggle_host(); self.assertIsNotNone(self.app.hosted)
        self.addCleanup(self._stop_hosting)

    def _stop_hosting(self):
        self.app.drop_net()
        if self.app.hosted: self.app.hosted.stop(); self.app.hosted = None

    def test_online_menu_validation(self):
        from naija_animecs.client import online
        self.app.save.reset(); self.app.goto_online(); self.tick(2)
        m = self.app.scene
        m.addr.value = "bad:port"; m.quick("1v1"); self.assertIn("port", m.status[0].lower())
        m.addr.value = "127.0.0.1:1"; m.code.value = "AB"; m.join(); self.assertIn("4-letter", m.status[0])
        self.app.save.set_deck(0, ["danfo_drift"]); m.quick("1v1"); self.assertIn("deck", m.status[0].lower())
        self.assertIsNone(self.app.net)

    def test_connection_failure_is_reported(self):
        self.app.save.reset(); self.app.goto_online(); m = self.app.scene
        m.addr.value = "127.0.0.1:1"; m.quick("1v1")
        self.assertTrue(self._wait(lambda: "connect" in self.app.scene.status[0].lower() and self.app.net is None))
        self.assertEqual(self.app.save.coins, 200)

    def test_online_room_to_finished_match_through_ui(self):
        from naija_animecs.client import online
        from naija_animecs.net.client import NetClient
        from naija_animecs.net.clientgame import ClientGame
        self._go_online_hosting()
        sc = self.app.scene; sc.create()
        self.assertTrue(self._wait(lambda: isinstance(self.app.scene, online.Lobby)))
        lobby = self.app.scene
        deck = [c.id for c in self.app.save.active_deck_cards()]
        foe = NetClient("127.0.0.1", self.app.hosted.port, "Chidi"); self.addCleanup(foe.close)
        foe.send({"t": "join_room", "code": lobby.room["code"], "deck": deck})
        self.assertTrue(self._wait(lambda: all(s["name"] for s in self.app.scene.room["seats"])))
        self.tick(2); self._click(lobby.start_btn.rect.center)
        self.assertTrue(self._wait(lambda: isinstance(self.app.scene, online.NetBattle)))
        b = self.app.scene
        import time
        from naija_animecs import ai
        fg, fseat, fwait, end = ClientGame(), None, False, time.time() + 90
        while not b.g.over and time.time() < end:
            for m in foe.poll():
                if m["t"] == "start": fseat = m["seat"]; fg.apply(m["view"], m["log"]); fwait = False
                elif m["t"] in ("state", "over"): fg.apply(m["view"], m["log"]); fwait = False
            if fseat is not None and fg.active.pid == fseat and not fg.over and not fwait:
                foe.send(dict(ai.next_action(fg), t="action")); fwait = True
            self.tick(1, 0.02)
            if b.my_turn():
                a = ai.next_action(b.g)
                if a["a"] == "play": b.try_play(a["i"])
                elif a["a"] == "move": b.try_move(a["f"], a["m"], a["tg"])
                else: b.end_turn()
            time.sleep(0.002)
        self.assertTrue(b.g.over)
        self.tick(3)
        won = b.g.winner_team == b.g.players[b.me].team
        self.assertEqual(b.coins_won, 20 if won else 0)
        self._click(b.over_btns[0].rect.center)
        self.assertIsInstance(self.app.scene, online.OnlineMenu)

    def test_quick_match_with_bots_through_ui(self):
        from naija_animecs.client import online
        self._go_online_hosting()
        sc = self.app.scene; sc.addr.value = f"127.0.0.1:{self.app.hosted.port}"; sc.quick("2v2")
        self.assertTrue(self._wait(lambda: isinstance(self.app.scene, online.Queue)))
        q = self.app.scene; self.assertEqual((q.have, q.need), (1, 4))
        self.tick(2); self._click(q.bots.rect.center)
        self.assertTrue(self._wait(lambda: isinstance(self.app.scene, online.NetBattle)))
        b = self.app.scene
        self.assertEqual(len(b.g.players), 4)
        self.assertIsNone(b.g.players[1].hand[0])          # opponents' hands are hidden from the client
        self.tick(3)

    def test_leaving_midgame_forfeits_to_bot(self):
        from naija_animecs.client import online
        self._go_online_hosting()
        sc = self.app.scene; sc.quick("1v1")
        self.assertTrue(self._wait(lambda: isinstance(self.app.scene, online.Queue)))
        self.tick(2); self._click(self.app.scene.bots.rect.center)
        self.assertTrue(self._wait(lambda: isinstance(self.app.scene, online.NetBattle)))
        b = self.app.scene; self.tick(2)
        b.handle_event(pygame.event.Event(pygame.KEYDOWN, key=pygame.K_ESCAPE, unicode="", mod=0))
        self.assertIsInstance(self.app.scene, online.NetBattle)       # first Esc only warns
        b.handle_event(pygame.event.Event(pygame.KEYDOWN, key=pygame.K_ESCAPE, unicode="", mod=0))
        self.assertIsInstance(self.app.scene, online.OnlineMenu)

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
