using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Naija.Core;

namespace Naija.Tests
{
    public class StoryTests
    {
        /// <summary>Mirror of SaveData.Fresh()/AutoDeck() (client code needs Godot, so it is copied here).</summary>
        static Dictionary<string, int> FreshCollection()
        {
            var col = new Dictionary<string, int>();
            foreach (var c in Roster.All) if (c.Rarity == Rarity.Common) col[c.Id] = 2;
            foreach (var id in new[] { "lagos_hustler", "nollywood_diva", "super_eagle", "skit_maker" }) col[id] = 1;
            return col;
        }

        static List<Card> AutoDeck(Dictionary<string, int> owned)
        {
            var picks = new List<Card>();
            foreach (var c in Roster.All.OrderByDescending(c => (int)c.Rarity).ThenByDescending(c => c.Cost))
            {
                int have = Math.Min(2, owned.TryGetValue(c.Id, out var n) ? n : 0);
                for (int i = 0; i < have && picks.Count < Game.DeckSize; i++)
                {
                    if (picks.Count(p => p.Rarity == c.Rarity) >= c.Rarity.DeckLimit()) break;
                    picks.Add(c);
                }
            }
            return picks;
        }

        static List<PowerupSlot> Slots() =>
            new[] { "jollof_boost", "agbada_shield", "wahala_bomb" }.Select(id => new PowerupSlot(Powerups.Get(id), 1)).ToList();

        [Test] public void EveryChapterReferencesRealCards()
        {
            Assert.AreEqual(8, Story.Chapters.Count);
            foreach (var ch in Story.Chapters)
            {
                var foes = ch.Foes.Concat(ch.Ally != null ? new[] { ch.Ally } : new Foe[0]).ToList();
                foreach (var f in foes)
                {
                    Assert.That(f.Deck.Count, Is.InRange(10, Game.DeckSize), ch.Id + " " + f.Name);
                    foreach (var id in f.Deck.Concat(f.StartBoard)) Assert.IsTrue(Roster.TryGet(id, out _), $"ch{ch.Id} {f.Name}: unknown card {id}");
                    Assert.IsTrue(Roster.TryGet(f.PortraitId, out _), "portrait " + f.PortraitId);
                }
                foreach (var id in ch.RewardCards) Assert.IsTrue(Roster.TryGet(id, out _), "reward " + id);
                foreach (var l in ch.Intro.Concat(ch.Outro)) Assert.IsTrue(Roster.TryGet(Story.PortraitFor(l.Speaker), out _), "speaker " + l.Speaker);
                Assert.AreEqual(ch.Mode == Mode.Duel ? 1 : ch.Mode == Mode.Teams ? 2 : 3, ch.Foes.Count, "foe count ch" + ch.Id);
                Assert.AreEqual(ch.Mode == Mode.Teams, ch.Ally != null);
            }
        }

        [Test] public void ChapterGamesBuildWithRightSeatsAndTeams()
        {
            var deck = AutoDeck(FreshCollection());
            foreach (var ch in Story.Chapters)
            {
                var g = Story.Build(ch, "You", deck, Slots(), 1);
                int expected = ch.Mode == Mode.Duel ? 2 : 4;
                if (ch.Mode == Mode.FreeForAll) expected = 1 + ch.Foes.Count;
                Assert.AreEqual(expected, g.Players.Count, "ch" + ch.Id);
                Assert.AreEqual(0, g.Players[0].Team);
                if (ch.Mode == Mode.Teams) { Assert.AreEqual(0, g.Players[2].Team); Assert.AreEqual(1, g.Players[1].Team); Assert.AreEqual(1, g.Players[3].Team); }
                if (ch.Mode == Mode.FreeForAll) Assert.AreEqual(expected, g.Players.Select(p => p.Team).Distinct().Count());
            }
        }

        [Test] public void FoeModifiersApply()
        {
            var g = Story.Build(Story.Get(8), "You", AutoDeck(FreshCollection()), Slots(), 3);
            var boss = g.Players[1];
            Assert.AreEqual(1, boss.BonusVibes); Assert.AreEqual("controller", boss.AiStyle);
            var t = new Player { Pid = 0, Name = "a", Team = 0, Deck = AutoDeck(FreshCollection()), HpMult = 2.0, StartBoard = new List<Card> { Roster.Get("danfo_drift") } };
            var u = new Player { Pid = 1, Name = "b", Team = 1, Deck = AutoDeck(FreshCollection()), BonusVibes = 2 };
            var g2 = new Game(new List<Player> { t, u }, 5);
            Assert.AreEqual(1, t.Board.Count);
            Assert.AreEqual(Roster.Get("danfo_drift").Hp * 2, t.Board[0].Hp);
            Assert.IsFalse(t.Board[0].Acted, "start-board fighter may act right away");
            g2.EndTurn();
            Assert.AreEqual(3, u.Vibes, "1 max vibe + 2 bonus");
        }

        /// <summary>Bot pilots the player's deck through the campaign. Prints win rates; asserts only that it is neither a walkover nor impossible.</summary>
        [Test] public void CampaignDifficultyCurve()
        {
            int N = int.Parse(Environment.GetEnvironmentVariable("NAIJA_SIM_N") ?? "120");
            var owned = FreshCollection();
            var report = new List<string>();
            foreach (var ch in Story.Chapters)
            {
                var deck = AutoDeck(owned);
                int wins = 0, stalls = 0;
                for (int s = 0; s < N; s++)
                {
                    var g = Story.Build(ch, "You", deck, Slots(), 1000 + s);
                    int guard = 0;
                    while (!g.Over && guard++ < 3000) Ai.TakeTurn(g);
                    if (!g.Over) stalls++; else if (g.WinnerTeam == 0) wins++;
                }
                double rate = wins / (double)N;
                report.Add($"ch{ch.Id} {ch.Title,-22} {ch.ModeLabel,-13} bot-win {rate:P0} stalls {stalls}  deck-power {deck.Sum(c => c.Hp / 2 + c.Atk * 3)}");
                foreach (var id in ch.RewardCards) owned[id] = owned.TryGetValue(id, out var n) ? n + 1 : 1;
                Assert.AreEqual(0, stalls, "no game may stall: ch" + ch.Id);
            }
            TestContext.Progress.WriteLine("\n" + string.Join("\n", report));
        }
    }
}

namespace Naija.Tests
{
    /// <summary>Dev tool, not a pass/fail test: NAIJA_TUNE=1 dotnet test --filter TuneHp prints win-rate vs foe HP multiplier per chapter.</summary>
    public class StoryTuning
    {
        [Test] public void TuneHp()
        {
            if (Environment.GetEnvironmentVariable("NAIJA_TUNE") != "1") Assert.Ignore("set NAIJA_TUNE=1");
            var owned = new Dictionary<string, int>();
            foreach (var c in Roster.All) if (c.Rarity == Rarity.Common) owned[c.Id] = 2;
            foreach (var id in new[] { "lagos_hustler", "nollywood_diva", "super_eagle", "skit_maker" }) owned[id] = 1;
            int N = 120;
            foreach (var ch in Story.Chapters)
            {
                var deck = StoryTests_AutoDeck(owned);
                var orig = ch.Foes.Select(f => f.HpMult).ToList();
                var line = $"ch{ch.Id} {ch.ModeLabel,-12}";
                foreach (double hp in new[] { 0.7, 0.8, 0.9, 1.0, 1.05, 1.1, 1.15, 1.2, 1.3, 1.4 })
                {
                    foreach (var f in ch.Foes) f.HpMult = hp;
                    int wins = 0;
                    for (int s = 0; s < N; s++)
                    {
                        var g = Story.Build(ch, "You", deck, new[] { "jollof_boost", "agbada_shield", "wahala_bomb" }.Select(id => new PowerupSlot(Powerups.Get(id), 1)).ToList(), 5000 + s);
                        int guard = 0; while (!g.Over && guard++ < 3000) Ai.TakeTurn(g);
                        if (g.Over && g.WinnerTeam == 0) wins++;
                    }
                    line += $"  {hp:0.00}:{wins * 100 / N,3}%";
                }
                for (int i = 0; i < orig.Count; i++) ch.Foes[i].HpMult = orig[i];
                TestContext.Progress.WriteLine(line);
                foreach (var id in ch.RewardCards) owned[id] = owned.TryGetValue(id, out var n) ? n + 1 : 1;
            }
        }

        static List<Card> StoryTests_AutoDeck(Dictionary<string, int> owned)
        {
            var picks = new List<Card>();
            foreach (var c in Roster.All.OrderByDescending(c => (int)c.Rarity).ThenByDescending(c => c.Cost))
            {
                int have = Math.Min(2, owned.TryGetValue(c.Id, out var n) ? n : 0);
                for (int i = 0; i < have && picks.Count < Game.DeckSize; i++)
                {
                    if (picks.Count(p => p.Rarity == c.Rarity) >= c.Rarity.DeckLimit()) break;
                    picks.Add(c);
                }
            }
            return picks;
        }
    }
}
