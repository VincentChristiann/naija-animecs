"""Integration tests: a real asyncio server on a random port, real sockets, real engine."""
import json
import socket
import time
import unittest

from naija_animecs import ai
from naija_animecs.engine import GameError, build_deck
from naija_animecs.net.client import NetClient, parse_address
from naija_animecs.net.clientgame import ClientGame
from naija_animecs.net.protocol import MAX_LINE, ProtocolError, clean_name, decode
from naija_animecs.net.server import ServerThread
import random


def deck_ids(seed=0):
    return [c.id for c in build_deck(random.Random(seed))]


class Harness(unittest.TestCase):
    TURN = 60.0
    BOT = 0.0
    RATE = 10_000

    @classmethod
    def setUpClass(cls):
        cls.srv = ServerThread("127.0.0.1", 0, turn_secs=cls.TURN, bot_delay=cls.BOT, max_msgs_per_sec=cls.RATE)
        assert cls.srv.start(), cls.srv.error

    @classmethod
    def tearDownClass(cls):
        cls.srv.stop()

    def client(self, name="P"):
        c = NetClient("127.0.0.1", self.srv.port, name)
        self.addCleanup(c.close)
        self.expect(c, "welcome")
        return c

    def expect(self, c, t, timeout=5.0, **match):
        end = time.time() + timeout
        seen = []
        while time.time() < end:
            for m in c.poll():
                seen.append(m)
                if m["t"] == t and all(m.get(k) == v for k, v in match.items()):
                    return m
            time.sleep(0.01)
        self.fail(f"never got {t} {match}; saw {[m['t'] for m in seen]}")

    def drain(self, c, wait=0.2):
        time.sleep(wait); return c.poll()

    def play_out(self, clients, starts=None):
        """Each client plays with the bot brain against its own ClientGame mirror until 'over'."""
        games = {c: ClientGame() for c in clients}
        seat = {}
        done = set(); res = {}; waiting = set()
        for c, m in (starts or {}).items():
            seat[c] = m["seat"]; games[c].apply(m["view"], m["log"])
        end = time.time() + 60
        while len(done) < len(clients) and time.time() < end:
            for c in clients:
                for m in c.poll():
                    if m["t"] == "start":
                        seat[c] = m["seat"]; games[c].apply(m["view"], m["log"])
                    elif m["t"] in ("state", "over"):
                        waiting.discard(c)
                        games[c].apply(m["view"], m["log"])
                        if m["t"] == "over": done.add(c); res[c] = m
                    elif m["t"] == "error":
                        self.fail(m["msg"])
                if c in done or c not in seat or c in waiting: continue
                g = games[c]
                if g.active.pid == seat[c] and not g.over:
                    c.send(dict(ai.next_action(g), t="action"))
                    waiting.add(c)
            time.sleep(0.002)
        self.assertEqual(len(done), len(clients), "game did not finish")
        return res


class ProtocolUnits(unittest.TestCase):
    def test_decode_rejects_garbage(self):
        for bad in (b"{nope", b"[1,2]", b'{"x":1}', b'{"t":5}'):
            with self.assertRaises(ProtocolError): decode(bad)
        with self.assertRaises(ProtocolError): decode(b"x" * (MAX_LINE + 1))

    def test_name_cleaning(self):
        self.assertEqual(clean_name("  Tunde\x00\n  "), "Tunde")
        self.assertEqual(clean_name("x" * 50), "x" * 16)
        self.assertEqual(clean_name(None), "Player"); self.assertEqual(clean_name("   "), "Player")

    def test_parse_address(self):
        self.assertEqual(parse_address("10.0.0.5:9000"), ("10.0.0.5", 9000))
        self.assertEqual(parse_address("example.com"), ("example.com", 7777))
        self.assertEqual(parse_address(":8000"), ("127.0.0.1", 8000))
        for bad in ("", "a:b", "a:99999"):
            with self.assertRaises(ValueError): parse_address(bad)


class Lobby(Harness):
    def test_create_join_start_with_bots_and_finish(self):
        a, b = self.client("Ada"), self.client("Bayo")
        a.send({"t": "create_room", "mode": "1v1", "deck": deck_ids(1)})
        room = self.expect(a, "room")
        code = room["code"]; self.assertEqual(len(code), 4); self.assertEqual(room["you"], 0)
        b.send({"t": "join_room", "code": code.lower(), "deck": deck_ids(2)})
        self.expect(b, "room"); r2 = self.expect(a, "room", **{})
        a.send({"t": "start"})
        res = self.play_out([a, b])
        winners = {r["winner"] for r in res.values()}
        self.assertEqual(len(winners), 1)
        self.assertEqual(sorted(r["you_won"] for r in res.values()), [False, True])

    def test_start_rules(self):
        a, b = self.client(), self.client()
        a.send({"t": "create_room", "mode": "2v2", "deck": deck_ids()}); code = self.expect(a, "room")["code"]
        b.send({"t": "join_room", "code": code, "deck": deck_ids()}); self.expect(b, "room")
        b.send({"t": "start", "fill_bots": True}); self.expect(b, "error")          # only host
        a.send({"t": "start"}); self.expect(a, "error")                              # not full, no bots
        a.send({"t": "start", "fill_bots": True})
        m = self.expect(a, "start")
        self.assertEqual(len(m["view"]["players"]), 4)
        self.assertEqual(sum(1 for p in m["view"]["players"] if p["ai"]), 2)

    def test_errors(self):
        a = self.client()
        a.send({"t": "join_room", "code": "ZZZZ", "deck": deck_ids()}); self.expect(a, "error")
        a.send({"t": "create_room", "mode": "5v5", "deck": deck_ids()}); self.expect(a, "error")
        a.send({"t": "create_room", "mode": "1v1", "deck": ["wizkid_sun"] * 12}); self.expect(a, "error")   # 12 legendaries
        a.send({"t": "create_room", "mode": "1v1", "deck": deck_ids()[:5]}); self.expect(a, "error")
        a.send({"t": "create_room", "mode": "1v1", "deck": "lol"}); self.expect(a, "error")
        a.send({"t": "wat"}); self.expect(a, "error")

    def test_must_say_hello_and_bad_protocol(self):
        s = socket.create_connection(("127.0.0.1", self.srv.port)); s.settimeout(3)
        s.sendall(b'{"t":"create_room","mode":"1v1","deck":[]}\n')
        self.assertIn(b"hello", s.recv(4096)); s.close()
        s = socket.create_connection(("127.0.0.1", self.srv.port)); s.settimeout(3)
        s.sendall(b'{"t":"hello","v":999,"name":"x"}\n')
        self.assertIn(b"mismatch", s.recv(4096)); s.close()

    def test_garbage_does_not_crash_server(self):
        s = socket.create_connection(("127.0.0.1", self.srv.port)); s.settimeout(3)
        s.sendall(b"not json\n[1]\n\xff\xfe\n"); time.sleep(0.2)
        self.assertIn(b"error", s.recv(4096)); s.close()
        self.client("alive")        # server still serving

    def test_room_full_and_lobby_seat_move_and_leave(self):
        a, b, c = self.client(), self.client(), self.client()
        a.send({"t": "create_room", "mode": "1v1", "deck": deck_ids()}); code = self.expect(a, "room")["code"]
        b.send({"t": "join_room", "code": code, "deck": deck_ids()}); self.expect(b, "room")
        c.send({"t": "join_room", "code": code, "deck": deck_ids()}); self.expect(c, "error")
        b.send({"t": "leave"}); self.expect(b, "left"); self.expect(a, "room")
        a.send({"t": "seat", "i": 1}); m = self.expect(a, "room"); self.assertEqual(m["you"], 1)


class QuickMatch(Harness):
    def test_two_players_pair_and_play(self):
        a, b = self.client(), self.client()
        a.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids(3)}); self.expect(a, "queue")
        b.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids(4)})
        self.play_out([a, b])

    def test_four_player_ffa_and_2v2(self):
        for mode in ("free-for-all", "2v2"):
            cs = [self.client(f"P{i}") for i in range(4)]
            for c in cs: c.send({"t": "quick_match", "mode": mode, "deck": deck_ids()})
            res = self.play_out(cs)
            self.assertEqual(len({r["winner"] for r in res.values()}), 1)

    def test_queue_bots_and_cancel(self):
        a = self.client()
        a.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids()}); self.expect(a, "queue")
        a.send({"t": "cancel_queue"}); self.expect(a, "left")
        a.send({"t": "queue_bots"}); self.expect(a, "error")
        a.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids()}); self.expect(a, "queue")
        a.send({"t": "queue_bots"}); self.expect(a, "start")


class Rules(Harness):
    def _match(self):
        a = self.client(); a.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids()}); self.expect(a, "queue")
        a.send({"t": "queue_bots"}); return a, self.expect(a, "start")

    def test_hidden_information(self):
        a, m = self._match()
        me, foe = m["view"]["players"]
        self.assertIsNotNone(me["hand"]); self.assertEqual(len(me["hand"]), me["hand_n"])
        self.assertIsNone(foe["hand"]); self.assertGreater(foe["hand_n"], 0)
        self.assertNotIn("hand\":[\"", json.dumps(foe))

    def test_cheating_attempts_are_rejected(self):
        a, m = self._match()
        # wait until it's our turn (bots may go first? seat 0 always starts)
        self.assertEqual(m["view"]["active"], 0)
        bad = [{"a": "play", "i": 99}, {"a": "play", "i": -1}, {"a": "play", "i": "0"}, {"a": "play", "i": True},
               {"a": "move", "f": 1, "m": 0, "tg": None}, {"a": "move", "f": 99999, "m": 0}, {"a": "nuke"}, {"a": 5},
               {"a": "move", "f": [1], "m": 0}]
        for act in bad:
            a.send(dict(act, t="action")); self.expect(a, "error")
        # playing a card we can't afford is rejected too
        a.send({"t": "action", "a": "end"})
        self.expect(a, "state", act="end")          # a legal action is still accepted afterwards

    def test_not_your_turn(self):
        a, b = self.client(), self.client()
        a.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids()}); self.expect(a, "queue")
        b.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids()})
        sa, sb = self.expect(a, "start"), self.expect(b, "start")
        loser = b if sa["seat"] == 0 else a
        loser.send({"t": "action", "a": "end"})
        self.assertEqual(self.expect(loser, "error")["msg"], "Not your turn")

    def test_disconnect_midgame_bot_takes_over(self):
        a, b = self.client(), self.client()
        a.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids(1)}); self.expect(a, "queue")
        b.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids(2)})
        sa = self.expect(a, "start"); self.expect(b, "start")
        b.close()
        self.expect(a, "notice")
        res = self.play_out([a], starts={a: sa})         # a can finish alone against the (bot-controlled) seat
        self.assertIn(res[a]["winner"], (0, 1))

    def test_clientgame_mirrors_server_state(self):
        a, m = self._match()
        g = ClientGame(); g.apply(m["view"], m["log"])
        self.assertEqual(g.active.pid, 0)
        self.assertEqual(len(g.players), 2)
        self.assertEqual(len(g.players[0].hand), len(m["view"]["players"][0]["hand"]))
        self.assertTrue(g.log)


class RateLimit(Harness):
    RATE = 5

    def test_flooding_gets_disconnected(self):
        a = self.client()
        for _ in range(50): a.send({"t": "ping"})
        end = time.time() + 3; got_err = False
        while time.time() < end and not got_err:
            got_err = any(m["t"] in ("error", "disconnected") for m in a.poll()); time.sleep(0.02)
        self.assertTrue(got_err)


class Timers(Harness):
    TURN = 0.6
    BOT = 0.0

    def test_timeout_ends_turn_and_afk_becomes_bot(self):
        a = self.client()
        a.send({"t": "quick_match", "mode": "1v1", "deck": deck_ids()}); self.expect(a, "queue")
        a.send({"t": "queue_bots"}); self.expect(a, "start")
        self.expect(a, "state", act="timeout", timeout=5)
        self.expect(a, "left", timeout=10)       # after 3 timeouts the AFK player is replaced


if __name__ == "__main__":
    unittest.main()
