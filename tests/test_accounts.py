"""Accounts and server-side collections: store, profile rules, and a live server over real sockets."""
import os
import shutil
import subprocess
import tempfile
import time
import unittest
from unittest import mock

from naija_animecs import economy
from naija_animecs.net.accounts import (AccountStore, AuthError, Throttle, check_password, check_username,
                                        hash_password, verify_password)
from naija_animecs.net.client import NetClient, parse_server
from naija_animecs.net.remote import AccountClient, RemoteError, RemoteProfile
from naija_animecs.net.server import ServerThread
from naija_animecs.profile import Profile, ProfileError
from naija_animecs.roster import CARDS
from naija_animecs.story import CHAPTERS
from tests.test_net import Harness

PW = "correct-horse-1"


class StoreTests(unittest.TestCase):
    def test_hash_roundtrip_and_salt(self):
        a, b = hash_password(PW, logn=10), hash_password(PW, logn=10)
        self.assertNotEqual(a, b)                     # random salt
        self.assertNotIn(PW, a)
        self.assertTrue(verify_password(PW, a))
        self.assertFalse(verify_password(PW + "x", a))
        self.assertFalse(verify_password(PW, "garbage"))

    def test_username_and_password_rules(self):
        for bad in ("ab", "a" * 17, "has space", "emoji☃", "semi;colon", None, 5):
            with self.assertRaises(AuthError): check_username(bad)
        self.assertEqual(check_username("Tunde_01"), "Tunde_01")
        with self.assertRaises(AuthError): check_password("short")
        with self.assertRaises(AuthError): check_password("x" * 200)
        with self.assertRaises(AuthError): check_password("Tunde_01", "tunde_01")

    def test_accounts_tokens_profiles(self):
        s = AccountStore()
        a = s.create_account("Tunde", hash_password(PW, 10))
        with self.assertRaises(AuthError): s.create_account("TUNDE", "x")        # case-insensitive unique
        t = s.issue_token(a)
        self.assertEqual(s.authenticate(t), (a, "Tunde"))
        self.assertIsNone(s.authenticate("nope" * 10))
        self.assertNotIn(t, [r[0] for r in s.db.execute("SELECT hash FROM tokens")])   # only a hash is stored
        s.revoke(t)
        self.assertIsNone(s.authenticate(t))
        p = s.profile(a); p.buy_pack("street")
        self.assertEqual(s.profile(a).coins, 100)                  # persisted
        s.delete_account(a)
        self.assertEqual(s.db.execute("SELECT COUNT(*) FROM profiles").fetchone()[0], 0)   # cascade

    def test_token_expiry_and_cap(self):
        s = AccountStore(); a = s.create_account("Tunde", "x")
        t = s.issue_token(a)
        s.db.execute("UPDATE tokens SET expires=1")
        self.assertIsNone(s.authenticate(t))
        toks = [s.issue_token(a) for _ in range(15)]
        self.assertEqual(s.db.execute("SELECT COUNT(*) FROM tokens WHERE account_id=?", (a,)).fetchone()[0], 10)
        self.assertIsNotNone(s.authenticate(toks[-1]))

    def test_throttle(self):
        th = Throttle(3, 60)
        for _ in range(3): th.hit("k")
        self.assertTrue(th.blocked("k")); self.assertFalse(th.blocked("other"))
        th.reset("k"); self.assertFalse(th.blocked("k"))

    def test_corrupt_profile_row_falls_back_to_starter(self):
        s = AccountStore(); a = s.create_account("Tunde", "x")
        s.db.execute("UPDATE profiles SET data='{not json'")
        self.assertEqual(s.profile(a).coins, 200)
        s.db.execute("""UPDATE profiles SET data='{"collection":{"wizkid_sun":9999},"coins":-5,"decks":"x"}'""")
        p = s.profile(a)
        self.assertGreaterEqual(p.coins, 0)


class ProfileRuleTests(unittest.TestCase):
    def test_strict_deck_edit(self):
        p = Profile()
        owned = [c for c, n in p.collection.items() if n][0]
        p.set_deck(0, [owned], strict=True)
        with self.assertRaises(ProfileError): p.set_deck(0, ["wizkid_sun"], strict=True)       # not owned
        with self.assertRaises(ProfileError): p.set_deck(0, ["nope"], strict=True)
        with self.assertRaises(ProfileError): p.set_deck(0, [owned] * 3, strict=True)           # copy limit
        with self.assertRaises(ProfileError): p.set_deck(0, [owned] * 13, strict=True)
        with self.assertRaises(ProfileError): p.set_deck(7, [], strict=True)
        with self.assertRaises(ProfileError): p.set_deck(True, [], strict=True)
        with self.assertRaises(ProfileError): p.set_active(0, require_legal=True)               # 1 card isn't a deck

    def test_buy_needs_coins_and_unknown_pack(self):
        p = Profile(); p.coins = 99
        with self.assertRaises(ProfileError): p.buy_pack("street")
        with self.assertRaises(ProfileError): p.buy_pack("free")

    def test_daily_cap_applies_to_repeatable_income_only(self):
        p = Profile(); p.coins = 0
        self.assertEqual(p.record_quick_win("1v1", cap=30), 20)
        self.assertEqual(p.record_quick_win("1v1", cap=30), 10)       # capped to what's left today
        self.assertEqual(p.record_quick_win("1v1", cap=30), 0)
        self.assertEqual(p.coins, 30)
        new, coins = p.clear_chapter(CHAPTERS[0], cap=30)             # first clear ignores the cap
        self.assertEqual(coins, economy.story_reward(1, True))
        self.assertEqual(p.clear_chapter(CHAPTERS[0], cap=30), ([], 0))   # replay is capped
        p.earn_day -= 1                                                # next day: cap resets
        self.assertEqual(p.record_quick_win("1v1", cap=30), 20)

    def test_apply_survives_garbage(self):
        p = Profile()
        for junk in ({}, {"decks": [None]}, {"coins": "lots"}, {"collection": []}, {"cleared": 5}):
            p.apply(junk)
            self.assertGreaterEqual(len(p.decks), 1)


class ServerHarness(Harness):
    """Server with accounts; fast scrypt so tests stay quick."""
    CAP = 600
    REQUIRE = False

    @classmethod
    def setUpClass(cls):
        cls.store = AccountStore()
        cls._p = mock.patch("naija_animecs.net.accounts.SCRYPT_LOGN", 10)
        cls._p.start()
        from naija_animecs.net import accounts
        cls._dummy = mock.patch.object(accounts, "DUMMY_HASH", hash_password("x", 10)); cls._dummy.start()
        from naija_animecs.net import server as srvmod
        cls._d2 = mock.patch.object(srvmod, "DUMMY_HASH", accounts.DUMMY_HASH); cls._d2.start()
        cls._h = mock.patch.object(srvmod, "hash_password", lambda pw: hash_password(pw, 10)); cls._h.start()
        cls.srv = ServerThread("127.0.0.1", 0, turn_secs=cls.TURN, bot_delay=cls.BOT, max_msgs_per_sec=cls.RATE,
                               store=cls.store, daily_cap=cls.CAP, require_accounts=cls.REQUIRE, register_limit=10_000)
        assert cls.srv.start(), cls.srv.error

    @classmethod
    def tearDownClass(cls):
        cls.srv.stop()
        for p in (cls._h, cls._d2, cls._dummy, cls._p): p.stop()

    n = 0
    def acct(self, name=None):
        ServerHarness.n += 1
        name = name or f"user{ServerHarness.n}_{int(time.time()*1000) % 100000}"
        ac = AccountClient(f"127.0.0.1:{self.srv.port}")
        self.addCleanup(ac.close)
        m = ac.authenticate("register", name, PW)
        return ac, RemoteProfile(ac, m["profile"]), name

    def game_client(self, ac, name="x"):
        c = NetClient("127.0.0.1", self.srv.port, name, token=ac.token)
        self.addCleanup(c.close)
        c.rewards = []
        raw = c.poll
        def poll():                                   # play_out() discards unknown messages: keep `rewards`
            out = raw()
            c.rewards += [m for m in out if m["t"] == "rewards"]
            return out
        c.poll = poll
        return c, self.expect(c, "welcome")

    def rewards(self, c, timeout=5.0):
        end = time.time() + timeout
        while time.time() < end:
            c.poll()
            if c.rewards: return c.rewards.pop(0)
            time.sleep(0.01)
        self.fail("no rewards message")


class AccountFlowTests(ServerHarness):
    def test_register_login_and_errors(self):
        ac, prof, name = self.acct()
        self.assertEqual(prof.coins, 200)
        other = AccountClient(f"127.0.0.1:{self.srv.port}"); self.addCleanup(other.close)
        with self.assertRaisesRegex(RemoteError, "taken"): other.authenticate("register", name.upper(), PW)
        with self.assertRaisesRegex(RemoteError, "Username"): other.authenticate("register", "a b", PW)
        with self.assertRaisesRegex(RemoteError, "Password"): other.authenticate("register", "okname", "short")
        with self.assertRaisesRegex(RemoteError, "Wrong username or password"): other.authenticate("login", name, "wrong-password")
        with self.assertRaisesRegex(RemoteError, "Wrong username or password"): other.authenticate("login", "ghost_user", PW)
        m = other.authenticate("login", name, PW)
        self.assertEqual(m["username"], name)

    def test_login_throttle(self):
        ac, _, name = self.acct()
        bad = AccountClient(f"127.0.0.1:{self.srv.port}"); self.addCleanup(bad.close)
        for _ in range(5):
            with self.assertRaises(RemoteError): bad.authenticate("login", name, "wrong-password")
        with self.assertRaisesRegex(RemoteError, "Too many"): bad.authenticate("login", name, PW)   # even the right one
        srv = self.srv.server
        srv.login_fail_user.reset(f"{name.lower()}|127.0.0.1"); srv.login_fail_ip.reset("127.0.0.1")

    def test_stranger_cannot_lock_you_out_from_another_address(self):
        ac, _, name = self.acct()
        srv = self.srv.server
        for _ in range(5): srv.login_fail_user.hit(f"{name.lower()}|203.0.113.9")        # attacker's address, locked ...
        self.assertTrue(srv.login_fail_user.blocked(f"{name.lower()}|203.0.113.9"))
        ok = AccountClient(f"127.0.0.1:{self.srv.port}"); self.addCleanup(ok.close)
        ok.authenticate("login", name, PW)                                                 # ... you (127.0.0.1) are not

    def test_token_hello_and_logout(self):
        ac, _, name = self.acct()
        c, w = self.game_client(ac)
        self.assertEqual((w["auth"], w["account"], w["you"]), ("ok", name, name))
        bad = NetClient("127.0.0.1", self.srv.port, "Zed", token="x" * 43); self.addCleanup(bad.close)
        self.assertEqual(self.expect(bad, "welcome")["auth"], "invalid")
        old = ac.token
        ac.logout()
        c2 = NetClient("127.0.0.1", self.srv.port, "Zed", token=old); self.addCleanup(c2.close)
        self.assertEqual(self.expect(c2, "welcome")["auth"], "invalid")

    def test_resume_restores_server_state(self):
        ac, prof, name = self.acct()
        prof.buy_pack("street")
        fresh = AccountClient(f"127.0.0.1:{self.srv.port}"); self.addCleanup(fresh.close)
        data = fresh.resume(ac.token, name)["profile"]
        self.assertEqual(data["coins"], 100)
        self.assertEqual(data["packs_opened"], 1)

    def test_guest_name_cannot_pose_as_account(self):
        ac, _, name = self.acct()
        g = NetClient("127.0.0.1", self.srv.port, name); self.addCleanup(g.close)
        w = self.expect(g, "welcome")
        self.assertIsNone(w["account"]); self.assertNotEqual(w["you"], name); self.assertIn("guest", w["you"])

    def test_change_password_signs_out_everywhere(self):
        ac, _, name = self.acct()
        second = AccountClient(f"127.0.0.1:{self.srv.port}"); self.addCleanup(second.close)
        second.resume(ac.token, name)
        with self.assertRaisesRegex(RemoteError, "Wrong password"): ac.change_password("nope-nope-1", "brand-new-pass-1")
        ac.change_password(PW, "brand-new-pass-1")
        with self.assertRaises(RemoteError) as cm: second.request({"t": "profile"}, ("profile",))
        self.assertTrue(cm.exception.fatal)
        again = AccountClient(f"127.0.0.1:{self.srv.port}"); self.addCleanup(again.close)
        with self.assertRaises(RemoteError): again.authenticate("login", name, PW)
        again.authenticate("login", name, "brand-new-pass-1")

    def test_delete_account(self):
        ac, _, name = self.acct()
        with self.assertRaisesRegex(RemoteError, "Wrong password"): ac.request({"t": "delete_account", "password": "nope-nope-1"}, ("loggedout",))
        with self.assertRaises(RemoteError): ac.request({"t": "delete_account", "password": PW}, ("loggedout",))  # loggedout => fatal
        self.assertIsNone(self.store.credentials(name))

    def test_requests_need_login(self):
        c = self.client("Guest")
        for msg in ({"t": "buy_pack", "pack": "street"}, {"t": "profile"}, {"t": "deck_new"}, {"t": "story_start", "chapter": 1}):
            c.send(msg); self.expect(c, "error")


class ServerCollectionTests(ServerHarness):
    def test_buy_pack_is_server_side(self):
        ac, prof, _ = self.acct()
        cards = prof.buy_pack("street")
        self.assertEqual(len(cards), 5)
        self.assertEqual(prof.coins, 100)
        self.assertTrue(all(prof.collection.get(c, 0) >= 1 for c in cards))
        prof.buy_pack("street")
        with self.assertRaisesRegex(RemoteError, "Need 100"): prof.buy_pack("street")
        self.assertEqual(prof.coins, 0)
        with self.assertRaises(RemoteError): prof.buy_pack("legend")

    def test_client_cannot_fake_coins_or_cards(self):
        ac, prof, _ = self.acct()
        ac.request({"t": "profile", "coins": 10**9, "collection": {"wizkid_sun": 9}}, ("profile",))
        prof.refresh()
        self.assertEqual(prof.coins, 200); self.assertNotIn("wizkid_sun", prof.collection)

    def test_sell_extras(self):
        ac, prof, name = self.acct()
        server_side = self.store.profile(self.store.credentials(name)[0])
        server_side.collection["wizkid_sun"] = 5; server_side._changed()
        prof.refresh()
        before = prof.coins
        gain = prof.sell_extras()
        self.assertEqual(gain, economy.SELL_VALUE[CARDS["wizkid_sun"].rarity] * 3)
        self.assertEqual(prof.collection["wizkid_sun"], 2)
        self.assertEqual(prof.coins, before + gain)

    def test_deck_ownership_enforced_on_server(self):
        ac, prof, _ = self.acct()
        with self.assertRaisesRegex(RemoteError, "own"):
            ac.request({"t": "deck_set", "i": 0, "cards": ["wizkid_sun"] * 2}, ("profile",))
        with self.assertRaises(RemoteError): ac.request({"t": "deck_set", "i": 0, "cards": "wizkid_sun"}, ("profile",))
        with self.assertRaises(RemoteError): ac.request({"t": "deck_set", "i": 99, "cards": []}, ("profile",))
        d = prof.decks[0]["cards"]
        prof.set_deck(0, d[:5])                         # optimistic local edit ...
        prof.flush()                                    # ... then synced
        self.assertEqual(self.store.profile(self.store.credentials(ac.username)[0]).decks[0]["cards"], d[:5])
        with self.assertRaisesRegex(RemoteError, "Needs 12"): prof.set_active(0)               # incomplete deck can't be active
        prof.auto_fill(0)
        prof.set_active(0)
        i = prof.new_deck(); self.assertEqual(i, 1)
        prof.delete_deck(1)
        with self.assertRaises(RemoteError): prof.delete_deck(0)                                # always keep one

    def test_bad_local_edit_is_rolled_back_to_server_copy(self):
        ac, prof, _ = self.acct()
        owned = prof.decks[0]["cards"][0]
        prof.collection["wizkid_sun"] = 2                # a tampered client thinks it owns a Legendary
        prof.set_deck(0, ["wizkid_sun"])
        with self.assertRaises(RemoteError): prof.flush()
        self.assertNotIn("wizkid_sun", prof.collection)
        self.assertNotIn("wizkid_sun", prof.decks[0]["cards"])


class ServerMatchTests(ServerHarness):
    def start_bots(self, ac, mode="1v1"):
        c, _ = self.game_client(ac)
        c.send({"t": "quick_match", "mode": mode})
        self.expect(c, "queue"); c.send({"t": "queue_bots"})
        return c, self.expect(c, "start")

    def test_match_uses_saved_deck_not_client_deck(self):
        ac, prof, _ = self.acct()
        c, w = self.game_client(ac)
        c.send({"t": "quick_match", "mode": "1v1", "deck": ["wizkid_sun"] * 2 + ["afro_emperor"] * 10})   # ignored
        self.expect(c, "queue"); c.send({"t": "queue_bots"})
        st = self.expect(c, "start")
        saved = set(prof.decks[0]["cards"])
        me = st["view"]["players"][st["seat"]]
        self.assertTrue(set(me["hand"]) <= saved, me["hand"])

    def test_win_pays_server_side_and_respects_cap(self):
        ac, prof, _ = self.acct()
        c, st = self.start_bots(ac)
        res = self.play_out([c], {c: st})[c]
        r = self.rewards(c)
        prof.refresh()
        if res["you_won"]:
            self.assertEqual(r["coins"], economy.QUICK_WIN["1v1"])
            self.assertEqual((prof.wins, prof.coins), (1, 200 + r["coins"]))
        else:
            self.assertEqual((prof.losses, prof.coins), (1, 200))
        self.assertEqual(r["profile"]["coins"], prof.coins)

    def test_leaving_mid_match_is_a_loss(self):
        ac, prof, _ = self.acct()
        c, st = self.start_bots(ac)
        c.send({"t": "leave"}); self.expect(c, "left")
        prof.refresh(); self.assertEqual(prof.losses, 1)

    def test_one_match_per_account(self):
        ac, _, _ = self.acct()
        c1, _ = self.start_bots(ac)
        c2, _ = self.game_client(ac)
        c2.send({"t": "quick_match", "mode": "1v1"})
        self.assertIn("already", self.expect(c2, "error")["msg"])

    def test_illegal_active_deck_blocks_matchmaking(self):
        ac, prof, _ = self.acct()
        sp = self.store.profile(self.store.credentials(ac.username)[0])
        sp.decks[0]["cards"] = sp.decks[0]["cards"][:6]; sp._changed()
        c, _ = self.game_client(ac)
        c.send({"t": "quick_match", "mode": "1v1"})
        self.assertIn("legal", self.expect(c, "error")["msg"])

    def test_story_chapter_locked_then_clear_with_rewards(self):
        ac, prof, _ = self.acct()
        c, _ = self.game_client(ac)
        c.send({"t": "story_start", "chapter": 2}); self.assertIn("locked", self.expect(c, "error")["msg"])
        c.send({"t": "story_start", "chapter": 99}); self.expect(c, "error")
        c.send({"t": "story_start", "chapter": True}); self.expect(c, "error")
        ch = CHAPTERS[0]
        for attempt in range(8):
            c.send({"t": "story_start", "chapter": 1})
            st = self.expect(c, "start")
            self.assertEqual(st["story"], 1)
            res = self.play_out([c], {c: st})[c]
            r = self.rewards(c)
            time.sleep(0.4)                                   # room teardown
            if res["you_won"]:
                break
            self.assertEqual(r["coins"], 0)
        else:
            self.skipTest("bot lost 8 times in a row (extremely unlikely)")
        self.assertTrue(r["first"]); self.assertEqual(r["chapter"], 1)
        self.assertEqual(r["coins"], economy.story_reward(1, True))
        self.assertEqual(sorted(r["new"]), sorted(ch.rewards))
        prof.refresh()
        self.assertIn(1, prof.cleared); self.assertTrue(prof.unlocked(2))
        for cid in ch.rewards: self.assertGreaterEqual(prof.collection[cid], 1)
        # replay: no cards, small coins
        c.send({"t": "story_start", "chapter": 1}); st = self.expect(c, "start")
        res = self.play_out([c], {c: st})[c]; r2 = self.rewards(c)
        self.assertEqual(r2["new"], []); self.assertFalse(r2["first"])
        self.assertLessEqual(r2["coins"], economy.story_reward(1, False))


class CapTests(ServerHarness):
    CAP = 0

    def test_zero_cap_pays_nothing_for_repeatable_wins(self):
        ac, prof, _ = self.acct()
        for _ in range(6):
            c, _ = self.game_client(ac)
            c.send({"t": "quick_match", "mode": "1v1"}); self.expect(c, "queue"); c.send({"t": "queue_bots"})
            st = self.expect(c, "start")
            res = self.play_out([c], {c: st})[c]
            r = self.rewards(c); self.assertEqual(r["coins"], 0)
            c.close(); time.sleep(0.3)
            if res["you_won"]: break
        prof.refresh(); self.assertEqual(prof.coins, 200)


class RequireAccountsTests(ServerHarness):
    REQUIRE = True

    def test_guest_blocked_account_allowed(self):
        g = self.client("Guest")
        from tests.test_net import deck_ids
        g.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids()})
        self.assertIn("account", self.expect(g, "error")["msg"])
        ac, _, _ = self.acct()
        c, _ = self.game_client(ac)
        c.send({"t": "quick_match", "mode": "1v1"}); self.expect(c, "queue")


class NoAccountsServerTests(unittest.TestCase):
    def test_server_without_store_refuses_account_messages(self):
        srv = ServerThread("127.0.0.1", 0); assert srv.start()
        self.addCleanup(srv.stop)
        ac = AccountClient(f"127.0.0.1:{srv.port}"); self.addCleanup(ac.close)
        with self.assertRaisesRegex(RemoteError, "doesn't have accounts"): ac.authenticate("register", "Tunde", PW)


class ClosedRegistrationTests(unittest.TestCase):
    def test_register_closed(self):
        srv = ServerThread("127.0.0.1", 0, store=AccountStore(), allow_register=False); assert srv.start()
        self.addCleanup(srv.stop)
        ac = AccountClient(f"127.0.0.1:{srv.port}"); self.addCleanup(ac.close)
        with self.assertRaisesRegex(RemoteError, "closed"): ac.authenticate("register", "Tunde", PW)


class ClientErrorTests(unittest.TestCase):
    def test_unreachable_server_is_a_clean_error(self):
        ac = AccountClient("127.0.0.1:1", timeout=1.0)
        with self.assertRaisesRegex(RemoteError, "Could not reach"): ac.authenticate("login", "Tunde", PW)

    def test_parse_server(self):
        self.assertEqual(parse_server("tls://play.example.com"), ("play.example.com", 7777, True))
        self.assertEqual(parse_server("10.0.0.2:9000"), ("10.0.0.2", 9000, False))
        with self.assertRaises(ValueError): parse_server("host:99999")
        with self.assertRaises(ValueError): parse_server("tls://")

    def test_silent_server_times_out_not_hangs(self):
        import socket, threading
        ls = socket.socket(); ls.bind(("127.0.0.1", 0)); ls.listen(1); self.addCleanup(ls.close)
        threading.Thread(target=lambda: ls.accept(), daemon=True).start()
        ac = AccountClient(f"127.0.0.1:{ls.getsockname()[1]}", timeout=0.5); self.addCleanup(ac.close)
        t = time.time()
        with self.assertRaisesRegex(RemoteError, "not responding"): ac.authenticate("login", "Tunde", PW)
        self.assertLess(time.time() - t, 3)


@unittest.skipUnless(shutil.which("openssl"), "openssl not installed")
class TlsTests(unittest.TestCase):
    def test_login_over_tls_and_untrusted_cert_rejected(self):
        import ssl
        d = tempfile.mkdtemp(); self.addCleanup(shutil.rmtree, d, True)
        cert, key = os.path.join(d, "c.pem"), os.path.join(d, "k.pem")
        r = subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-keyout", key, "-out", cert,
                            "-days", "2", "-subj", "/CN=localhost", "-addext", "subjectAltName=DNS:localhost,IP:127.0.0.1"],
                           capture_output=True)
        if r.returncode: self.skipTest("openssl can't make a cert here")
        ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); ctx.load_cert_chain(cert, key)
        srv = ServerThread("127.0.0.1", 0, store=AccountStore(), ssl_context=ctx); assert srv.start()
        self.addCleanup(srv.stop)
        addr = f"tls://localhost:{srv.port}"
        ac = AccountClient(addr, timeout=3); self.addCleanup(ac.close)
        with self.assertRaisesRegex(RemoteError, "Could not reach"):           # self-signed: not trusted by default
            ac.authenticate("register", "Tunde", PW)
        with mock.patch.dict(os.environ, {"NAIJA_CA_FILE": cert}):
            m = ac.authenticate("register", "Tunde", PW)
            self.assertEqual(m["username"], "Tunde")


if __name__ == "__main__":
    unittest.main()


class StandaloneServerProcessTests(unittest.TestCase):
    """The real `python -m naija_animecs.net.server` process: database file, restart persistence, flags."""
    def test_accounts_survive_a_server_restart(self):
        import socket, sys
        d = tempfile.mkdtemp(); self.addCleanup(shutil.rmtree, d, True)
        db = os.path.join(d, "srv.db")
        s = socket.socket(); s.bind(("127.0.0.1", 0)); port = s.getsockname()[1]; s.close()
        root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

        def launch(*extra):
            p = subprocess.Popen([sys.executable, "-m", "naija_animecs.net.server", "--host", "127.0.0.1", "--port", str(port),
                                  "--db", db, *extra], cwd=root, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            self.addCleanup(lambda: (p.terminate(), p.wait(5)))
            for _ in range(100):
                try: socket.create_connection(("127.0.0.1", port), 0.2).close(); return p
                except OSError: time.sleep(0.1)
            self.fail("server didn't start")

        p = launch()
        ac = AccountClient(f"127.0.0.1:{port}", timeout=10); self.addCleanup(ac.close)
        m = ac.authenticate("register", "Tunde", PW)
        RemoteProfile(ac, m["profile"]).buy_pack("street")
        ac.close(); p.terminate(); p.wait(5)
        self.assertEqual(oct(os.stat(db).st_mode & 0o777), "0o600")             # database is private to the owner
        p = launch()
        again = AccountClient(f"127.0.0.1:{port}", timeout=10); self.addCleanup(again.close)
        self.assertEqual(again.authenticate("login", "Tunde", PW)["profile"]["coins"], 100)
        again.close(); p.terminate(); p.wait(5)
        p = launch("--no-register")
        late = AccountClient(f"127.0.0.1:{port}", timeout=10); self.addCleanup(late.close)
        with self.assertRaisesRegex(RemoteError, "closed"): late.authenticate("register", "Another", PW)
        late.authenticate("login", "Tunde", PW)                                    # existing accounts still work
