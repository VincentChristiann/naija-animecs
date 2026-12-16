using System;
using System.Collections.Generic;

namespace Naija.Core
{
    /// <summary>
    /// A single-use battle booster. Hype (0-100) fills as you act; each equipped powerup can be fired once per
    /// battle when Hype >= its cost. Levels (1-3) are bought in the Powerup Lab and strengthen the effect.
    /// </summary>
    public sealed class PowerupDef
    {
        public readonly string Id, Name, Blurb, Icon;
        public readonly int HypeCost;
        public readonly bool NeedsAllyTarget;
        readonly Func<int, Effect[]> build;

        public PowerupDef(string id, string name, string icon, int hypeCost, string blurb, Func<int, Effect[]> build,
                          bool needsAllyTarget = false)
        {
            Id = id; Name = name; Icon = icon; HypeCost = hypeCost; Blurb = blurb; this.build = build;
            NeedsAllyTarget = needsAllyTarget;
        }

        public const int MaxLevel = 3;
        public Effect[] EffectsAt(int level) => build(Math.Max(1, Math.Min(MaxLevel, level)));

        /// <summary>Jara needed to go from `level` to `level+1`.</summary>
        public static int UpgradeCost(int level) => level == 1 ? 600 : level == 2 ? 1800 : int.MaxValue;
    }

    public static class Powerups
    {
        public static readonly PowerupDef[] All =
        {
            new PowerupDef("jollof_boost", "Jollof Boost", "J", 25, "Heal your whole team.",
                lv => new[] { new Effect(EffectKind.Heal, 5 + 3 * (lv - 1), Target.AllAllies) }),
            new PowerupDef("owambe_rush", "Owambe Rush", "O", 25, "Gain bonus Vibes now.",
                lv => new[] { new Effect(EffectKind.Energy, lv == 3 ? 3 : 2, Target.Self) }),
            new PowerupDef("agbada_shield", "Agbada Shield", "A", 25, "Shield your whole team.",
                lv => new[] { new Effect(EffectKind.Shield, 5 + 2 * (lv - 1), Target.AllAllies) }),
            new PowerupDef("danfo_dash", "Danfo Dash", "D", 50, "A fighter that already acted acts again.",
                lv => new[] { new Effect(EffectKind.Refresh, 0, Target.Ally) }, needsAllyTarget: true),
            new PowerupDef("pepper_soup", "Pepper Soup", "P", 50, "Burn every enemy for 3 turns.",
                lv => new[] { new Effect(EffectKind.Burn, 2 + (lv - 1), Target.AllEnemies, 3) }),
            new PowerupDef("naija_pride", "Naija Pride", "N", 50, "Draw cards.",
                lv => new[] { new Effect(EffectKind.Draw, lv == 3 ? 3 : 2, Target.Self) }),
            new PowerupDef("wahala_bomb", "Wahala Bomb", "W", 75, "True damage to every enemy.",
                lv => new[] { new Effect(EffectKind.TrueDamage, 6 + 2 * (lv - 1), Target.AllEnemies) }),
        };

        static readonly Dictionary<string, PowerupDef> byId = Build();
        static Dictionary<string, PowerupDef> Build()
        {
            var d = new Dictionary<string, PowerupDef>();
            foreach (var p in All) d[p.Id] = p;
            return d;
        }
        public static PowerupDef Get(string id) => byId[id];
        public static bool TryGet(string id, out PowerupDef p) => byId.TryGetValue(id, out p);
    }

    /// <summary>A powerup equipped by a player for one battle.</summary>
    public sealed class PowerupSlot
    {
        public readonly PowerupDef Def;
        public readonly int Level;
        public bool Used;
        public PowerupSlot(PowerupDef def, int level) { Def = def; Level = level; }
    }
}
