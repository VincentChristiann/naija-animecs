using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Naija.Core;

namespace Naija.Tests
{
    public class CoreTests
    {
        static Game Duel(string a, string b, int seed = 7) =>
            Game.NewDuel("A", "B", Enumerable.Repeat(Roster.Get(a), 12).ToList(),
                         Enumerable.Repeat(Roster.Get(b), 12).ToList(), seed: seed);

        [Test] public void RosterHas28Cards() => Assert.AreEqual(28, Roster.All.Count);

        [Test]
        public void RandomDecksAreLegal()
        {
            var rng = new Random(1);
            for (int i = 0; i < 100; i++) Assert.IsNull(Decks.Validate(Decks.BuildRandom(rng)));
        }

        [Test]
        public void TwelveLegendariesAreRejected() =>
            Assert.IsNotNull(Decks.Validate(Enumerable.Repeat(Roster.Get("wizkid_sun"), 12).ToList()));

        [Test]
        public void DamageUsesMoveAttackAndDefense()
        {
            var g = Duel("agbero_ace", "suya_sensei");
            g.EndTurn(); g.PlayCard(0);      // B deploys suya
            g.EndTurn(); g.PlayCard(0);      // A deploys agbero (2 vibes)
            var ace = g.Players[0].Board[0]; var foe = g.Players[1].Board[0];
            g.EndTurn(); g.EndTurn();
            int before = foe.Hp;
            g.UseMove(ace.Uid, 0, foe.Uid);  // 4 + ATK 4 - DEF 0
            Assert.AreEqual(8, before - foe.Hp);
        }

        [Test]
        public void FighterCannotActTwice()
        {
            var g = Duel("agbero_ace", "suya_sensei");
            g.EndTurn(); g.PlayCard(0); g.EndTurn(); g.PlayCard(0);
            var ace = g.Players[0].Board[0]; var foe = g.Players[1].Board[0];
            g.EndTurn(); g.EndTurn();
            g.UseMove(ace.Uid, 0, foe.Uid);
            Assert.Throws<GameError>(() => g.UseMove(ace.Uid, 0, foe.Uid));
        }

        [Test]
        public void WahalaBombNeedsHypeAndIsSingleUse()
        {
            var deck = Enumerable.Repeat(Roster.Get("suya_sensei"), 12).ToList();
            var g = Game.NewDuel("A", "B", deck, new List<Card>(deck),
                new List<PowerupSlot> { new PowerupSlot(Powerups.Get("wahala_bomb"), 1) }, null, 3);
            Assert.Throws<GameError>(() => g.UsePowerup(0));
            g.Players[0].Hype = 80;
            g.PlayCard(0); g.EndTurn(); g.PlayCard(0); g.EndTurn();
            var enemy = g.Players[1].Board[0]; int hp = enemy.Hp;
            g.UsePowerup(0);
            Assert.AreEqual(6, hp - enemy.Hp);
            Assert.Throws<GameError>(() => g.UsePowerup(0));
        }

        [Test]
        public void BotGamesAlwaysFinish()
        {
            for (int s = 0; s < 60; s++)
            {
                var r = new Random(s);
                var g = Game.NewDuel("A", "B", Decks.BuildRandom(r), Decks.BuildRandom(r), seed: s);
                int guard = 0;
                while (!g.Over && guard++ < 400) Ai.TakeTurn(g);
                Assert.IsTrue(g.Over, "game " + s + " stalled");
            }
        }
    }
}
