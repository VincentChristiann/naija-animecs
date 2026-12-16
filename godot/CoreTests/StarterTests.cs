using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Naija.Core;

namespace Naija.Tests
{
    public class StarterTests
    {
        static List<PowerupSlot> Slots() => new[] { "jollof_boost", "agbada_shield", "wahala_bomb" }.Select(id => new PowerupSlot(Powerups.Get(id), 1)).ToList();

        [Test] public void StarterPackIsThreeDistinctCommonOrRareCards()
        {
            var rng = new Random(1); int rares = 0;
            for (int i = 0; i < 5000; i++)
            {
                var r = Packs.OpenStarter(rng).Cards;
                Assert.AreEqual(3, r.Count); Assert.AreEqual(3, r.Distinct().Count());
                foreach (var id in r) { var rar = Roster.Get(id).Rarity; Assert.That(rar == Rarity.Common || rar == Rarity.Rare, id + " is " + rar); if (rar == Rarity.Rare) rares++; }
            }
            Assert.That(rares / 15000.0, Is.InRange(0.20, 0.30));   // about one card in four is Rare
        }

        [Test] public void SmallDecksAreLegalButNotTooSmall()
        {
            var commons = Roster.All.Where(c => c.Rarity == Rarity.Common).Take(3).ToList();
            Assert.IsNull(Decks.Validate(commons));
            Assert.IsNotNull(Decks.Validate(commons.Take(2).ToList()));
            Assert.IsNotNull(Decks.Validate(new List<Card>()));
        }

        [Test] public void NewSaveHasNoCardsUntilTheStarterPack()
        {
            var p = new Naija.Server.Profile();
            Assert.AreEqual(0, p.collection.Count);
            var rng = new Random(2);
            Assert.IsNull(p.BuyPack("starter", rng, out var cards));
            Assert.AreEqual(3, cards.Count); Assert.AreEqual(3, p.deck.Count); Assert.IsNull(p.DeckError());
            Assert.IsNotNull(p.BuyPack("starter", rng, out _), "only once");
            Assert.AreEqual(3, p.collection.Sum(c => c.count));
        }

        [Test] public void LaterPacksTopUpAShortDeck()
        {
            var p = new Naija.Server.Profile(); var rng = new Random(3);
            p.BuyPack("starter", rng, out _);
            p.BuyPack("street", rng, out _);
            Assert.AreEqual(8, p.deck.Count);
            Assert.IsNull(p.DeckError());
        }

        [Test] public void LegacyAccountsResetOnlyWhenUntouched()
        {
            Naija.Server.Profile Old() { var q = new Naija.Server.Profile(); foreach (var c in Roster.All) if (c.Rarity == Rarity.Common) q.AddCard(c.Id, 2); foreach (var id in new[] { "lagos_hustler", "nollywood_diva", "super_eagle", "skit_maker" }) q.AddCard(id); q.AutoDeck(); return q; }
            var fresh = Old(); fresh.MigrateLegacy();
            Assert.AreEqual(0, fresh.collection.Count); Assert.IsFalse(fresh.starterClaimed);
            var played = Old(); played.wins = 3; played.MigrateLegacy();
            Assert.Greater(played.collection.Count, 0); Assert.IsTrue(played.starterClaimed);
        }

        [Test] public void FoeDeckShrinksForSmallDecks()
        {
            Assert.AreEqual(3, Decks.FoeSize(3)); Assert.AreEqual(12, Decks.FoeSize(12)); Assert.AreEqual(6, Decks.FoeSize(6));
            var deck = Roster.All.Where(c => c.Rarity == Rarity.Common).Take(3).ToList();
            var g = Story.Build(Story.Get(1), "You", deck, Slots(), 1);
            Assert.AreEqual(3, g.Players[1].Deck.Count + g.Players[1].Hand.Count + g.Players[1].Board.Count);
        }

        [Test] public void StarterDeckWinRateAgainstEarlyChapters()
        {
            if (Environment.GetEnvironmentVariable("NAIJA_TUNE") != "1") Assert.Ignore("set NAIJA_TUNE=1");
            var rng = new Random(9);
            foreach (var chId in new[] { 1, 2, 3 })
            {
                int wins = 0, N = 300;
                for (int s = 0; s < N; s++)
                {
                    var cards = Packs.OpenStarter(rng).Cards.Select(Roster.Get).ToList();
                    var g = Story.Build(Story.Get(chId), "You", cards, Slots(), 7000 + s);
                    int guard = 0; while (!g.Over && guard++ < 3000) Ai.TakeTurn(g);
                    if (g.Over && g.WinnerTeam == 0) wins++;
                }
                TestContext.Progress.WriteLine($"starter deck vs ch{chId}: {wins * 100 / N}%");
            }
        }
    }
}
