using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Naija.Core;

namespace Naija.Server
{
    public sealed class Seat { public Session Sess; public string Name, User; public bool Bot; public int Afk; }

    /// <summary>One running game. All state changes happen under Hub.Gate; a single loop task drives bots and turn timers.</summary>
    public sealed class Match
    {
        public const double TurnSeconds = 60, BotDelay = 0.7;
        public readonly Mode Mode; public readonly Seat[] Seats; public Game G; public readonly bool Rated;
        int logSent; int lastTurn = -1; DateTime deadline, nextBot = DateTime.MinValue; bool finished;

        public Match(Mode mode, List<Seat> seats)
        {
            Mode = mode; Seats = seats.ToArray();
            Rated = Seats.Count(s => !s.Bot) >= 2;                    // practice games (one human + bots) pay nothing: no farming
            var rng = new Random(); var players = new List<Player>();
            for (int i = 0; i < Seats.Length; i++)
            {
                var s = Seats[i]; List<Card> deck; List<PowerupSlot> pw;
                if (s.Bot || s.Sess?.Profile == null)
                {
                    s.Bot = true; deck = Decks.BuildRandom(rng);
                    pw = Powerups.All.OrderBy(_ => rng.Next()).Take(2).Select(d => new PowerupSlot(d, 1 + rng.Next(2))).ToList();
                }
                else { deck = s.Sess.Profile.DeckCards(); pw = s.Sess.Profile.BattleSlots(); }
                var p = new Player { Pid = i, Name = s.Name, Team = mode == Mode.Teams ? i % 2 : i, Deck = deck, IsAi = s.Bot };
                p.Powerups.AddRange(pw); players.Add(p);
            }
            G = new Game(players);
            for (int i = 0; i < Seats.Length; i++) if (Seats[i].Sess != null) { Seats[i].Sess.Match = this; Seats[i].Sess.SeatNo = i; }
        }

        public void Begin()
        {
            foreach (var s in Seats.Where(s => s.Sess != null))
                s.Sess.Send(new JsonObject { ["t"] = "start", ["seat"] = s.Sess.SeatNo, ["mode"] = Mode == Mode.Duel ? "1v1" : Mode == Mode.Teams ? "2v2" : "free-for-all", ["rated"] = Rated, ["turnSecs"] = TurnSeconds });
            Broadcast();
            _ = Loop();
        }

        public void Broadcast()
        {
            var ev = Wire.Events(G.Events); G.Events.Clear();
            var log = new JsonArray(); for (int i = logSent; i < G.Log.Count; i++) log.Add(G.Log[i]); logSent = G.Log.Count;
            double left = Math.Max(0, (deadline - DateTime.UtcNow).TotalSeconds);
            for (int i = 0; i < Seats.Length; i++)
            {
                var s = Seats[i]; if (s.Sess == null) continue;
                s.Sess.Send(new JsonObject { ["t"] = "state", ["view"] = Wire.View(G, i), ["events"] = ev.DeepClone(), ["log"] = log.DeepClone(), ["left"] = Math.Round(left, 1) });
            }
        }

        // ---------------------------------------------------------------- human input (Hub.Gate held)
        public void Act(Session s, JsonObject msg)
        {
            if (finished || G.Over) return;
            if (G.Current != s.SeatNo || Seats[s.SeatNo].Sess != s) { s.Error("It is not your turn"); return; }
            var a = Wire.Action(msg); if (a == null) { s.Error("Bad action"); return; }
            try { Ai.Apply(G, a.Value); }
            catch (GameError e) { s.Error(e.Message); return; }
            catch (Exception) { s.Error("Illegal action"); return; }
            Seats[s.SeatNo].Afk = 0;
            Broadcast();
        }

        public void Leave(Session s)
        {
            int i = s.SeatNo; if (i < 0 || i >= Seats.Length || Seats[i].Sess != s) return;
            Seats[i].Sess = null; Seats[i].Bot = true; G.Players[i].IsAi = true; G.Players[i].Name += " (bot)";
            s.Match = null; s.SeatNo = -1;
            if (Rated && !G.Over && s.Account != null) { s.Account.profile.losses++; s.Account.profile.trophies = Math.Max(0, s.Account.profile.trophies - 10); Hub.Accounts.Dirty = true; }
            if (Seats.All(x => x.Sess == null)) finished = true;           // nobody left to play for
            else Broadcast();
        }

        // ---------------------------------------------------------------- bots + timers
        async Task Loop()
        {
            while (true)
            {
                await Task.Delay(200);
                lock (Hub.Gate)
                {
                    if (finished) return;
                    if (G.Over) { Finish(); return; }
                    var now = DateTime.UtcNow; var seat = Seats[G.Current];
                    if (G.TurnNo != lastTurn) { lastTurn = G.TurnNo; deadline = now.AddSeconds(TurnSeconds); if (!seat.Bot) Broadcast(); }
                    if (seat.Bot)
                    {
                        if (now >= nextBot) { BotStep(); nextBot = now.AddSeconds(BotDelay); Broadcast(); }
                    }
                    else if (now >= deadline)
                    {
                        seat.Afk++; seat.Sess?.Notice("Time's up - a bot played your turn");
                        try { Ai.TakeTurn(G); } catch (GameError) { try { G.EndTurn(); } catch (GameError) { } }
                        if (seat.Afk >= 3 && seat.Sess != null) { seat.Sess.Notice("You were AFK for 3 turns: a bot has taken your seat"); var s = seat.Sess; Leave(s); s.Send(new JsonObject { ["t"] = "left", ["reason"] = "afk" }); }
                        else Broadcast();
                    }
                }
            }
        }

        void BotStep()
        {
            try
            {
                var a = Ai.Next(G);
                if (a.Kind == ActionKind.End) G.EndTurn(); else Ai.Apply(G, a);
            }
            catch (GameError) { try { G.EndTurn(); } catch (GameError) { } }
        }

        // ---------------------------------------------------------------- end of game
        void Finish()
        {
            finished = true; Broadcast();
            for (int i = 0; i < Seats.Length; i++)
            {
                var s = Seats[i]; var sess = s.Sess; if (sess == null) continue;
                bool won = G.WinnerTeam == G.Players[i].Team;
                int naira = 0, trophies = 0;
                if (Rated && sess.Account != null)
                {
                    var p = sess.Account.profile; naira = won ? Jara.WinReward : Jara.LossReward; trophies = won ? 25 : -10;
                    p.naira += naira; p.trophies = Math.Max(0, p.trophies + trophies); if (won) p.wins++; else p.losses++;
                    Hub.Accounts.Dirty = true;
                }
                sess.Send(new JsonObject { ["t"] = "over", ["won"] = won, ["rated"] = Rated, ["naira"] = naira, ["trophies"] = trophies, ["profile"] = sess.Profile != null ? Wire.ProfileJson(sess.Profile) : null });
                sess.Match = null; sess.SeatNo = -1;
            }
        }
    }
}
