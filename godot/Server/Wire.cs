using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Naija.Core;

namespace Naija.Server
{
    /// <summary>JSON shapes shared with the Godot client (see godot/NaijaAnimecs/Scripts/Net/OnlineView.cs).</summary>
    public static class Wire
    {
        public const int Protocol = 3;
        public const int MaxLine = 64 * 1024;
        static readonly JsonSerializerOptions Opt = new() { IncludeFields = true };

        public static JsonNode ProfileJson(Profile p) => JsonSerializer.SerializeToNode(p, Opt);

        public static JsonObject Fighter(Fighter f)
        {
            var o = new JsonObject
            {
                ["uid"] = f.Uid, ["card"] = f.Card.Id, ["owner"] = f.Owner, ["hp"] = f.Hp, ["maxHp"] = f.MaxHpOverride,
                ["shield"] = f.Shield, ["stun"] = f.StunTurns, ["burnDmg"] = f.BurnDmg, ["burnTurns"] = f.BurnTurns,
                ["taunt"] = f.Taunt, ["acted"] = f.Acted,
            };
            var buffs = new JsonArray(); foreach (var b in f.Buffs) buffs.Add(new JsonArray(b.Amount, b.Turns)); o["buffs"] = buffs;
            var cd = new JsonObject(); foreach (var kv in f.Cooldowns) if (kv.Value > 0) cd[kv.Key.ToString()] = kv.Value; o["cd"] = cd;
            return o;
        }

        /// <summary>The game as seat `viewer` may see it: only your own hand is revealed; decks and other hands are counts.</summary>
        public static JsonObject View(Game g, int viewer)
        {
            var players = new JsonArray();
            foreach (var p in g.Players)
            {
                var po = new JsonArray(); foreach (var s in p.Powerups) po.Add(new JsonObject { ["id"] = s.Def.Id, ["level"] = s.Level, ["used"] = s.Used });
                var board = new JsonArray(); foreach (var f in p.Board) board.Add(Fighter(f));
                var hand = new JsonArray(); if (p.Pid == viewer) foreach (var c in p.Hand) hand.Add(c.Id);
                players.Add(new JsonObject
                {
                    ["pid"] = p.Pid, ["name"] = p.Name, ["team"] = p.Team, ["ai"] = p.IsAi, ["vibes"] = p.Vibes, ["maxVibes"] = p.MaxVibes,
                    ["deckN"] = p.Deck.Count, ["handN"] = p.Hand.Count, ["hand"] = hand, ["hype"] = p.Hype, ["out"] = p.Eliminated,
                    ["powerups"] = po, ["board"] = board,
                });
            }
            return new JsonObject { ["current"] = g.Current, ["turnNo"] = g.TurnNo, ["winner"] = g.WinnerTeam == int.MinValue ? (JsonNode)null : g.WinnerTeam, ["players"] = players };
        }

        public static JsonArray Events(IEnumerable<GameEvent> ev)
        {
            var a = new JsonArray();
            foreach (var e in ev) a.Add(new JsonObject { ["k"] = (int)e.Kind, ["u"] = e.Uid, ["a"] = e.Amount, ["l"] = e.Label });
            return a;
        }

        /// <summary>Parses a client "action" message. Returns null when malformed.</summary>
        public static GameAction? Action(JsonObject m)
        {
            try
            {
                string k = (string)m["k"];
                int I(string key) => (int)m[key];
                int? T() => m["tg"] == null ? null : (int?)(int)m["tg"];
                return k switch
                {
                    "play" => new GameAction { Kind = ActionKind.Play, Index = I("i") },
                    "move" => new GameAction { Kind = ActionKind.Move, FighterUid = I("f"), MoveIdx = I("m"), TargetUid = T() },
                    "power" => new GameAction { Kind = ActionKind.Powerup, Index = I("s"), TargetUid = T() },
                    "end" => GameAction.End(),
                    _ => null,
                };
            }
            catch { return null; }
        }

        public static string Str(JsonObject m, string key) => m[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    }
}
