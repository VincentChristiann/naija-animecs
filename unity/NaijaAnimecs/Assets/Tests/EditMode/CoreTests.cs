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

        [Test]
        public void PacksHonourSizeFloorAndOdds()
        {
            var rng = new Random(11);
            int pity = 0, epics = 0;
            for (int i = 0; i < 400; i++)
            {
                var street = Packs.Open(Packs.Street, rng, pity); pity = street.Pity;
                Assert.AreEqual(5, street.Cards.Count);
                Assert.IsTrue(street.Cards.Any(id => Roster.Get(id).Rarity >= Rarity.Rare), "street pack missing its Rare floor");
                var legend = Packs.Open(Packs.Legend, rng);
                Assert.IsTrue(legend.Cards.Any(id => Roster.Get(id).Rarity >= Rarity.Epic), "legend pack missing its Epic floor");
                Assert.IsTrue(legend.Cards.All(id => Roster.Get(id).Rarity >= Rarity.Rare), "legend pack gave a Common");
                var free = Packs.Open(Packs.Free, rng);
                Assert.AreEqual(3, free.Cards.Count);
                if (street.Cards.Any(id => Roster.Get(id).Rarity >= Rarity.Epic)) epics++;
            }
            Assert.Greater(epics, 20);
        }

        [Test]
        public void StreetPityGuaranteesEpicWithinTenPacks()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                var rng = new Random(seed); int pity = 0, sinceEpic = 0, worst = 0;
                for (int i = 0; i < 60; i++)
                {
                    var r = Packs.Open(Packs.Street, rng, pity); pity = r.Pity;
                    if (r.Cards.Any(id => Roster.Get(id).Rarity >= Rarity.Epic)) sinceEpic = 0; else worst = Math.Max(worst, ++sinceEpic);
                }
                Assert.LessOrEqual(worst, Packs.PityEvery - 1, "seed " + seed);
            }
        }

        [Test]
        public void PackRollsAreDeterministicAndSortedWeakestFirst()
        {
            var a = Packs.Open(Packs.Legend, new Random(5)).Cards;
            var b = Packs.Open(Packs.Legend, new Random(5)).Cards;
            CollectionAssert.AreEqual(a, b);
            for (int i = 1; i < a.Count; i++) Assert.GreaterOrEqual((int)Roster.Get(a[i]).Rarity, (int)Roster.Get(a[i - 1]).Rarity);
        }

        [Test]
        public void ExtrasAndSellValue()
        {
            var owned = new Dictionary<string, int> { { "suya_sensei", 5 }, { "queen_amina", 2 }, { "nollywood_diva", 3 } };
            var extras = Packs.Extras(owned);
            Assert.AreEqual(3, extras["suya_sensei"]);
            Assert.AreEqual(1, extras["nollywood_diva"]);
            Assert.IsFalse(extras.ContainsKey("queen_amina"));
            Assert.AreEqual(3 * Packs.SellValue(Rarity.Common) + 1 * Packs.SellValue(Rarity.Rare), Packs.ExtrasValue(extras));
            StringAssert.Contains("Rare 25%", Packs.Street.OddsLine());
        }
    }
}
