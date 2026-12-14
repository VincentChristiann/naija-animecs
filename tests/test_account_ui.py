"""The pygame client against a live account server (headless): login screens, server-backed shop/decks,
resume after restart, and a story chapter played end to end on the server."""
import os
import tempfile
import time
import unittest
from unittest import mock

os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
try:
    import pygame
    HAVE = True
except ImportError:
    HAVE = False

from naija_animecs import ai
from naija_animecs.net.accounts import AccountStore, hash_password
from naija_animecs.net.server import ServerThread
from naija_animecs.story import CHAPTERS

PW = "correct-horse-1"


@unittest.skipUnless(HAVE, "pygame not installed")
class AccountUITests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        from naija_animecs.net import accounts, server as srvmod
        cls.patches = [mock.patch.object(srvmod, "hash_password", lambda pw: hash_password(pw, 10))]
        for p in cls.patches: p.start()
        cls.store = AccountStore()
        cls.srv = ServerThread("127.0.0.1", 0, bot_delay=0.0, store=cls.store, register_limit=10_000, max_msgs_per_sec=10_000)
        assert cls.srv.start(), cls.srv.error
        cls.addr = f"127.0.0.1:{cls.srv.port}"
        cls._tmp = tempfile.TemporaryDirectory()

    @classmethod
    def tearDownClass(cls):
        cls.srv.stop()
        for p in cls.patches: p.stop()
        cls._tmp.cleanup()

    n = 0
    def new_app(self, fresh=True):
        from naija_animecs.client.app import App
        if fresh:
            AccountUITests.n += 1
            self.path = os.path.join(self._tmp.name, f"save{AccountUITests.n}.json")
        os.environ["NAIJA_SAVE"] = self.path
        app = App(); self.addCleanup(self._close, app)
        return app

    @staticmethod
    def _close(app):
        if app.remote is not None: app.remote.client.close()
        app.drop_net()

    def tick(self, app, n=1, dt=0.05):
        for _ in range(n):
            app._poll_resume()
            if app.remote is not None: app.remote.tick()          # what App.run() does each frame
            app.scene.update(dt)
        app.scene.draw(app.screen)

    def wait(self, app, cond, timeout=8.0):
        end = time.time() + timeout
        while time.time() < end:
            self.tick(app)
            if cond(): return
            time.sleep(0.01)
        self.fail("timed out waiting")

    def register(self, app, name=None):
        AccountUITests.n += 1
        name = name or f"hero{AccountUITests.n}_{int(time.time() * 1000) % 100000}"
        app.goto_account()
        sc = app.scene
        sc.server.value, sc.user.value, sc.pw.value = self.addr, name, PW
        sc.submit("register")
        self.wait(app, lambda: app.remote is not None or sc.status[1] == (255, 120, 120))
        self.assertIsNotNone(app.remote, sc.status)
        return name

    # ---------------------------------------------------------------- tests
    def test_register_screen_and_menu_chip(self):
        app = self.new_app()
        name = self.register(app)
        self.assertEqual(app.save.account["username"], name)
        self.assertTrue(app.save.account["token"])
        self.assertEqual(app.profile.coins, 200)
        self.tick(app, 2)                              # account screen draws "manage" view
        app.goto_menu(); self.tick(app, 2)
        self.assertIn(name, app.scene.acct_btn.label)
        app.goto_online(); self.tick(app, 2)          # online menu shows the account, not editable fields
        self.assertTrue(app.scene.acct)

    def test_bad_login_shows_error_and_stays_local(self):
        app = self.new_app()
        app.goto_account(); sc = app.scene
        sc.server.value, sc.user.value, sc.pw.value = self.addr, "nobody_here", "wrong-password-1"
        sc.submit("login")
        self.wait(app, lambda: sc.status[1] == (255, 120, 120))
        self.assertIn("Wrong username or password", sc.status[0])
        self.assertIsNone(app.remote); self.assertIs(app.profile, app.save)
        sc.server.value = "127.0.0.1:1"; sc.submit("login")
        self.wait(app, lambda: "Could not reach" in sc.status[0])

    def test_shop_and_decks_are_server_backed(self):
        from naija_animecs.client.shop import PackOpening, Shop
        app = self.new_app(); name = self.register(app)
        local_coins = app.save.coins
        app.goto_shop(); sh = app.scene; self.tick(app, 2)
        sh.buy("street")
        self.assertIsInstance(app.scene, PackOpening)
        self.assertEqual(app.remote.coins, 100)
        self.assertEqual(app.save.coins, local_coins)                                # local save untouched
        aid = self.store.credentials(name)[0]
        self.assertEqual(self.store.profile(aid).coins, 100)                          # ... the server paid
        # deck edit: optimistic locally, synced after a pause
        from naija_animecs.client.deck_builder import DeckBuilder
        app.goto_decks(); db = app.scene; self.tick(app, 2)
        cards = list(app.remote.decks[0]["cards"])
        db.remove(cards[0])
        self.assertEqual(len(app.remote.decks[0]["cards"]), 11)
        self.assertEqual(len(self.store.profile(aid).decks[0]["cards"]), 12)          # not sent yet
        time.sleep(0.7); self.tick(app, 2)
        self.assertEqual(len(self.store.profile(aid).decks[0]["cards"]), 11)          # debounce flushed it
        db.auto(); self.assertEqual(len(app.remote.decks[0]["cards"]), 12)
        db.set_active()
        db.remove(cards[0]); app.goto_menu()                                          # leaving a screen flushes
        self.assertEqual(len(self.store.profile(aid).decks[0]["cards"]), 11)

    def test_resume_after_restart_and_logout(self):
        app = self.new_app(); name = self.register(app)
        app.remote.buy_pack("street")
        coins = app.remote.coins
        app2 = self.new_app(fresh=False)             # same save file = restarting the game
        self.wait(app2, lambda: app2.remote is not None)
        self.assertEqual(app2.remote.username, name); self.assertEqual(app2.remote.coins, coins)
        app2.goto_menu(); self.tick(app2, 2)
        app2.logout()
        self.assertIsNone(app2.remote); self.assertEqual(app2.save.account, {})
        self.assertIsNone(self.store.authenticate(app.remote.token))                 # token revoked server-side
        app3 = self.new_app(fresh=False); self.tick(app3, 3)
        self.assertIsNone(app3.remote)

    def test_expired_session_is_forgotten(self):
        app = self.new_app(); self.register(app)
        self.store.db.execute("DELETE FROM tokens")
        app2 = self.new_app(fresh=False)
        self.wait(app2, lambda: app2._resume is None)
        self.assertIsNone(app2.remote); self.assertEqual(app2.save.account, {})
        self.assertIn("expired", app2.account_note)

    def test_server_down_keeps_login_and_local_play(self):
        app = self.new_app(); name = self.register(app)
        acc = dict(app.save.account); acc["server"] = "127.0.0.1:1"
        app.save.account = acc; app.save.save()
        app2 = self.new_app(fresh=False)
        self.wait(app2, lambda: app2._resume is None, 10)
        self.assertIsNone(app2.remote); self.assertIn("Offline", app2.account_note)
        self.assertEqual(app2.save.account["username"], name)                         # login kept for next time
        self.assertIs(app2.profile, app2.save)
        app2.goto_account(); self.tick(app2, 3); app2.goto_menu(); self.tick(app2, 2)
        app2.start_battle(list(__import__("naija_animecs.engine", fromlist=["Mode"]).Mode)[0], seed=1); self.tick(app2, 2)

    def test_online_story_chapter_end_to_end(self):
        from naija_animecs.client.account import StoryLink
        from naija_animecs.client.online import NetBattle
        from naija_animecs.client.story_scenes import Dialogue, RewardScreen, StoryMap
        app = self.new_app(); name = self.register(app)
        app.goto_story(); self.tick(app, 2)
        self.assertFalse(hasattr(app.scene, "x"))                                      # StoryMap draws with server profile
        for attempt in range(8):
            app.play_chapter(CHAPTERS[0])
            for _ in range(10):
                if not isinstance(app.scene, Dialogue): break
                app.scene.finish()
                self.tick(app)
            self.assertIsInstance(app.scene, StoryLink)
            self.wait(app, lambda: isinstance(app.scene, NetBattle))
            nb = app.scene
            end = time.time() + 60
            while time.time() < end and not (nb.g.over and nb.rewards):
                self.tick(app, 1, 0.05)
                if nb.my_turn() and not nb.g.over:
                    act = ai.next_action(nb.g)
                    nb._send(act)
                time.sleep(0.002)
            self.assertTrue(nb.g.over and nb.rewards, "match didn't finish")
            won = nb.rewards["won"]
            nb._continue()
            if won:
                self.assertIsInstance(app.scene, Dialogue)
                app.scene.finish()
                self.assertIsInstance(app.scene, RewardScreen)
                self.tick(app, 5)
                app.scene.on_done()
                self.assertIsInstance(app.scene, StoryMap)
                break
            self.assertIsInstance(app.scene, StoryMap)
            time.sleep(0.4)
        else:
            self.skipTest("bot lost 8 times in a row")
        self.assertIn(1, app.remote.cleared)
        self.assertEqual(app.save.cleared, set())                                      # local save untouched
        aid = self.store.credentials(name)[0]
        self.assertIn(1, self.store.profile(aid).cleared)
        self.assertGreater(app.remote.coins, 200)

    def test_story_locked_chapter_comes_back_with_message(self):
        from naija_animecs.client.account import StoryLink
        from naija_animecs.client.story_scenes import StoryMap
        app = self.new_app(); self.register(app)
        app.scene = StoryLink(app, CHAPTERS[3], lambda *a: None)                      # chapter 4 is locked
        self.wait(app, lambda: isinstance(app.scene, StoryMap))
        self.assertIn("locked", app.scene.msg[0])

    def test_local_quick_battle_pays_no_coins_when_logged_in(self):
        from naija_animecs.client.battle import Battle
        from naija_animecs.engine import Mode
        app = self.new_app(); self.register(app)
        app.start_battle(Mode.DUEL, seed=2); b = app.scene
        b.g.players[0].is_ai = True
        for _ in range(4000):
            if b.g.over: break
            self.tick(app, 1, 1.0)
        self.tick(app, 3)
        self.assertEqual(b.coins_won, 0)
        self.assertEqual(app.save.coins, 200)


if __name__ == "__main__":
    unittest.main()
