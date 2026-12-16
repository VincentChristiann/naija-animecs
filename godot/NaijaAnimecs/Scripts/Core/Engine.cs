using System;
using System.Collections.Generic;
using System.Linq;

namespace Naija.Core
{
    /// <summary>
    /// Rules engine. Pure logic (no UnityEngine): a port of naija_animecs/engine.py plus the powerup/Hype layer.
    /// Turn: +1 max Vibes (cap 10), refill, draw 1, burn ticks, cooldowns tick, passives fire; then deploy cards and
    /// use one move per fighter; end turn. Hype Fatigue after round 14.
    /// </summary>
    public class GameError : Exception { public GameError(string m) : base(m) { } }

    public enum Mode { Duel, Teams, FreeForAll }

    public sealed class Buff { public int Amount, Turns; }

    public sealed class Fighter
    {
        public int Uid;
        public Card Card;
        public int Owner;
        public int Hp, MaxHpOverride;
        public int Shield, StunTurns, BurnDmg, BurnTurns, Taunt;
        public bool Acted;
        public readonly List<Buff> Buffs = new List<Buff>();
        public readonly Dictionary<int, int> Cooldowns = new Dictionary<int, int>();

        public string Name => Card.Name;
        public int MaxHp => MaxHpOverride != 0 ? MaxHpOverride : Card.Hp;
        public int Atk => Card.Atk + Buffs.Sum(b => b.Amount);
        public int Def => Card.Def;
        public bool Alive => Hp > 0;
        public int Cooldown(int moveIdx) => Cooldowns.TryGetValue(moveIdx, out var c) ? c : 0;
    }

    public sealed class Player
    {
        public int Pid;
        public string Name;
        public int Team;
        public List<Card> Deck;
        public readonly List<Card> Hand = new List<Card>();
        public readonly List<Fighter> Board = new List<Fighter>();
        public int Vibes, MaxVibes;
        public bool IsAi, Eliminated;
        // Story-foe modifiers (defaults leave normal play untouched).
        public double HpMult = 1.0;                        // multiplies HP of every fighter this player deploys
        public int BonusVibes;                             // extra Vibes each turn on top of MaxVibes
        public List<Card> StartBoard = new List<Card>();   // fighters already on the field at game start
        public string AiStyle = "balanced";                // balanced | aggressive | controller | defender
        public int Hype;                                   // 0..Game.MaxHype
        public readonly List<PowerupSlot> Powerups = new List<PowerupSlot>();
        public bool OutOfCards => Board.Count == 0 && Hand.Count == 0 && Deck.Count == 0;
    }

    public enum EventKind { Damage, Heal, Shield, Deploy, KnockOut, Powerup, Move }

    public struct GameEvent
    {
        public EventKind Kind; public int Uid; public int Amount; public string Label;
    }

    public sealed class Game
    {
        public const int BoardSize = 3, MaxVibes = 10, HandLimit = 6, DeckSize = 12, MinDeck = 3, StartHand = 4;
        public const int FatigueAfterRound = 14, MaxHype = 100, MaxPowerups = 3;
        public const int HypePerMove = 10, HypePerDeploy = 6, HypePerHit = 4;

        public readonly Random Rng;
        public readonly List<Player> Players;
        public int Current, TurnNo;
        public int WinnerTeam = int.MinValue;
        public readonly List<string> Log = new List<string>();
        public readonly List<GameEvent> Events = new List<GameEvent>();
        int uid;

        public Game(List<Player> players, int? seed = null)
        {
            if (players.Count < 2) throw new ArgumentException("need at least 2 players");
            Rng = seed.HasValue ? new Random(seed.Value) : new Random();
            Players = players;
            foreach (var p in Players)
            {
                p.Deck = new List<Card>(p.Deck);
                Shuffle(p.Deck);
                for (int i = 0; i < StartHand; i++) Draw(p);
                foreach (var card in p.StartBoard.Take(BoardSize))
                {
                    var f = Deploy(p, card); f.Acted = false;
                    Say($"{p.Name} starts with {card.Name} on the field!");
                }
            }
            StartTurn();
        }

        /// <summary>Rebuilds a game from a server snapshot (online play). Nothing is dealt or shuffled.</summary>
        public static Game FromState(List<Player> players, int current, int turnNo, int winnerTeam) => new Game(players, current, turnNo, winnerTeam);
        Game(List<Player> players, int current, int turnNo, int winnerTeam)
        { Rng = new Random(); Players = players; Current = current; TurnNo = turnNo; WinnerTeam = winnerTeam; }

        public static Game NewDuel(string you, string foe, List<Card> yourDeck, List<Card> foeDeck,
                                   List<PowerupSlot> yourPowerups = null, List<PowerupSlot> foePowerups = null,
                                   int? seed = null)
        {
            var a = new Player { Pid = 0, Name = you, Team = 0, Deck = yourDeck };
            var b = new Player { Pid = 1, Name = foe, Team = 1, Deck = foeDeck, IsAi = true };
            if (yourPowerups != null) a.Powerups.AddRange(yourPowerups);
            if (foePowerups != null) b.Powerups.AddRange(foePowerups);
            return new Game(new List<Player> { a, b }, seed);
        }

        // ---------- queries ----------
        public Player Active => Players[Current];
        public bool Over => WinnerTeam != int.MinValue;

        public IEnumerable<Fighter> EnemiesOf(int pid)
        {
            int team = Players[pid].Team;
            return Players.Where(p => p.Team != team && !p.Eliminated).SelectMany(p => p.Board);
        }

        public IEnumerable<Fighter> AlliesOf(int pid)
        {
            int team = Players[pid].Team;
            return Players.Where(p => p.Team == team && !p.Eliminated).SelectMany(p => p.Board);
        }

        public List<Fighter> ValidTargets(int pid, Target t)
        {
            if (t == Target.Enemy)
            {
                var foes = EnemiesOf(pid).ToList();
                var taunters = foes.Where(f => f.Taunt > 0).ToList();
                return taunters.Count > 0 ? taunters : foes;
            }
            if (t == Target.Ally) return AlliesOf(pid).ToList();
            return new List<Fighter>();
        }

        public Fighter Find(int fighterUid) =>
            Players.SelectMany(p => p.Board).FirstOrDefault(f => f.Uid == fighterUid);

        public bool CanUse(Fighter f, int idx)
        {
            var p = Players[f.Owner];
            var m = f.Card.Moves[idx];
            return !Over && p == Active && !f.Acted && f.StunTurns <= 0 && f.Cooldown(idx) <= 0 && p.Vibes >= m.Cost;
        }

        public bool CanPlay(int handIdx)
        {
            var p = Active;
            return !Over && handIdx >= 0 && handIdx < p.Hand.Count && p.Board.Count < BoardSize &&
                   p.Vibes >= p.Hand[handIdx].Cost;
        }

        public bool CanUsePowerup(int slot)
        {
            var p = Active;
            if (Over || slot < 0 || slot >= p.Powerups.Count) return false;
            var s = p.Powerups[slot];
            return !s.Used && p.Hype >= s.Def.HypeCost;
        }

        // ---------- actions ----------
        public Fighter PlayCard(int handIdx)
        {
            EnsureLive();
            var p = Active;
            if (handIdx < 0 || handIdx >= p.Hand.Count) throw new GameError("No such card in hand");
            var card = p.Hand[handIdx];
            if (p.Board.Count >= BoardSize) throw new GameError("Your board is full");
            if (p.Vibes < card.Cost) throw new GameError($"Need {card.Cost} Vibes, you have {p.Vibes}");
            p.Vibes -= card.Cost;
            p.Hand.RemoveAt(handIdx);
            var f = Deploy(p, card);
            Say($"{p.Name} deploys {card.Name} ({card.Rarity})!");
            Events.Add(new GameEvent { Kind = EventKind.Deploy, Uid = f.Uid });
            AddHype(p, HypePerDeploy);
            foreach (var e in card.OnEnter) Apply(p, f, e, null, $"{card.Name}'s {card.PassiveName}");
            return f;
        }

        Fighter Deploy(Player p, Card card)
        {
            int hp = Math.Max(1, (int)Math.Round(card.Hp * p.HpMult));
            var f = new Fighter { Uid = ++uid, Card = card, Owner = p.Pid, Hp = hp, MaxHpOverride = hp };
            f.Acted = true; // summoning sickness
            p.Board.Add(f);
            return f;
        }

        public void UseMove(int fighterUid, int moveIdx, int? targetUid = null)
        {
            EnsureLive();
            var f = Find(fighterUid);
            if (f == null || f.Owner != Current) throw new GameError("Not your fighter");
            if (moveIdx < 0 || moveIdx >= f.Card.Moves.Length) throw new GameError("No such move");
            var m = f.Card.Moves[moveIdx];
            if (f.Acted) throw new GameError($"{f.Name} already acted");
            if (f.StunTurns > 0) throw new GameError($"{f.Name} is stunned");
            if (f.Cooldown(moveIdx) > 0) throw new GameError($"{m.Name} is on cooldown ({f.Cooldown(moveIdx)})");
            var p = Active;
            if (p.Vibes < m.Cost) throw new GameError($"Need {m.Cost} Vibes");
            Fighter chosen = null;
            if (m.NeedsChoice)
            {
                var kinds = m.Effects.Where(e => e.Target == Target.Enemy || e.Target == Target.Ally)
                                     .Select(e => e.Target).Distinct().ToList();
                if (kinds.Count > 1) throw new GameError("Move has ambiguous targets");
                var legal = ValidTargets(p.Pid, kinds[0]);
                chosen = targetUid.HasValue ? Find(targetUid.Value) : null;
                if (chosen == null || !legal.Contains(chosen)) throw new GameError("Illegal target");
            }
            p.Vibes -= m.Cost;
            f.Cooldowns[moveIdx] = m.Cooldown;
            f.Acted = true;
            Say($"{f.Name} uses {m.Name}!");
            Events.Add(new GameEvent { Kind = EventKind.Move, Uid = f.Uid, Amount = chosen?.Uid ?? -1, Label = m.Name });
            AddHype(p, HypePerMove);
            foreach (var e in m.Effects) Apply(p, f, e, chosen, m.Name);
            Cleanup();
        }

        public void UsePowerup(int slot, int? targetUid = null)
        {
            EnsureLive();
            var p = Active;
            if (slot < 0 || slot >= p.Powerups.Count) throw new GameError("No such powerup");
            var s = p.Powerups[slot];
            if (s.Used) throw new GameError($"{s.Def.Name} already used");
            if (p.Hype < s.Def.HypeCost) throw new GameError($"Need {s.Def.HypeCost} Hype");
            Fighter chosen = null;
            if (s.Def.NeedsAllyTarget)
            {
                chosen = targetUid.HasValue ? Find(targetUid.Value) : null;
                if (chosen == null || chosen.Owner != p.Pid || !chosen.Acted || chosen.StunTurns > 0)
                    throw new GameError("Pick one of your fighters that has already acted");
            }
            p.Hype -= s.Def.HypeCost;
            s.Used = true;
            Say($"{p.Name} unleashes {s.Def.Name}!");
            Events.Add(new GameEvent { Kind = EventKind.Powerup, Uid = p.Pid, Label = s.Def.Name });
            foreach (var e in s.Def.EffectsAt(s.Level)) Apply(p, null, e, chosen, s.Def.Name);
            Cleanup();
        }

        public void EndTurn()
        {
            EnsureLive();
            Advance();
        }

        // ---------- internals ----------
        void EnsureLive() { if (Over) throw new GameError("Game is over"); }
        void Say(string s) => Log.Add(s);
        void Shuffle<T>(IList<T> l)
        {
            for (int i = l.Count - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                (l[i], l[j]) = (l[j], l[i]);
            }
        }

        void Draw(Player p, int n = 1)
        {
            for (int i = 0; i < n; i++)
            {
                if (p.Deck.Count > 0 && p.Hand.Count < HandLimit)
                {
                    p.Hand.Add(p.Deck[p.Deck.Count - 1]);
                    p.Deck.RemoveAt(p.Deck.Count - 1);
                }
            }
        }

        static void AddHype(Player p, int n) => p.Hype = Math.Min(MaxHype, p.Hype + n);

        void StartTurn()
        {
            var p = Active;
            TurnNo++;
            p.MaxVibes = Math.Min(MaxVibes, p.MaxVibes + 1);
            p.Vibes = Math.Min(MaxVibes, p.MaxVibes + p.BonusVibes);
            Draw(p);
            Say($"--- Turn {TurnNo}: {p.Name} ({p.Vibes} Vibes) ---");
            int rnd = (TurnNo - 1) / Players.Count + 1;
            int fatigue = Math.Max(0, rnd - FatigueAfterRound);
            if (fatigue > 0 && p.Board.Count > 0) Say($"  Hype Fatigue! Fighters take {fatigue} true damage.");
            foreach (var f in p.Board.ToList())
            {
                f.Acted = false;
                if (fatigue > 0) Hit(f, fatigue, "Hype Fatigue", true);
                foreach (var k in f.Cooldowns.Keys.ToList()) f.Cooldowns[k] = Math.Max(0, f.Cooldowns[k] - 1);
                foreach (var b in f.Buffs) b.Turns--;
                f.Buffs.RemoveAll(b => b.Turns <= 0);
                f.Taunt = Math.Max(0, f.Taunt - 1);
                if (f.BurnTurns > 0)
                {
                    f.BurnTurns--;
                    Hit(f, f.BurnDmg, $"burn on {f.Name}", true);
                }
                if (f.Alive) foreach (var e in f.Card.OnTurnStart) Apply(p, f, e, null, $"{f.Name}'s {f.Card.PassiveName}");
                if (f.StunTurns > 0) { f.Acted = true; f.StunTurns--; }
            }
            Cleanup();
        }

        void Advance()
        {
            int n = Players.Count;
            for (int i = 0; i < n; i++)
            {
                Current = (Current + 1) % n;
                if (!Players[Current].Eliminated) break;
            }
            if (!Over) StartTurn();
        }

        void Apply(Player owner, Fighter src, Effect e, Fighter chosen, string label)
        {
            foreach (var t in Resolve(owner, src, e.Target, chosen))
            {
                switch (e.Kind)
                {
                    case EffectKind.Damage:
                        Hit(t, Math.Max(1, e.Amount + (src?.Atk ?? 0) - t.Def), label); break;
                    case EffectKind.TrueDamage:
                        Hit(t, e.Amount, label, true); break;
                    case EffectKind.Drain:
                    {
                        int dealt = Hit(t, Math.Max(1, e.Amount + (src?.Atk ?? 0) - t.Def), label);
                        if (src != null) HealFighter(src, dealt);
                        break;
                    }
                    case EffectKind.Heal: HealFighter(t, e.Amount); break;
                    case EffectKind.Shield:
                        t.Shield += e.Amount;
                        Say($"  {t.Name} gains {e.Amount} shield");
                        Events.Add(new GameEvent { Kind = EventKind.Shield, Uid = t.Uid, Amount = e.Amount });
                        break;
                    case EffectKind.BuffAtk:
                        t.Buffs.Add(new Buff { Amount = e.Amount, Turns = e.Duration });
                        Say($"  {t.Name} +{e.Amount} ATK for {e.Duration} turns"); break;
                    case EffectKind.Burn:
                        t.BurnDmg = e.Amount; t.BurnTurns = Math.Max(t.BurnTurns, e.Duration);
                        Say($"  {t.Name} is burning ({e.Amount} x {e.Duration})"); break;
                    case EffectKind.Stun:
                        t.StunTurns = Math.Max(t.StunTurns, e.Duration);
                        Say($"  {t.Name} is stunned for {e.Duration}"); break;
                    case EffectKind.Taunt:
                        t.Taunt = e.Duration; Say($"  {t.Name} taunts the enemy"); break;
                    case EffectKind.Cleanse:
                        t.BurnTurns = 0; t.StunTurns = 0; Say($"  {t.Name} is cleansed"); break;
                    case EffectKind.Refresh:
                        t.Acted = false; Say($"  {t.Name} is ready to act again!"); break;
                    case EffectKind.Energy:
                        owner.Vibes = Math.Min(MaxVibes, owner.Vibes + e.Amount);
                        Say($"  {owner.Name} gains {e.Amount} Vibes"); break;
                    case EffectKind.Draw:
                        Draw(owner, e.Amount); Say($"  {owner.Name} draws {e.Amount}"); break;
                }
            }
            // Self-targeted player effects (Energy/Draw) resolve once via Resolve()'s single source target.
        }

        List<Fighter> Resolve(Player owner, Fighter src, Target tgt, Fighter chosen)
        {
            switch (tgt)
            {
                case Target.Self:
                    // Powerups have no source fighter; a placeholder keeps player-level effects (energy/draw) firing once.
                    return new List<Fighter> { src ?? PlaceholderFor(owner) };
                case Target.Enemy:
                case Target.Ally:
                    return chosen != null && chosen.Alive ? new List<Fighter> { chosen } : new List<Fighter>();
                case Target.AllEnemies: return EnemiesOf(owner.Pid).ToList();
                case Target.AllAllies: return AlliesOf(owner.Pid).ToList();
                case Target.RandomEnemy:
                {
                    var foes = EnemiesOf(owner.Pid).Where(f => f.Alive).ToList();
                    return foes.Count > 0 ? new List<Fighter> { foes[Rng.Next(foes.Count)] } : new List<Fighter>();
                }
            }
            return new List<Fighter>();
        }

        Fighter PlaceholderFor(Player owner) => new Fighter { Uid = -1, Owner = owner.Pid, Card = null };

        int Hit(Fighter t, int amount, string label, bool trueDmg = false)
        {
            int absorbed = 0;
            if (!trueDmg && t.Shield > 0) { absorbed = Math.Min(t.Shield, amount); t.Shield -= absorbed; }
            int dmg = trueDmg ? amount : amount - absorbed;
            t.Hp -= dmg;
            Say($"  {t.Name} takes {dmg}{(absorbed > 0 ? $" ({absorbed} absorbed)" : "")} from {label}");
            Events.Add(new GameEvent { Kind = EventKind.Damage, Uid = t.Uid, Amount = dmg, Label = label });
            if (dmg > 0) AddHype(Players[t.Owner], HypePerHit);
            return dmg;
        }

        void HealFighter(Fighter t, int amount)
        {
            if (t.Card == null) return;
            int healed = Math.Max(0, Math.Min(amount, t.MaxHp - t.Hp));
            t.Hp += healed;
            Say($"  {t.Name} heals {healed}");
            Events.Add(new GameEvent { Kind = EventKind.Heal, Uid = t.Uid, Amount = healed });
        }

        void Cleanup()
        {
            foreach (var p in Players)
            {
                foreach (var f in p.Board.Where(x => !x.Alive).ToList())
                {
                    p.Board.Remove(f);
                    Say($"  >> {f.Name} is knocked out!");
                    Events.Add(new GameEvent { Kind = EventKind.KnockOut, Uid = f.Uid });
                }
                if (!p.Eliminated && p.OutOfCards)
                {
                    p.Eliminated = true;
                    Say($"*** {p.Name} is eliminated! ***");
                }
            }
            var teams = Players.Where(p => !p.Eliminated).Select(p => p.Team).Distinct().ToList();
            if (teams.Count <= 1)
            {
                WinnerTeam = teams.Count == 1 ? teams[0] : -1;
                Say($"=== VICTORY: {string.Join(", ", Players.Where(p => p.Team == WinnerTeam).Select(p => p.Name))} ===");
            }
            else if (Active.Eliminated) Advance();
        }
    }

    // ---------- deck helpers ----------
    public static class Decks
    {
        public static List<Card> BuildRandom(Random rng, IList<Card> pool = null, int size = Game.DeckSize, Rarity? maxRarity = null)
        {
            if (pool == null) pool = Roster.All.ToList();
            if (maxRarity != null) pool = pool.Where(c => c.Rarity <= maxRarity.Value).ToList();
            var counts = new Dictionary<Rarity, int>();
            var deck = new List<Card>();
            int guard = 0;
            while (deck.Count < size && guard++ < 5000)
            {
                var card = WeightedPick(rng, pool);
                counts.TryGetValue(card.Rarity, out int n);
                if (n >= card.Rarity.DeckLimit()) continue;
                if (deck.Count(c => c.Id == card.Id) >= 2) continue;
                counts[card.Rarity] = n + 1;
                deck.Add(card);
            }
            return deck;
        }

        static Card WeightedPick(Random rng, IList<Card> pool)
        {
            int total = pool.Sum(c => c.Rarity.DropWeight());
            int roll = rng.Next(total);
            foreach (var c in pool)
            {
                roll -= c.Rarity.DropWeight();
                if (roll < 0) return c;
            }
            return pool[pool.Count - 1];
        }

        /// <summary>Returns null if legal, else a human-readable reason.</summary>
        /// <summary>Foe decks shrink for a small player deck so a beginner with 3 cards is not facing 12.</summary>
        public static int FoeSize(int playerDeck) => Math.Min(Game.DeckSize, Math.Max(Game.MinDeck, playerDeck));

        public static string Validate(IList<Card> deck, IDictionary<string, int> owned = null)
        {
            if (deck.Count < Game.MinDeck || deck.Count > Game.DeckSize) return $"Deck needs {Game.MinDeck} to {Game.DeckSize} cards ({deck.Count}/{Game.DeckSize})";
            foreach (Rarity r in Enum.GetValues(typeof(Rarity)))
            {
                int n = deck.Count(c => c.Rarity == r);
                if (n > r.DeckLimit()) return $"Too many {r} cards ({n}/{r.DeckLimit()})";
            }
            foreach (var g in deck.GroupBy(c => c.Id))
            {
                if (g.Count() > 2) return $"Max 2 copies of {g.First().Name}";
                if (owned != null && (!owned.TryGetValue(g.Key, out int have) || have < g.Count()))
                    return $"You don't own enough copies of {g.First().Name}";
            }
            return null;
        }
    }
}
