import json
import os
import tempfile
import unittest

from naija_animecs import ai
from naija_animecs.engine import DECK_SIZE, Mode, validate_deck
from naija_animecs.roster import CARDS
from naija_animecs.save import SaveData
from naija_animecs.story import (CHAPTERS, STARTER, auto_deck, build_game,
                                 starter_collection)


class StoryData(unittest.TestCase):
    def test_starter_is_a_legal_deck(self):
        self.assertEqual(sum(STARTER.values()), DECK_SIZE)
        validate_deck(auto_deck(starter_collection()))

    def test_all_referenced_cards_exist(self):
        for ch in CHAPTERS:
            for f in ch.foes + ([ch.ally] if ch.ally else []):
                for c in f.deck + f.start_board:
                    self.assertIn(c, CARDS, f"ch{ch.id} {f.name}")
            for r in ch.rewards:
                self.assertIn(r, CARDS)
            self.assertTrue(ch.intro and ch.outro)

    def test_modes_have_right_number_of_foes(self):
        for ch in CHAPTERS:
            need = {Mode.DUEL: 1, Mode.TEAMS: 2, Mode.FFA: 3}[ch.mode]
            self.assertEqual(len(ch.foes), need, ch.title)
            self.assertEqual(ch.ally is not None, ch.mode is Mode.TEAMS)

    def test_story_uses_all_three_modes_and_has_bosses(self):
        self.assertEqual({c.mode for c in CHAPTERS}, set(Mode))
        self.assertTrue(any(c.boss for c in CHAPTERS))

    def test_auto_deck_legal_at_every_stage(self):
        col = starter_collection()
        for ch in CHAPTERS:
            validate_deck(auto_deck(col))
            for r in ch.rewards:
                col[r] = col.get(r, 0) + 1
        validate_deck(auto_deck(col))   # final collection incl. legendary
        self.assertIn("wizkid_sun", [c.id for c in auto_deck(col)])

    def test_every_chapter_playable_to_completion(self):
        col = starter_collection()
        for ch in CHAPTERS:
            g = build_game(ch, col, 1)
            g.players[0].is_ai = True
            k = 0
            while not g.over and k < 800:
                ai.take_turn(g); k += 1
            self.assertTrue(g.over, ch.title)
            for r in ch.rewards:
                col[r] = col.get(r, 0) + 1

    def test_boss_modifiers_apply(self):
        ch = next(c for c in CHAPTERS if c.boss and c.foes[0].hp_mult > 1)
        g = build_game(ch, starter_collection(), 3)
        boss = g.players[1]
        self.assertEqual(boss.hp_mult, ch.foes[0].hp_mult)
        # deploy something and check hp scaling
        boss.hand = [CARDS["danfo_drift"]]
        g.current = 1; g.players[1].vibes = 10
        f = g.play_card(0)
        self.assertEqual(f.hp, round(22 * boss.hp_mult))
        self.assertEqual(f.max_hp, f.hp)


class SaveTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.path = os.path.join(self.dir.name, "sub", "save.json")

    def tearDown(self):
        self.dir.cleanup()

    def test_roundtrip_and_unlocks(self):
        s = SaveData(self.path)
        self.assertTrue(s.unlocked(1)); self.assertFalse(s.unlocked(2))
        new, coins = s.clear_chapter(CHAPTERS[0])
        self.assertEqual(new, CHAPTERS[0].rewards)
        self.assertGreater(coins, 0)
        s2 = SaveData(self.path)
        self.assertEqual(s2.cleared, {1}); self.assertTrue(s2.unlocked(2))
        self.assertEqual(s2.collection["lagos_hustler"], 1)
        self.assertEqual(s2.next_chapter, 2)

    def test_replay_does_not_farm_rewards(self):
        s = SaveData(self.path)
        s.clear_chapter(CHAPTERS[0])
        self.assertEqual(s.clear_chapter(CHAPTERS[0])[0], [])
        self.assertEqual(s.collection["lagos_hustler"], 1)

    def test_corrupt_save_falls_back(self):
        os.makedirs(os.path.dirname(self.path))
        with open(self.path, "w") as f:
            f.write("{not json")
        s = SaveData(self.path)
        self.assertEqual(s.collection, starter_collection())

    def test_unknown_cards_in_save_ignored(self):
        os.makedirs(os.path.dirname(self.path))
        with open(self.path, "w") as f:
            json.dump({"cleared": [1], "collection": {"danfo_drift": 12, "bogus": 3}}, f)
        s = SaveData(self.path)
        self.assertNotIn("bogus", s.collection)

    def test_reset(self):
        s = SaveData(self.path); s.clear_chapter(CHAPTERS[0]); s.reset()
        self.assertEqual(SaveData(self.path).cleared, set())


if __name__ == "__main__":
    unittest.main()
