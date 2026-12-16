using System;
using System.Collections.Generic;
using System.Linq;
using Naija.Core;

namespace Naija.Server
{
    public class CardCount { public string id; public int count; }
    public class PowerupLevel { public string id; public int level = 1; }

    /// <summary>One account's game state, held by the server. Field names match the client's SaveData so the JSON loads directly.</summary>
    public class Profile
    {
        public string playerName = "Player";
        public int naira = Jara.Start, gems = 20, trophies, wins, losses;
        public List<CardCount> collection = new();
        public List<string> deck = new();
        public List<PowerupLevel> powerups = new();
        public List<string> equipped = new() { "jollof_boost", "agbada_shield", "wahala_bomb" };
        public int pity, packsOpened;
        public long freePackReadyTicks;
        public bool starterClaimed;

        public int Count(string id) => collection.FirstOrDefault(c => c.id == id)?.count ?? 0;
        public Dictionary<string, int> Owned() => collection.Where(c => c.count > 0).ToDictionary(c => c.id, c => c.count);
        public void AddCard(string id, int n = 1)
        {
            var e = collection.FirstOrDefault(c => c.id == id);
            if (e == null) collection.Add(new CardCount { id = id, count = n }); else e.count += n;
        }
        public int Level(string id) => powerups.FirstOrDefault(p => p.id == id)?.level ?? 1;
        public List<Card> DeckCards() => deck.Where(id => Roster.TryGet(id, out _)).Select(Roster.Get).ToList();
        public string DeckError() => Decks.Validate(DeckCards(), Owned());

        public static Profile Fresh(string name)
        {
            var p = new Profile { playerName = name };
            return p;   // no cards: the Starter Pack is a new account's first action
        }

        /// <summary>Accounts made before the Starter Pack began with every Common and four Rares; if unused, reset them to the new beginning.</summary>
        public void MigrateLegacy()
        {
            if (starterClaimed) return;
            int total = collection.Sum(c => c.count);
            int legacy = Roster.All.Count(c => c.Rarity == Rarity.Common) * 2 + 4;
            if (total == legacy && packsOpened == 0 && wins == 0 && losses == 0) { collection.Clear(); deck.Clear(); }
            else if (total > 0) starterClaimed = true;
        }

        public void TopUpDeck()
        {
            var picks = DeckCards(); var owned = Owned();
            foreach (var c in Roster.All.OrderByDescending(c => (int)c.Rarity).ThenByDescending(c => c.Cost))
            {
                int have = Math.Min(2, owned.TryGetValue(c.Id, out var n) ? n : 0);
                while (picks.Count < Game.DeckSize && picks.Count(p => p.Id == c.Id) < have && picks.Count(p => p.Rarity == c.Rarity) < c.Rarity.DeckLimit()) picks.Add(c);
            }
            deck = picks.Select(c => c.Id).ToList();
        }

        public void AutoDeck()
        {
            var picks = new List<Card>(); var owned = Owned();
            foreach (var c in Roster.All.OrderByDescending(c => (int)c.Rarity).ThenByDescending(c => c.Cost))
            {
                int have = Math.Min(2, owned.TryGetValue(c.Id, out var n) ? n : 0);
                for (int i = 0; i < have && picks.Count < Game.DeckSize; i++)
                {
                    if (picks.Count(p => p.Rarity == c.Rarity) >= c.Rarity.DeckLimit()) break;
                    picks.Add(c);
                }
            }
            deck = picks.Select(c => c.Id).ToList();
        }

        // ---- authoritative operations (each returns an error string or null) ----
        public string BuyPack(string packId, Random rng, out List<string> cards)
        {
            cards = null;
            if (packId == "starter")
            {
                if (starterClaimed) return "You already opened your Starter Pack";
                starterClaimed = true;
                freePackReadyTicks = DateTime.UtcNow.AddHours(Packs.FreePackHours).Ticks;
                var sr = Packs.OpenStarter(rng);
                foreach (var id in sr.Cards) AddCard(id);
                packsOpened++; cards = sr.Cards; TopUpDeck();
                return null;
            }
            bool free = packId == "free";
            var def = free ? Packs.Free : Packs.Shop.FirstOrDefault(p => p.Id == packId);
            if (def == null) return "Unknown pack";
            if (free)
            {
                if (freePackReadyTicks > DateTime.UtcNow.Ticks) return "Free pack is not ready yet";
                freePackReadyTicks = DateTime.UtcNow.AddHours(Packs.FreePackHours).Ticks;
            }
            else
            {
                if (naira < def.Price) return "Not enough Jara";
                naira -= def.Price;
            }
            var res = Packs.Open(def, rng, pity);
            if (def.Pity) pity = res.Pity;
            foreach (var id in res.Cards) AddCard(id);
            packsOpened++; cards = res.Cards; TopUpDeck();
            return null;
        }

        public string BuyCard(string id)
        {
            if (!Roster.TryGet(id, out var c)) return "Unknown card";
            if (Count(id) >= 2) return "You already have the 2 copies a deck can use";
            int price = Market.Price(c);
            if (naira < price) return "Not enough Jara";
            naira -= price; AddCard(id);
            if (starterClaimed) TopUpDeck();
            return null;
        }

        public int SellExtras()
        {
            var extras = Packs.Extras(Owned()); int value = Packs.ExtrasValue(extras);
            foreach (var kv in extras) collection.First(c => c.id == kv.Key).count -= kv.Value;
            naira += value;
            AutoFixDeck();
            return value;
        }

        public string Upgrade(string id)
        {
            if (!Powerups.TryGet(id, out _)) return "Unknown powerup";
            int lvl = Level(id);
            if (lvl >= PowerupDef.MaxLevel) return "Already max level";
            int price = PowerupDef.UpgradeCost(lvl);
            if (naira < price) return "Not enough Jara";
            naira -= price;
            var e = powerups.FirstOrDefault(p => p.id == id);
            if (e == null) powerups.Add(new PowerupLevel { id = id, level = lvl + 1 }); else e.level = lvl + 1;
            return null;
        }

        public string SetDeck(List<string> ids)
        {
            if (ids == null || ids.Count > Game.DeckSize) return "Bad deck";
            var cards = new List<Card>();
            foreach (var id in ids) { if (!Roster.TryGet(id, out var c)) return "Unknown card"; cards.Add(c); }
            // a partial deck may be saved while editing; it must only respect ownership and copy limits
            var owned = Owned();
            foreach (var g in ids.GroupBy(x => x)) if (g.Count() > Math.Min(2, owned.GetValueOrDefault(g.Key))) return "You don't own that many copies";
            foreach (var g in cards.GroupBy(c => c.Rarity)) if (g.Count() > g.Key.DeckLimit()) return "Too many " + g.Key + " cards";
            deck = ids.ToList();
            return null;
        }

        public string SetEquipped(List<string> ids)
        {
            if (ids == null || ids.Count > Game.MaxPowerups || ids.Distinct().Count() != ids.Count) return "Bad loadout";
            if (ids.Any(i => !Powerups.TryGet(i, out _))) return "Unknown powerup";
            equipped = ids.ToList();
            return null;
        }

        void AutoFixDeck() { if (DeckError() != null) AutoDeck(); }

        public List<PowerupSlot> BattleSlots() =>
            equipped.Where(id => Powerups.TryGet(id, out _)).Take(Game.MaxPowerups).Select(id => new PowerupSlot(Powerups.Get(id), Level(id))).ToList();
    }
}
