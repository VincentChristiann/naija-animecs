import json
import os
import random
import tempfile
import unittest
from collections import Counter

from naija_animecs import economy as E
from naija_animecs.cards import Rarity
from naija_animecs.engine import Mode
from naija_animecs.roster import CARDS
from naija_animecs.save import MAX_DECKS, START_COINS, SaveData
from naija_animecs.story import CHAPTERS, starter_collection


class PackTests(unittest.TestCase):
    def test_pack_sizes_and_floors(self):
        rng = random.Random(1)
        for key, pack in E.PACKS.items():
            pity = 0
            for _ in range(500):
                cards, pity = E.open_pack(pack, rng, pity)
                self.assertEqual(len(cards), pack.size)
                self.assertTrue(all(c in CARDS for c in cards))
                self.assertTrue(any(CARDS[c].rarity.order >= pack.min_rarity.order for c in cards), key)

    def test_legend_pack_has_no_commons(self):
        rng = random.Random(2)
        for _ in range(300):
            cards, _ = E.open_pack(E.PACKS["legend"], rng)
            self.assertTrue(all(CARDS[c].rarity is not Rarity.COMMON for c in cards))

    def test_pity_guarantees_epic_within_window(self):
        rng = random.Random(3); pity = 0; since = 0; worst = 0
        for _ in range(3000):
            cards, pity = E.open_pack(E.PACKS["street"], rng, pity)
            since += 1
            if any(CARDS[c].rarity.order >= Rarity.EPIC.order for c in cards):
                worst = max(worst, since); since = 0
        self.assertLessEqual(worst, E.PITY_EVERY)

    def test_street_pack_distribution_roughly_matches_odds(self):
        rng = random.Random(4); c = Counter(); pity = 0
        for _ in range(4000):
            cards, pity = E.open_pack(E.PACKS["street"], rng, pity)
            c.update(CARDS[x].rarity for x in cards)
        tot = sum(c.values())
        self.assertAlmostEqual(c[Rarity.COMMON] / tot, 0.59, delta=0.04)
        self.assertGreater(c[Rarity.LEGENDARY], 0)
        self.assertLess(c[Rarity.LEGENDARY] / tot, 0.03)

    def test_deterministic_with_seed(self):
        a = E.open_pack(E.PACKS["street"], random.Random(9), 0)
        b = E.open_pack(E.PACKS["street"], random.Random(9), 0)
        self.assertEqual(a, b)


class DeckRules(unittest.TestCase):
    def test_check_deck(self):
        col = starter_collection()
        ok = [c for c, n in col.items() for _ in range(n)]
        self.assertEqual(E.check_deck(ok, col), [])
        self.assertTrue(any("12" in e for e in E.check_deck(ok[:-1], col)))
        self.assertTrue(any("only own" in e for e in E.check_deck(ok[:-1] + ["wizkid_sun"], col)))
        col2 = dict(col, danfo_drift=5)
        self.assertTrue(any("Max 2" in e for e in E.check_deck(ok[:-1] + ["danfo_drift"] * 3, col2)))

    def test_rarity_limit_enforced(self):
        col = {c: 2 for c in CARDS}
        legends = [c.id for c in CARDS.values() if c.rarity is Rarity.LEGENDARY][:2]
        deck = legends + [c for c in CARDS if CARDS[c].rarity is Rarity.COMMON][:10]
        self.assertTrue(any("Legendary" in e for e in E.check_deck(deck, col)))

    def test_extras_and_sell_value(self):
        col = {"danfo_drift": 5, "wizkid_sun": 3, "suya_sensei": 2}
        ex = E.extras(col)
        self.assertEqual(ex, {"danfo_drift": 3, "wizkid_sun": 1})
        self.assertEqual(E.sell_value(ex), 3 * 5 + 400)


class SaveEconomy(unittest.TestCase):
    def setUp(self):
        self.d = tempfile.TemporaryDirectory(); self.path = os.path.join(self.d.name, "s.json")
        self.s = SaveData(self.path)

    def tearDown(self): self.d.cleanup()

    def test_new_save_defaults(self):
        self.assertEqual(self.s.coins, START_COINS)
        self.assertEqual(len(self.s.decks), 1)
        self.assertEqual(self.s.deck_errors(), [])
        self.assertEqual(len(self.s.active_deck_cards()), 12)

    def test_buy_pack(self):
        self.s.coins = 100
        cards = self.s.buy_pack("street", random.Random(1))
        self.assertEqual(self.s.coins, 0)
        self.assertEqual(sum(self.s.collection.values()), 12 + 5)
        self.assertEqual(len(cards), 5)
        with self.assertRaises(ValueError):
            self.s.buy_pack("street")
        self.assertEqual(SaveData(self.path).coins, 0)      # persisted

    def test_sell_extras_keeps_two(self):
        self.s.collection["danfo_drift"] = 6
        gain = self.s.sell_extras()
        self.assertEqual(gain, 4 * 5)
        self.assertEqual(self.s.collection["danfo_drift"], 2)
        self.assertEqual(self.s.deck_errors(), [])          # active deck unaffected
        self.assertEqual(self.s.sell_extras(), 0)

    def test_story_rewards_pay_coins_once_big_then_small(self):
        _, first = self.s.clear_chapter(CHAPTERS[0])
        _, replay = self.s.clear_chapter(CHAPTERS[0])
        self.assertEqual(first, E.story_reward(1, True)); self.assertEqual(replay, E.STORY_REPLAY)
        self.assertGreater(first, replay)

    def test_deck_slots(self):
        i = self.s.new_deck()
        self.assertEqual(i, 1); self.assertTrue(self.s.deck_errors(1))      # empty deck illegal
        self.s.auto_fill(1); self.assertEqual(self.s.deck_errors(1), [])
        self.s.set_active(1); self.assertEqual(SaveData(self.path).active, 1)
        for _ in range(MAX_DECKS):
            try: self.s.new_deck()
            except ValueError: break
        self.assertEqual(len(self.s.decks), MAX_DECKS)
        self.s.delete_deck(0)
        self.assertTrue(0 <= self.s.active < len(self.s.decks))
        with self.assertRaises(ValueError):
            for _ in range(10): self.s.delete_deck(0)

    def test_invalid_active_deck_returns_none(self):
        self.s.set_deck(0, ["wizkid_sun"] * 2)
        self.assertIsNone(self.s.active_deck_cards())

    def test_v1_save_migrates(self):
        with open(self.path, "w") as f:
            json.dump({"version": 1, "cleared": [1, 2], "collection": {"danfo_drift": 2, "suya_sensei": 2, "owambe_dancer": 2,
                       "jollof_judge": 2, "mama_put": 2, "agbero_ace": 2}, "wins": 2}, f)
        s = SaveData(self.path)
        self.assertEqual(s.cleared, {1, 2}); self.assertEqual(s.coins, START_COINS)
        self.assertEqual(s.deck_errors(), [])

    def test_garbage_deck_data_is_sanitised(self):
        with open(self.path, "w") as f:
            json.dump({"decks": [{"name": "x" * 99, "cards": ["bogus", "danfo_drift"]}], "active": 7, "coins": -50}, f)
        s = SaveData(self.path)
        self.assertEqual(s.decks[0]["cards"], ["danfo_drift"]); self.assertEqual(s.active, 0); self.assertEqual(s.coins, 0)
        self.assertLessEqual(len(s.decks[0]["name"]), 20)

    def test_quick_win_coins(self):
        before = self.s.coins
        self.assertEqual(self.s.record_quick_win("2v2"), E.QUICK_WIN["2v2"])
        self.assertEqual(self.s.coins, before + E.QUICK_WIN["2v2"])


if __name__ == "__main__":
    unittest.main()
