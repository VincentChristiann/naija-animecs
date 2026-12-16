using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Naija.Core;

namespace Naija.Client
{
    public class CardCount { public string id; public int count; }
    public class PowerupLevel { public string id; public int level = 1; }

    /// <summary>Player profile, stored as JSON in user://. Offline-only for now (server accounts come later).</summary>
    public class SaveData
    {
        public int version = 1;
        public string playerName = "Tunde";
        public int naira = Jara.Start, gems = 20, trophies = 0, wins = 0, losses = 0;
        public List<CardCount> collection = new();
        public List<string> deck = new();
        public List<PowerupLevel> powerups = new();
        public List<string> equipped = new() { "jollof_boost", "agbada_shield", "wahala_bomb" };
        public int pity;
        public long freePackReadyTicks;
        public int packsOpened;
        public bool seenShop;
        public List<int> storyDone = new();     // cleared chapter ids
        public float musicVol = 0.7f, sfxVol = 0.9f;
        public string serverAddr = "127.0.0.1:7777", authToken, authUser;   // online login (kept in the local save only)
        [System.Text.Json.Serialization.JsonIgnore] public Action OnWrite;   // set on the online profile: pushes decks to the server instead of writing a file
        public bool muted, seenTutorial;
        public bool starterClaimed;             // the one-time Starter Pack (3 Common/Rare cards)

        // ---- collection ----
        public int Count(string id) => collection.FirstOrDefault(c => c.id == id)?.count ?? 0;
        public Dictionary<string, int> Owned() => collection.Where(c => c.count > 0).ToDictionary(c => c.id, c => c.count);
        public void AddCard(string id, int n = 1)
        {
            var e = collection.FirstOrDefault(c => c.id == id);
            if (e == null) collection.Add(new CardCount { id = id, count = n }); else e.count += n;
        }
        /// <summary>Why you can't battle yet, or null. A brand-new player is told to open the Starter Pack first.</summary>
        public string DeckProblem() => !starterClaimed && collection.Count == 0 ? "Open your Starter Pack first!" : Decks.Validate(DeckCards(), Owned());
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

        // ---- story ----
        public bool StoryCleared(int id) => storyDone.Contains(id);
        public bool StoryUnlocked(int id) => id <= 1 || storyDone.Contains(id - 1);
        public int StoryNextId => Story.Chapters.FirstOrDefault(c => !storyDone.Contains(c.Id))?.Id ?? 0;

        public class StoryReward { public int naira, gems; public List<string> cards = new(); public bool first; }

        /// <summary>Applies a chapter win: first clear pays the full reward and unlocks cards; replays pay a small fee.</summary>
        public StoryReward ClaimStory(Chapter ch)
        {
            var r = new StoryReward { first = !StoryCleared(ch.Id) };
            if (r.first)
            {
                r.naira = ch.RewardNaira; r.gems = ch.RewardGems; r.cards.AddRange(ch.RewardCards);
                storyDone.Add(ch.Id);
                foreach (var id in ch.RewardCards) AddCard(id);
                if (starterClaimed) TopUpDeck();
                gems += r.gems;
            }
            else r.naira = Jara.ReplayReward;
            naira += r.naira;
            return r;
        }

        /// <summary>Buy one copy of a specific card at the market price. Returns an error or null.</summary>
        public string BuyCard(Card c)
        {
            if (Count(c.Id) >= 2) return "You already have the 2 copies a deck can use";
            int price = Market.Price(c);
            if (naira < price) return $"Not enough Jara ({price:N0} needed)";
            naira -= price; AddCard(c.Id); 
            if (starterClaimed) TopUpDeck();
            return null;
        }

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
            return new SaveData { version = 2 };   // no cards: the Starter Pack is the first thing a new player opens
        }

        /// <summary>Old saves began with every Common plus four Rares. If nothing has been played or bought, reset to the new beginning; otherwise keep the cards.</summary>
        public void MigrateLegacy()
        {
            if (starterClaimed) return;
            int total = collection.Sum(c => c.count);
            int legacy = Roster.All.Count(c => c.Rarity == Rarity.Common) * 2 + 4;
            if (total == legacy && packsOpened == 0 && wins == 0 && losses == 0 && storyDone.Count == 0) { collection.Clear(); deck.Clear(); }
            else if (total > 0) starterClaimed = true;
            version = 2;
        }

        /// <summary>Beginner-friendly: while the deck has room, newly won cards go straight into it (rarest first, 2 copies, rarity caps).</summary>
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
        static readonly JsonSerializerOptions Opt = new() { IncludeFields = true, WriteIndented = false };
        public static string PathFile = "user://naija_save.json";
        static string Real => ProjectSettings.GlobalizePath(PathFile);

        public static SaveData Load()
        {
            try
            {
                if (File.Exists(Real))
                {
                    var s = JsonSerializer.Deserialize<SaveData>(File.ReadAllText(Real), Opt);
                    if (s != null && s.collection != null)
                    {
                        s.MigrateLegacy();
                        if (s.collection.Count > 0 && Decks.Validate(s.DeckCards(), s.Owned()) != null) s.AutoDeck();
                        return s;
                    }
                }
            }
            catch (Exception e) { GD.PushWarning("Save unreadable, starting fresh: " + e.Message); }
            return Fresh();
        }

        public void Write()
        {
            if (OnWrite != null) { OnWrite(); return; }
            try
            {
                var tmp = Real + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opt));
                if (File.Exists(Real)) File.Delete(Real);
                File.Move(tmp, Real);
            }
            catch (Exception e) { GD.PushWarning("Could not save: " + e.Message); }
        }
    }
}
