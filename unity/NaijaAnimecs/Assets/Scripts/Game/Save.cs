using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Naija.Core;

namespace Naija.Client
{
    [Serializable] public class CardCount { public string id; public int count; }
    [Serializable] public class PowerupLevel { public string id; public int level = 1; }

    /// <summary>Player profile, stored as JSON in persistentDataPath. Offline-only for now (server accounts come later).</summary>
    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public string playerName = "Tunde";
        public int naira = 300, gems = 20, trophies = 0, wins = 0, losses = 0;
        public List<CardCount> collection = new List<CardCount>();
        public List<string> deck = new List<string>();
        public List<PowerupLevel> powerups = new List<PowerupLevel>();
        public List<string> equipped = new List<string> { "jollof_boost", "agbada_shield", "wahala_bomb" };
        public int pity;                 // Street pack pity counter
        public long freePackReadyTicks;  // UTC ticks when the next free pack is available (0 = available now)
        public int packsOpened;
        public bool seenShop;            // clears the red pip on the Shop tab

        // ---- collection ----
        public int Count(string cardId) => collection.FirstOrDefault(c => c.id == cardId)?.count ?? 0;

        public Dictionary<string, int> Owned() => collection.Where(c => c.count > 0).ToDictionary(c => c.id, c => c.count);

        public void AddCard(string id, int n = 1)
        {
            var e = collection.FirstOrDefault(c => c.id == id);
            if (e == null) collection.Add(new CardCount { id = id, count = n }); else e.count += n;
        }

        public List<Card> DeckCards() => deck.Where(id => Roster.TryGet(id, out _)).Select(Roster.Get).ToList();

        // ---- powerups ----
        public int PowerupLvl(string id) => powerups.FirstOrDefault(p => p.id == id)?.level ?? 1;

        public void SetPowerupLvl(string id, int lvl)
        {
            var e = powerups.FirstOrDefault(p => p.id == id);
            if (e == null) powerups.Add(new PowerupLevel { id = id, level = lvl }); else e.level = lvl;
        }

        public List<PowerupSlot> BattleSlots() =>
            equipped.Where(id => Powerups.TryGet(id, out _)).Take(Game.MaxPowerups)
                    .Select(id => new PowerupSlot(Powerups.Get(id), PowerupLvl(id))).ToList();

        // ---- shop ----
        public double FreePackSecondsLeft()
        {
            if (freePackReadyTicks <= 0) return 0;
            return Math.Max(0, (new DateTime(freePackReadyTicks, DateTimeKind.Utc) - DateTime.UtcNow).TotalSeconds);
        }

        public bool FreePackReady => FreePackSecondsLeft() <= 0;
        public void StartFreePackTimer() => freePackReadyTicks = DateTime.UtcNow.AddHours(Packs.FreePackHours).Ticks;

        public int SellExtras()
        {
            var extras = Packs.Extras(Owned());
            int value = Packs.ExtrasValue(extras);
            foreach (var kv in extras) { var e = collection.First(c => c.id == kv.Key); e.count -= kv.Value; }
            naira += value;
            return value;
        }

        // ---- defaults ----
        public static SaveData Fresh()
        {
            var s = new SaveData();
            foreach (var c in Roster.All)
            {
                if (c.Rarity == Rarity.Common) s.AddCard(c.Id, 2);
            }
            foreach (var id in new[] { "lagos_hustler", "nollywood_diva", "super_eagle", "skit_maker" }) s.AddCard(id, 1);
            s.AutoDeck();
            return s;
        }

        /// <summary>Best legal deck from what you own (rarest first, max 2 copies, rarity caps).</summary>
        public void AutoDeck()
        {
            var picks = new List<Card>();
            var owned = Owned();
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

        // ---- persistence ----
        static string PathFile => Path.Combine(Application.persistentDataPath, "naija_save.json");

        public static SaveData Load()
        {
            try
            {
                if (File.Exists(PathFile))
                {
                    var s = JsonUtility.FromJson<SaveData>(File.ReadAllText(PathFile));
                    if (s != null && s.collection != null && s.collection.Count > 0)
                    {
                        if (Decks.Validate(s.DeckCards(), s.Owned()) != null) s.AutoDeck();
                        return s;
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("Save unreadable, starting fresh: " + e.Message); }
            return Fresh();
        }

        public void Write()
        {
            try
            {
                var tmp = PathFile + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(this));
                if (File.Exists(PathFile)) File.Delete(PathFile);
                File.Move(tmp, PathFile);
            }
            catch (Exception e) { Debug.LogWarning("Could not save: " + e.Message); }
        }
    }
}
