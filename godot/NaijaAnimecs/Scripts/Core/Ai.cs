using System;
using System.Collections.Generic;
using System.Linq;

namespace Naija.Core
{
    public enum ActionKind { Play, Move, Powerup, End }

    public struct GameAction
    {
        public ActionKind Kind;
        public int Index;        // hand index, powerup slot
        public int FighterUid;
        public int MoveIdx;
        public int? TargetUid;
        public static GameAction End() => new GameAction { Kind = ActionKind.End };
    }

    /// <summary>Heuristic bot. A port of naija_animecs/ai.py with powerup use added.</summary>
    public static class Ai
    {
        public static GameAction Next(Game g)
        {
            var p = g.Active;

            // Deploy the most expensive / rarest affordable card first.
            if (p.Board.Count < Game.BoardSize)
            {
                int best = -1; int bestKey = -1;
                for (int i = 0; i < p.Hand.Count; i++)
                {
                    var c = p.Hand[i];
                    if (c.Cost > p.Vibes) continue;
                    int key = c.Cost * 10 + (int)c.Rarity;
                    if (key > bestKey) { bestKey = key; best = i; }
                }
                if (best >= 0) return new GameAction { Kind = ActionKind.Play, Index = best };
            }

            var power = ChoosePowerup(g);
            if (power.HasValue) return power.Value;

            foreach (var f in p.Board)
            {
                if (f.Acted || !f.Alive) continue;
                double bestScore = 0; int bestMove = -1; int? bestTarget = null; bool found = false;
                for (int idx = 0; idx < f.Card.Moves.Length; idx++)
                {
                    if (!g.CanUse(f, idx)) continue;
                    var m = f.Card.Moves[idx];
                    List<Fighter> cands = m.NeedsChoice ? g.ValidTargets(p.Pid, m.ChoiceKind) : new List<Fighter> { null };
                    foreach (var t in cands)
                    {
                        if (PointlessHeal(m, t)) continue;
                        double sc = Score(g, f, idx, t);
                        if (!found || sc > bestScore) { found = true; bestScore = sc; bestMove = idx; bestTarget = t?.Uid; }
                    }
                }
                if (found && bestScore > 0)
                    return new GameAction { Kind = ActionKind.Move, FighterUid = f.Uid, MoveIdx = bestMove, TargetUid = bestTarget };
            }
            return GameAction.End();
        }

        static GameAction? ChoosePowerup(Game g)
        {
            var p = g.Active;
            var foes = g.EnemiesOf(p.Pid).ToList();
            var allies = g.AlliesOf(p.Pid).ToList();
            for (int i = 0; i < p.Powerups.Count; i++)
            {
                if (!g.CanUsePowerup(i)) continue;
                var d = p.Powerups[i].Def;
                bool use = false; int? target = null;
                switch (d.Id)
                {
                    case "jollof_boost": use = allies.Sum(f => f.MaxHp - f.Hp) >= 12; break;
                    case "agbada_shield": use = allies.Count >= 2 && foes.Count >= 2; break;
                    case "owambe_rush": use = p.Hand.Any(c => c.Cost > p.Vibes && c.Cost <= p.Vibes + 2) && p.Board.Count < Game.BoardSize; break;
                    case "pepper_soup": use = foes.Count >= 2; break;
                    case "wahala_bomb": use = foes.Count >= 2 || foes.Any(f => f.Hp <= 8); break;
                    case "naija_pride": use = p.Hand.Count <= 2 && p.Deck.Count >= 2; break;
                    case "danfo_dash":
                    {
                        var ready = allies.Where(f => f.Owner == p.Pid && f.Acted && f.StunTurns <= 0)
                                          .OrderByDescending(f => f.Atk).FirstOrDefault();
                        if (ready != null && foes.Count > 0) { use = true; target = ready.Uid; }
                        break;
                    }
                }
                if (use) return new GameAction { Kind = ActionKind.Powerup, Index = i, TargetUid = target };
            }
            return null;
        }

        static bool PointlessHeal(Move m, Fighter t) =>
            t != null && m.Effects[0].Kind == EffectKind.Heal && t.Hp >= t.MaxHp;

        // Per-style multipliers on kinds of effects (story foes).
        static readonly Dictionary<string, Dictionary<string, double>> Styles = new Dictionary<string, Dictionary<string, double>>
        {
            ["balanced"] = new Dictionary<string, double>(),
            ["aggressive"] = new Dictionary<string, double> { ["dmg"] = 1.3, ["heal"] = 0.6, ["shield"] = 0.6 },
            ["controller"] = new Dictionary<string, double> { ["stun"] = 1.6, ["burn"] = 1.4, ["dmg"] = 0.9 },
            ["defender"] = new Dictionary<string, double> { ["heal"] = 1.5, ["shield"] = 1.8, ["dmg"] = 0.85 },
        };

        static string StyleKey(EffectKind k) => k switch
        {
            EffectKind.Damage or EffectKind.TrueDamage or EffectKind.Drain => "dmg",
            EffectKind.Heal => "heal", EffectKind.Shield => "shield", EffectKind.Stun => "stun", EffectKind.Burn => "burn",
            _ => null
        };

        static double Score(Game g, Fighter f, int idx, Fighter target)
        {
            var m = f.Card.Moves[idx];
            double s = 0;
            Styles.TryGetValue(g.Players[f.Owner].AiStyle ?? "balanced", out var w);
            var foes = g.EnemiesOf(f.Owner).ToList();
            var allies = g.AlliesOf(f.Owner).ToList();
            foreach (var e in m.Effects)
            {
                double s0 = s;
                switch (e.Kind)
                {
                    case EffectKind.Damage:
                    case EffectKind.TrueDamage:
                    case EffectKind.Drain:
                    {
                        bool tr = e.Kind == EffectKind.TrueDamage;
                        int dmg = e.Amount + (tr ? 0 : f.Atk);
                        if (e.Target == Target.Enemy && target != null)
                        {
                            int d = Math.Max(1, dmg - (tr ? 0 : target.Def));
                            s += d + (d >= target.Hp + target.Shield ? 15 : 0);
                        }
                        else if (e.Target == Target.AllEnemies || e.Target == Target.RandomEnemy)
                            s += dmg * (e.Target == Target.AllEnemies ? foes.Count : 1) * 0.9;
                        break;
                    }
                    case EffectKind.Heal:
                    {
                        var tg = e.Target == Target.Ally && target != null ? new List<Fighter> { target }
                               : e.Target == Target.AllAllies ? allies : new List<Fighter> { f };
                        s += tg.Sum(t => Math.Min(e.Amount, t.MaxHp - t.Hp)) * 0.8;
                        break;
                    }
                    case EffectKind.Shield: s += e.Amount * 0.4 * (e.Target == Target.AllAllies ? allies.Count : 1); break;
                    case EffectKind.Stun: s += 7 * (e.Target == Target.AllEnemies ? foes.Count : 1); break;
                    case EffectKind.Burn: s += e.Amount * e.Duration * (e.Target == Target.AllEnemies ? foes.Count : 1) * 0.8; break;
                    case EffectKind.BuffAtk: s += e.Amount * e.Duration * 0.8 * (e.Target == Target.AllAllies ? allies.Count : 1); break;
                    case EffectKind.Energy:
                    case EffectKind.Draw: s += 2.5 * e.Amount; break;
                    case EffectKind.Taunt: s += 2; break;
                }
                var key = StyleKey(e.Kind);
                if (w != null && key != null && w.TryGetValue(key, out var mult)) s = s0 + (s - s0) * mult;
            }
            return s - m.Cost * 0.3;
        }

        public static void Apply(Game g, GameAction a)
        {
            switch (a.Kind)
            {
                case ActionKind.Play: g.PlayCard(a.Index); break;
                case ActionKind.Move: g.UseMove(a.FighterUid, a.MoveIdx, a.TargetUid); break;
                case ActionKind.Powerup: g.UsePowerup(a.Index, a.TargetUid); break;
                case ActionKind.End: g.EndTurn(); break;
            }
        }

        /// <summary>Plays the active player's turn one action at a time (so a UI can animate), then ends it.</summary>
        public static IEnumerable<GameAction> TurnSteps(Game g)
        {
            for (int i = 0; i < 40; i++)
            {
                var a = Next(g);
                if (a.Kind == ActionKind.End || g.Over) break;
                bool ok = true;
                try { Apply(g, a); } catch (GameError) { ok = false; }
                if (!ok) break;
                yield return a;
                if (g.Over) yield break;
            }
            if (!g.Over) g.EndTurn();
        }

        public static void TakeTurn(Game g) { foreach (var _ in TurnSteps(g)) { } }
    }
}
