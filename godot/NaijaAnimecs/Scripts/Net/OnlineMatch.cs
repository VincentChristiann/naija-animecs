using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Naija.Core;

namespace Naija.Net
{
    /// <summary>What the battle screen needs to play a server-run match.</summary>
    public sealed class OnlineMatch
    {
        public int Seat; public string Mode; public bool Rated; public double TurnSecs = 60;
        public JsonObject FirstState, Latest;                       // the first "state" message (so the screen can build immediately)
        public readonly List<string> Log = new();
        public double Left; public DateTime LeftAt = DateTime.UtcNow;
        readonly Online net;
        public OnlineMatch(Online n) { net = n; }

        public void Send(GameAction a) => net.Client.Send(OnlineView.Act(a));
        public void Leave() => net.Client.Send(new JsonObject { ["t"] = "leave" });
        public double SecondsLeft => Math.Max(0, Left - (DateTime.UtcNow - LeftAt).TotalSeconds);
        public void Note(JsonObject state)
        {
            Latest = state; Left = (double)state["left"]; LeftAt = DateTime.UtcNow;
            if (state["log"] is JsonArray l) foreach (var x in l) Log.Add((string)x);
        }
    }
}
