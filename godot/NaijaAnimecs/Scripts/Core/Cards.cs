using System;
using System.Collections.Generic;
using System.Linq;

namespace Naija.Core
{
    public enum Rarity { Common, Rare, Epic, Unique, Legendary }

    public static class RarityInfo
    {
        public static int DropWeight(this Rarity r) => r switch
        {
            Rarity.Common => 60, Rarity.Rare => 25, Rarity.Epic => 10, Rarity.Unique => 4, _ => 1
        };

        /// <summary>Max copies of one rarity tier in a 12-card deck.</summary>
        public static int DeckLimit(this Rarity r) => r switch
        {
            Rarity.Common => 12, Rarity.Rare => 6, Rarity.Epic => 3, Rarity.Unique => 2, _ => 1
        };
    }

    public enum EffectKind
    {
        Damage,      // amount + attacker ATK - target DEF
        TrueDamage,  // ignores DEF and shield
        Heal,
        Shield,
        BuffAtk,     // +amount ATK for `duration` turns
        Burn,        // amount damage at start of owner's turn, `duration` turns
        Stun,        // skip next action, `duration` turns
        Drain,       // damage, heal attacker for damage dealt
        Energy,      // gain Vibes
        Draw,        // draw cards
        Cleanse,     // remove burn / stun
        Taunt,       // enemies must target this fighter for `duration` turns
        Refresh,     // Unity-only (powerups): chosen fighter may act again this turn
    }

    public enum Target { Enemy, AllEnemies, RandomEnemy, Ally, AllAllies, Self }

    public sealed class Effect
    {
        public readonly EffectKind Kind;
        public readonly int Amount;
        public readonly Target Target;
        public readonly int Duration;

        public Effect(EffectKind kind, int amount = 0, Target target = Target.Enemy, int duration = 0)
        {
            Kind = kind; Amount = amount; Target = target; Duration = duration;
        }
    }

    public sealed class Move
    {
        public readonly string Name;
        public readonly string Description;
        public readonly Effect[] Effects;
        public readonly int Cost;      // Vibes
        public readonly int Cooldown;  // turns

        public Move(string name, string description, Effect[] effects, int cost = 0, int cooldown = 0)
        {
            Name = name; Description = description; Effects = effects; Cost = cost; Cooldown = cooldown;
        }

        /// <summary>True when the player must pick a single enemy or ally.</summary>
        public bool NeedsChoice => Effects.Any(e => e.Target == Target.Enemy || e.Target == Target.Ally);

        /// <summary>The kind of target to pick (Enemy or Ally); only meaningful if NeedsChoice.</summary>
        public Target ChoiceKind => Effects.First(e => e.Target == Target.Enemy || e.Target == Target.Ally).Target;
    }

    public sealed class Card
    {
        public readonly string Id, Name, Title, Archetype, Element, PassiveName, PassiveDesc, Lore;
        public readonly Rarity Rarity;
        public readonly int Cost, Hp, Atk, Def;
        public readonly Move[] Moves;
        public readonly Effect[] OnEnter, OnTurnStart;

        public Card(string id, string name, string title, Rarity rarity, string archetype, string element,
                    int cost, int hp, int atk, int def, Move[] moves, string passiveName, string passiveDesc,
                    Effect[] onEnter, Effect[] onTurnStart, string lore)
        {
            if (moves == null || moves.Length == 0) throw new ArgumentException(id + ": card needs a move");
            Id = id; Name = name; Title = title; Rarity = rarity; Archetype = archetype; Element = element;
            Cost = cost; Hp = hp; Atk = atk; Def = def; Moves = moves; PassiveName = passiveName;
            PassiveDesc = passiveDesc; OnEnter = onEnter; OnTurnStart = onTurnStart; Lore = lore;
        }

        public bool HasPassive => !string.IsNullOrEmpty(PassiveName);
    }

    /// <summary>All 28 cards (generated from the Python roster by tools/export_unity_roster.py).</summary>
    public static partial class Roster
    {
        static readonly Card[] all = Build();
        static readonly Dictionary<string, Card> byId = all.ToDictionary(c => c.Id);

        public static IReadOnlyList<Card> All => all;
        public static Card Get(string id) => byId[id];
        public static bool TryGet(string id, out Card c) => byId.TryGetValue(id, out c);
    }
}
