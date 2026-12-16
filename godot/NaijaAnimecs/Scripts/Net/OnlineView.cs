using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Naija.Core;

namespace Naija.Net
{
    /// <summary>Rebuilds a Core.Game from a server "state" message so the normal battle screen can draw it.</summary>
    public static class OnlineView
    {
        public static Game ToGame(JsonObject view)
        {
            var dummy = Roster.All[0];
            var players = new List<Player>();
            foreach (var pj in view["players"].AsArray())
            {
                var po = pj.AsObject();
                var p = new Player
                {
                    Pid = (int)po["pid"], Name = (string)po["name"], Team = (int)po["team"], IsAi = (bool)po["ai"],
                    Vibes = (int)po["vibes"], MaxVibes = (int)po["maxVibes"], Hype = (int)po["hype"], Eliminated = (bool)po["out"],
                    Deck = Enumerable.Repeat(dummy, (int)po["deckN"]).ToList(),
                };
                var hand = po["hand"].AsArray();
                if (hand.Count > 0) foreach (var h in hand) p.Hand.Add(Roster.Get((string)h));
                else for (int i = 0; i < (int)po["handN"]; i++) p.Hand.Add(dummy);
                foreach (var s in po["powerups"].AsArray())
                {
                    var so = s.AsObject();
                    if (Powerups.TryGet((string)so["id"], out var def)) p.Powerups.Add(new PowerupSlot(def, (int)so["level"]) { Used = (bool)so["used"] });
                }
                foreach (var fj in po["board"].AsArray())
                {
                    var fo = fj.AsObject();
                    if (!Roster.TryGet((string)fo["card"], out var card)) continue;
                    var f = new Fighter
                    {
                        Uid = (int)fo["uid"], Card = card, Owner = (int)fo["owner"], Hp = (int)fo["hp"], MaxHpOverride = (int)fo["maxHp"],
                        Shield = (int)fo["shield"], StunTurns = (int)fo["stun"], BurnDmg = (int)fo["burnDmg"], BurnTurns = (int)fo["burnTurns"],
                        Taunt = (int)fo["taunt"], Acted = (bool)fo["acted"],
                    };
                    foreach (var b in fo["buffs"].AsArray()) f.Buffs.Add(new Buff { Amount = (int)b[0], Turns = (int)b[1] });
                    foreach (var kv in fo["cd"].AsObject()) f.Cooldowns[int.Parse(kv.Key)] = (int)kv.Value;
                    p.Board.Add(f);
                }
                players.Add(p);
            }
            int winner = view["winner"] == null ? int.MinValue : (int)view["winner"];
            return Game.FromState(players, (int)view["current"], (int)view["turnNo"], winner);
        }

        public static List<GameEvent> Events(JsonNode arr)
        {
            var list = new List<GameEvent>();
            if (arr is JsonArray a)
                foreach (var e in a)
                    list.Add(new GameEvent { Kind = (EventKind)(int)e["k"], Uid = (int)e["u"], Amount = (int)e["a"], Label = (string)e["l"] });
            return list;
        }

        public static JsonObject Act(GameAction a)
        {
            var o = new JsonObject { ["t"] = "action" };
            switch (a.Kind)
            {
                case ActionKind.Play: o["k"] = "play"; o["i"] = a.Index; break;
                case ActionKind.Move: o["k"] = "move"; o["f"] = a.FighterUid; o["m"] = a.MoveIdx; if (a.TargetUid.HasValue) o["tg"] = a.TargetUid.Value; break;
                case ActionKind.Powerup: o["k"] = "power"; o["s"] = a.Index; if (a.TargetUid.HasValue) o["tg"] = a.TargetUid.Value; break;
                default: o["k"] = "end"; break;
            }
            return o;
        }
    }
}
