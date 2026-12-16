using System;
using System.Collections.Generic;
using System.Linq;

namespace Naija.Core
{
    /// <summary>Card packs and selling spare copies. Port of naija_animecs/economy.py (same odds, same pity rule).</summary>
    public sealed class PackDef
    {
        public readonly string Id, Name, Blurb;
        public readonly int Price;            // Jara; 0 = free
        public readonly int Size;
        public readonly int[] Weights;        // per Rarity (Common..Legendary)
        public readonly Rarity MinRarity;     // at least one card of this rarity or better
        public readonly bool Pity;

        public PackDef(string id, string name, int price, int size, int[] weights, Rarity min, string blurb, bool pity)
        {
            Id = id; Name = name; Price = price; Size = size; Weights = weights; MinRarity = min; Blurb = blurb; Pity = pity;
        }

        /// <summary>One line of odds for the shop ("Common 60% - Rare 25% ..."), so the player sees what they are buying.</summary>
        public string OddsLine()
        {
            int total = Weights.Sum();
            var parts = new List<string>();
            for (int i = 0; i < Weights.Length; i++)
                if (Weights[i] > 0) parts.Add($"{(Rarity)i} {Weights[i] * 100 / total}%");
            return string.Join("  ", parts);
        }
    }

    /// <summary>The game's own money. (Saved fields are still called "naira" so old saves keep working; players only ever see "Jara".)</summary>
    public static class Jara
    {
        public const string Name = "Jara";
        public const int Start = 400;                 // not enough for any card or pack: win a few battles first
        public const int WinReward = 180, LossReward = 45, ReplayReward = 60;
    }

    /// <summary>Buying a specific card. Price depends on its tier and on how strong that card is among its tier.</summary>
    public static class Market
    {
        static readonly int[] Base = { 600, 2400, 9000, 26000, 70000 };   // Common .. Legendary

        static double Value(Effect e)
        {
            double v = e.Kind switch
            {
                EffectKind.Damage => e.Amount, EffectKind.TrueDamage => e.Amount * 1.3, EffectKind.Drain => e.Amount * 1.3,
                EffectKind.Heal => e.Amount * 0.8, EffectKind.Shield => e.Amount * 0.8,
                EffectKind.BuffAtk => e.Amount * Math.Max(1, e.Duration) * 1.2, EffectKind.Burn => e.Amount * Math.Max(1, e.Duration) * 0.7,
                EffectKind.Stun => 6 * Math.Max(1, e.Duration), EffectKind.Energy => 3 * e.Amount, EffectKind.Draw => 3 * e.Amount,
                EffectKind.Cleanse => 3, EffectKind.Taunt => 1.5 * Math.Max(1, e.Duration), EffectKind.Refresh => 8, _ => 0
            };
            return v * e.Target switch { Target.AllEnemies => 1.7, Target.AllAllies => 1.5, Target.RandomEnemy => 0.9, _ => 1.0 };
        }

        /// <summary>Rough strength score: stats plus what its moves and passive do.</summary>
        public static double Power(Card c)
        {
            double p = c.Hp * 0.35 + c.Atk * 3 + c.Def * 3;
            foreach (var m in c.Moves) p += m.Effects.Sum(Value) / (1 + 0.2 * m.Cooldown);
            if (c.HasPassive) p += 5;
            foreach (var e in (c.OnEnter ?? new Effect[0]).Concat(c.OnTurnStart ?? new Effect[0])) p += Value(e) * 1.2;
            return p;
        }

        /// <summary>Tier price x 0.8 (weakest of the tier) to x 1.4 (strongest), rounded to 50.</summary>
        public static int Price(Card c)
        {
            var tier = Roster.All.Where(x => x.Rarity == c.Rarity).Select(Power).ToList();
            double lo = tier.Min(), hi = tier.Max(), t = hi - lo < 1e-6 ? 0.5 : (Power(c) - lo) / (hi - lo);
            return (int)Math.Round(Base[(int)c.Rarity] * (0.8 + 0.6 * t) / 50.0) * 50;
        }
    }

    public static class Packs
    {
        public const int PityEvery = 10;            // every Nth Street Pack is guaranteed an Epic or better
        public const int SellFloor = 2;             // copies you keep per card; extras above this can be sold
        public const double FreePackHours = 4;

        public static readonly PackDef Street = new PackDef("street", "Street Pack", 900, 5,
            new[] { 60, 25, 10, 4, 1 }, Rarity.Rare, "5 cards. At least 1 Rare or better.", true);
        public static readonly PackDef Legend = new PackDef("legend", "Legend Pack", 3600, 5,
            new[] { 0, 50, 33, 13, 4 }, Rarity.Epic, "5 cards. Rare or better, at least 1 Epic+.", false);
        /// <summary>The free timed pack: street odds, no price, does not advance the Street pity counter.</summary>
        public static readonly PackDef Free = new PackDef("free", "Free Pack", 0, 3,
            new[] { 60, 25, 10, 4, 1 }, Rarity.Common, "3 cards, on the house.", false);

        /// <summary>The one-time beginner pack: 3 different cards, Common and/or Rare only.</summary>
        public static readonly PackDef Starter = new PackDef("starter", "Starter Pack", 0, 3,
            new[] { 75, 25, 0, 0, 0 }, Rarity.Common, "Your first 3 cards. Common and Rare only.", false);

        public static readonly PackDef[] Shop = { Street, Legend };

        /// <summary>Three distinct cards; each is Common (75%) or Rare (25%). No Epic or better, ever.</summary>
        public static Result OpenStarter(Random rng)
        {
            var picked = new List<Card>();
            while (picked.Count < Starter.Size)
            {
                var tier = rng.Next(100) < Starter.Weights[1] ? Rarity.Rare : Rarity.Common;
                var pool = Roster.All.Where(c => c.Rarity == tier && picked.All(p => p.Id != c.Id)).ToList();
                if (pool.Count == 0) continue;
                picked.Add(pool[rng.Next(pool.Count)]);
            }
            return new Result { Cards = picked.OrderBy(c => (int)c.Rarity).ThenBy(c => c.Id, StringComparer.Ordinal).Select(c => c.Id).ToList() };
        }

        public static int SellValue(Rarity r) => r switch
        {
            Rarity.Common => 30, Rarity.Rare => 120, Rarity.Epic => 360, Rarity.Unique => 900, _ => 2400
        };

        static int Pull(Random rng, int[] weights, Rarity? minimum = null)
        {
            var tiers = new List<int>();
            for (int i = 0; i < weights.Length; i++)
                if (weights[i] > 0 && (minimum == null || i >= (int)minimum.Value)) tiers.Add(i);
            int total = tiers.Sum(t => weights[t]);
            int roll = rng.Next(total);
            int tier = tiers[tiers.Count - 1];
            foreach (var t in tiers) { if (roll < weights[t]) { tier = t; break; } roll -= weights[t]; }
            var pool = Roster.All.Where(c => (int)c.Rarity == tier).ToList();
            return Roster.All.ToList().IndexOf(pool[rng.Next(pool.Count)]);
        }

        public sealed class Result
        {
            public List<string> Cards = new List<string>();   // weakest -> best, so the reveal builds
            public int Pity;
        }

        /// <summary>Roll a pack. `pity` is the caller's Street pack counter; the returned Pity is its new value.</summary>
        public static Result Open(PackDef pack, Random rng, int pity = 0)
        {
            var idx = new List<int>();
            for (int i = 0; i < pack.Size; i++) idx.Add(Pull(rng, pack.Weights));
            bool Has(Rarity r) => idx.Any(i => (int)Roster.All[i].Rarity >= (int)r);
            int Weakest() { int best = 0; for (int k = 1; k < idx.Count; k++) if ((int)Roster.All[idx[k]].Rarity < (int)Roster.All[idx[best]].Rarity) best = k; return best; }

            if (!Has(pack.MinRarity)) idx[Weakest()] = Pull(rng, pack.Weights, pack.MinRarity);
            int newPity = pity;
            if (pack.Pity)
            {
                newPity++;
                if (newPity >= PityEvery && !Has(Rarity.Epic)) idx[Weakest()] = Pull(rng, pack.Weights, Rarity.Epic);
                if (Has(Rarity.Epic)) newPity = 0;
            }
            var res = new Result { Pity = newPity };
            res.Cards = idx.Select(i => Roster.All[i])
                           .OrderBy(c => (int)c.Rarity).ThenBy(c => c.Id, StringComparer.Ordinal).Select(c => c.Id).ToList();
            return res;
        }

        /// <summary>Copies beyond what a deck can use (SellFloor per card).</summary>
        public static Dictionary<string, int> Extras(IDictionary<string, int> owned)
        {
            var d = new Dictionary<string, int>();
            foreach (var kv in owned)
                if (kv.Value > SellFloor && Roster.TryGet(kv.Key, out _)) d[kv.Key] = kv.Value - SellFloor;
            return d;
        }

        public static int ExtrasValue(IDictionary<string, int> extras) =>
            extras.Sum(kv => SellValue(Roster.Get(kv.Key).Rarity) * kv.Value);
    }
}
