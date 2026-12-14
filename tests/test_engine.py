import random
import unittest

from naija_animecs import ai
from naija_animecs.cards import Rarity
from naija_animecs.engine import (DECK_SIZE, Game, GameError, Mode, Player,
                                  build_deck, validate_deck)
from naija_animecs.roster import CARDS, by_rarity


def duel(c0, c1, seed=1):
    filler = [CARDS["danfo_drift"]] * 12
    ps = [Player(0, "A", 0, [CARDS[c0]] + filler), Player(1, "B", 1, [CARDS[c1]] + filler)]
    g = Game(ps, seed)
    return g


def force_hand(g, pid, card_id):
    g.players[pid].hand = [CARDS[card_id]]


class RosterTests(unittest.TestCase):
    def test_all_rarities_present(self):
        for r in Rarity:
            self.assertTrue(by_rarity(r), r)

    def test_higher_rarity_has_more_power(self):
        avg = lambda r: sum(c.hp + c.atk * 4 for c in by_rarity(r)) / len(by_rarity(r))
        order = [avg(r) for r in Rarity]
        self.assertEqual(order, sorted(order))

    def test_random_decks_legal(self):
        rng = random.Random(0)
        for _ in range(200):
            d = build_deck(rng)
            validate_deck(d)
            self.assertEqual(len(d), DECK_SIZE)


class RuleTests(unittest.TestCase):
    def test_vibes_and_summon(self):
        g = duel("danfo_drift", "danfo_drift")
        force_hand(g, 0, "lagos_hustler")  # cost 3 > 1 vibe
        with self.assertRaises(GameError):
            g.play_card(0)
        force_hand(g, 0, "danfo_drift")
        f = g.play_card(0)
        self.assertEqual(g.active.vibes, 0)
        with self.assertRaises(GameError):
            g.use_move(f.uid, 0, None)  # summoning sickness

    def test_damage_formula_and_shield(self):
        g = duel("danfo_drift", "danfo_drift")
        force_hand(g, 0, "danfo_drift"); a = g.play_card(0)
        g.end_turn()
        force_hand(g, 1, "danfo_drift"); b = g.play_card(0)
        g.end_turn()
        g.use_move(a.uid, 0, b.uid)  # 3 + 3 - 0
        self.assertEqual(b.hp, 22 - 6)
        b.shield = 4
        g.end_turn(); g.end_turn()
        g.use_move(a.uid, 0, b.uid)
        self.assertEqual((b.shield, b.hp), (0, 16 - 2))

    def test_stun_skips_action(self):
        g = duel("agbero_ace", "danfo_drift")
        g.players[0].max_vibes = 5; g.players[0].vibes = 5
        force_hand(g, 0, "agbero_ace"); a = g.play_card(0)
        g.end_turn()
        force_hand(g, 1, "danfo_drift"); b = g.play_card(0)
        g.end_turn(); g.players[0].vibes = 5
        g.use_move(a.uid, 1, b.uid)   # stun
        g.end_turn(); g.end_turn()
        # b was stunned: acted flagged at start of its turn
        g.end_turn()
        # next B turn: not stunned anymore
        self.assertEqual(b.stun, 0)

    def test_taunt_forces_target(self):
        g = duel("danfo_drift", "danfo_drift")
        g.players[1].max_vibes = 5; g.players[1].vibes = 5
        force_hand(g, 0, "danfo_drift"); a = g.play_card(0); g.end_turn()
        g.players[1].hand = [CARDS["danfo_drift"], CARDS["wrestler_otun"]]
        x = g.play_card(0); t = g.play_card(0)
        t.taunt = 2
        g.end_turn()
        self.assertEqual(g.valid_targets(0, __import__("naija_animecs.cards").cards.Target.ENEMY), [t])

    def test_win_condition(self):
        g = duel("danfo_drift", "danfo_drift")
        g.players[1].deck.clear(); g.players[1].hand.clear()
        force_hand(g, 0, "danfo_drift")
        g.players[1].board.clear()
        g._cleanup()
        self.assertTrue(g.over)
        self.assertEqual(g.winner_team, 0)


class ModeTests(unittest.TestCase):
    def test_team_layout(self):
        g = Game.new(Mode.TEAMS, list("ABCD"), [True] * 4, 3)
        self.assertEqual([p.team for p in g.players], [0, 1, 0, 1])

    def test_bot_games_always_finish(self):
        for mode, n in ((Mode.DUEL, 2), (Mode.TEAMS, 4), (Mode.FFA, 4)):
            for seed in range(60):
                g = Game.new(mode, [f"P{i}" for i in range(n)], [True] * n, seed)
                guard = 0
                while not g.over and guard < 600:
                    ai.take_turn(g); guard += 1
                self.assertTrue(g.over, f"{mode} seed {seed} stalled")


if __name__ == "__main__":
    unittest.main()
