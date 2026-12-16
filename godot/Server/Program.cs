using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Naija.Core;

namespace Naija.Server
{
    public sealed class Session
    {
        public readonly Stream Net; public readonly string Ip; readonly object wlock = new(); bool closed;
        public string Token, User; public Account Account; public Match Match; public int SeatNo = -1;
        public Room Room; public string QueueMode; public DateTime QueuedAt;
        public DateTime Last = DateTime.UtcNow; int burst; DateTime burstAt = DateTime.UtcNow;
        public Profile Profile => Account?.profile;
        public Session(Stream s, string ip) { Net = s; Ip = ip; }
        public bool Closed => closed;

        public void Send(JsonObject o)
        {
            if (closed) return;
            try
            {
                var bytes = Encoding.UTF8.GetBytes(o.ToJsonString() + "\n");
                lock (wlock) { Net.Write(bytes, 0, bytes.Length); Net.Flush(); }
            }
            catch { Close(); }
        }
        public void Error(string msg) => Send(new JsonObject { ["t"] = "error", ["msg"] = msg });
        public void Notice(string msg) => Send(new JsonObject { ["t"] = "notice", ["msg"] = msg });
        public void Close() { closed = true; try { Net.Close(); } catch { } }

        public bool RateOk()
        {
            var now = DateTime.UtcNow; if ((now - burstAt).TotalSeconds >= 1) { burstAt = now; burst = 0; }
            return ++burst <= 150;
        }
    }

    public sealed class Room
    {
        public string Code; public Mode Mode; public Session Host; public readonly List<Session> Members = new();
        public int Need => Hub.Need(Mode);
    }

    /// <summary>Global state, serialised by Gate. Handles auth, profile commands, matchmaking and rooms.</summary>
    public static class Hub
    {
        public static readonly object Gate = new();
        public static Accounts Accounts; public static bool RequireNothing;
        static readonly Dictionary<string, List<Session>> queues = new() { ["1v1"] = new(), ["2v2"] = new(), ["free-for-all"] = new() };
        static readonly Dictionary<string, Room> rooms = new();
        static readonly Random rng = new();
        public const double QueueFillSeconds = 12;

        public static int Need(Mode m) => m == Mode.Duel ? 2 : 4;
        static Mode? ParseMode(string s) => s switch { "1v1" => Mode.Duel, "2v2" => Mode.Teams, "free-for-all" => Mode.FreeForAll, _ => null };
        static string ModeName(Mode m) => m == Mode.Duel ? "1v1" : m == Mode.Teams ? "2v2" : "free-for-all";

        // ---------------------------------------------------------------- dispatch
        public static void Handle(Session s, JsonObject m)
        {
            string t = Wire.Str(m, "t");
            if (t == null) return;
            switch (t)
            {
                case "hello": s.Send(new JsonObject { ["t"] = "welcome", ["v"] = Wire.Protocol, ["accounts"] = Accounts.Count }); return;
                case "ping": s.Send(new JsonObject { ["t"] = "pong" }); return;
                case "register": case "login": Auth(s, t, m); return;
                case "resume":
                    {
                        var user = Accounts.UserForToken(Wire.Str(m, "token"));
                        if (user == null) { s.Send(new JsonObject { ["t"] = "authfail" }); return; }
                        SignIn(s, user, Wire.Str(m, "token")); return;
                    }
            }
            if (s.Account == null) { s.Error("Please log in first"); return; }
            switch (t)
            {
                case "logout": Cleanup(s); Accounts.Revoke(s.Token); s.Account = null; s.Token = null; s.Send(new JsonObject { ["t"] = "loggedout" }); break;
                case "passwd":
                    {
                        var err = Accounts.ChangePassword(s.User, Wire.Str(m, "old"), Wire.Str(m, "new"));
                        if (err != null) { s.Error(err); break; }
                        Accounts.RevokeAll(s.User, s.Token); s.Notice("Password changed. Other devices were signed out."); break;
                    }
                case "profile": s.Send(ProfileMsg(s)); break;
                case "buy_pack":
                    {
                        if (s.Match != null) { s.Error("Finish your match first"); break; }
                        var err = s.Profile.BuyPack(Wire.Str(m, "pack") ?? "", rng, out var cards);
                        if (err != null) { s.Error(err); break; }
                        Accounts.Dirty = true;
                        var arr = new JsonArray(); foreach (var c in cards) arr.Add(c);
                        s.Send(new JsonObject { ["t"] = "pack", ["cards"] = arr, ["profile"] = Wire.ProfileJson(s.Profile) }); break;
                    }
                case "sell_extras":
                    { int got = s.Profile.SellExtras(); Accounts.Dirty = true; s.Send(new JsonObject { ["t"] = "sold", ["naira"] = got, ["profile"] = Wire.ProfileJson(s.Profile) }); break; }
                case "buy_card":
                    { var err = s.Profile.BuyCard(Wire.Str(m, "id") ?? ""); if (err != null) s.Error(err); else Accounts.Dirty = true; s.Send(ProfileMsg(s)); break; }
                case "upgrade":
                    { var err = s.Profile.Upgrade(Wire.Str(m, "id") ?? ""); if (err != null) { s.Error(err); s.Send(ProfileMsg(s)); break; } Accounts.Dirty = true; s.Send(ProfileMsg(s)); break; }
                case "set_deck":
                    {
                        var err = s.Profile.SetDeck(StrList(m["deck"])); if (err != null) { s.Error(err); s.Send(ProfileMsg(s)); break; }
                        Accounts.Dirty = true; break;                    // no echo: the client already shows it
                    }
                case "auto_deck": s.Profile.AutoDeck(); Accounts.Dirty = true; s.Send(ProfileMsg(s)); break;
                case "set_equipped":
                    { var err = s.Profile.SetEquipped(StrList(m["equipped"])); if (err != null) { s.Error(err); s.Send(ProfileMsg(s)); break; } Accounts.Dirty = true; break; }
                case "quick": Quick(s, Wire.Str(m, "mode"), false); break;
                case "queue_bots": Quick(s, s.QueueMode, true); break;
                case "cancel": Cleanup(s); s.Send(new JsonObject { ["t"] = "left", ["reason"] = "cancel" }); break;
                case "create_room": CreateRoom(s, Wire.Str(m, "mode")); break;
                case "join_room": JoinRoom(s, (Wire.Str(m, "code") ?? "").ToUpperInvariant()); break;
                case "start_room": StartRoom(s); break;
                case "action": if (s.Match != null) s.Match.Act(s, m); else s.Error("You are not in a match"); break;
                case "leave": Cleanup(s); s.Send(new JsonObject { ["t"] = "left", ["reason"] = "leave" }); break;
            }
        }

        static List<string> StrList(JsonNode n) => n is JsonArray a ? a.Select(x => x?.GetValue<string>()).Where(x => x != null).ToList() : null;
        static JsonObject ProfileMsg(Session s) => new() { ["t"] = "profile", ["profile"] = Wire.ProfileJson(s.Profile) };

        // ---------------------------------------------------------------- auth
        static void Auth(Session s, string t, JsonObject m)
        {
            string user = Wire.Str(m, "username"), pw = Wire.Str(m, "password"), token, err;
            err = t == "register" ? Accounts.Register(user, pw, out token) : Accounts.Login(user, pw, s.Ip, out token);
            if (err != null) { s.Error(err); return; }
            SignIn(s, Accounts.UserForToken(token), token);
        }

        static void SignIn(Session s, string key, string token)
        {
            Cleanup(s);
            // one live connection per account: the newer login wins
            foreach (var other in Live.Where(o => o != s && o.User == key).ToList()) { other.Notice("Signed in somewhere else"); Cleanup(other); other.Account = null; other.User = null; other.Send(new JsonObject { ["t"] = "loggedout" }); }
            s.User = key; s.Account = Accounts.Get(key); s.Token = token;
            s.Send(new JsonObject { ["t"] = "auth", ["username"] = s.Account.profile.playerName, ["token"] = token, ["profile"] = Wire.ProfileJson(s.Profile) });
        }

        public static readonly List<Session> Live = new();

        // ---------------------------------------------------------------- matchmaking
        static string Legal(Session s) => s.Profile.DeckError() is string e ? "Your deck isn't ready: " + e : null;

        static void Quick(Session s, string modeName, bool fillNow)
        {
            var mode = ParseMode(modeName); if (mode == null) { s.Error("Unknown mode"); return; }
            if (s.Match != null) { s.Error("Already in a match"); return; }
            var err = Legal(s); if (err != null) { s.Error(err); return; }
            if (s.QueueMode != modeName) { Cleanup(s); s.QueueMode = modeName; s.QueuedAt = DateTime.UtcNow; queues[modeName].Add(s); }
            var q = queues[modeName]; int need = Need(mode.Value);
            if (q.Count >= need || fillNow) StartFromQueue(modeName);
            else NotifyQueue(modeName);
        }

        static void NotifyQueue(string modeName)
        {
            var q = queues[modeName]; int need = Need(ParseMode(modeName).Value);
            foreach (var x in q) x.Send(new JsonObject { ["t"] = "queue", ["mode"] = modeName, ["have"] = q.Count, ["need"] = need });
        }

        static void StartFromQueue(string modeName)
        {
            var mode = ParseMode(modeName).Value; var q = queues[modeName]; int need = Need(mode);
            var players = q.Take(need).ToList(); q.RemoveRange(0, players.Count);
            foreach (var p in players) p.QueueMode = null;
            Launch(mode, players);
            if (q.Count > 0) NotifyQueue(modeName);
        }

        static readonly string[] BotNames = { "Danfo Don", "Baba Fuji", "Mama Ngozi", "Zara.exe", "Chief Agbero", "Tolu Tech", "Ada Spark", "Kunle Bass" };
        static void Launch(Mode mode, List<Session> humans)
        {
            var seats = humans.Select(h => new Seat { Sess = h, Name = h.Profile.playerName, User = h.User }).ToList();
            // humans on opposite sides in 2v2: seats alternate 0/2 vs 1/3, so interleave bots between them
            var names = BotNames.OrderBy(_ => rng.Next()).ToList(); int n = 0;
            while (seats.Count < Need(mode)) seats.Add(new Seat { Bot = true, Name = names[n++ % names.Count] });
            if (mode == Mode.Teams && humans.Count == 2) { var tmp = seats[1]; seats[1] = seats[2]; seats[2] = tmp; }   // human, bot, human, bot: two humans are partners
            var match = new Match(mode, seats); match.Begin();
        }

        // ---------------------------------------------------------------- rooms
        static void CreateRoom(Session s, string modeName)
        {
            var mode = ParseMode(modeName); if (mode == null) { s.Error("Unknown mode"); return; }
            if (s.Match != null) { s.Error("Already in a match"); return; }
            var err = Legal(s); if (err != null) { s.Error(err); return; }
            Cleanup(s);
            string code; do { code = new string(Enumerable.Range(0, 4).Select(_ => "ABCDEFGHJKMNPQRSTUVWXYZ"[rng.Next(23)]).ToArray()); } while (rooms.ContainsKey(code));
            var r = new Room { Code = code, Mode = mode.Value, Host = s }; r.Members.Add(s); rooms[code] = r; s.Room = r; RoomMsg(r);
        }

        static void JoinRoom(Session s, string code)
        {
            if (s.Match != null) { s.Error("Already in a match"); return; }
            if (!rooms.TryGetValue(code, out var r)) { s.Error("No room with that code"); return; }
            var err = Legal(s); if (err != null) { s.Error(err); return; }
            if (r.Members.Count >= r.Need) { s.Error("That room is full"); return; }
            Cleanup(s); r.Members.Add(s); s.Room = r; RoomMsg(r);
        }

        static void StartRoom(Session s)
        {
            var r = s.Room; if (r == null || r.Host != s) { s.Error("Only the room host can start"); return; }
            rooms.Remove(r.Code); foreach (var x in r.Members) x.Room = null;
            Launch(r.Mode, r.Members.ToList());
        }

        static void RoomMsg(Room r)
        {
            var names = new JsonArray(); foreach (var x in r.Members) names.Add(x.Profile.playerName);
            foreach (var x in r.Members) x.Send(new JsonObject { ["t"] = "room", ["code"] = r.Code, ["mode"] = ModeName(r.Mode), ["host"] = r.Host == x, ["players"] = names.DeepClone(), ["need"] = r.Need });
        }

        /// <summary>Removes the session from queues/rooms/matches (it stays connected).</summary>
        public static void Cleanup(Session s)
        {
            if (s.QueueMode != null && queues.TryGetValue(s.QueueMode, out var q)) { q.Remove(s); var mn = s.QueueMode; s.QueueMode = null; if (q.Count > 0) NotifyQueue(mn); }
            if (s.Room != null)
            {
                var r = s.Room; r.Members.Remove(s); s.Room = null;
                if (r.Members.Count == 0) rooms.Remove(r.Code);
                else { if (r.Host == s) r.Host = r.Members[0]; RoomMsg(r); }
            }
            s.Match?.Leave(s);
        }

        public static void Disconnected(Session s) { Cleanup(s); Live.Remove(s); }

        /// <summary>Once a second: start queues that have waited long enough with bots, persist data.</summary>
        public static void Tick()
        {
            foreach (var kv in queues.ToList())
                if (kv.Value.Count > 0 && (DateTime.UtcNow - kv.Value.Min(x => x.QueuedAt)).TotalSeconds >= QueueFillSeconds) StartFromQueue(kv.Key);
            foreach (var x in Live.Where(x => (DateTime.UtcNow - x.Last).TotalMinutes > 6).ToList()) x.Close();
            Accounts.Save();
        }
    }

    public static class Program
    {
        public static async Task Main(string[] args)
        {
            int port = 7777; string file = "naija_accounts.json"; string cert = null, certPw = null; string host = "0.0.0.0";
            for (int i = 0; i < args.Length; i++)
                switch (args[i])
                {
                    case "--port": port = int.Parse(args[++i]); break;
                    case "--data": file = args[++i]; break;
                    case "--host": host = args[++i]; break;
                    case "--tls-pfx": cert = args[++i]; break;
                    case "--tls-password": certPw = args[++i]; break;
                    case "--help": Console.WriteLine("NaijaServer [--host 0.0.0.0] [--port 7777] [--data naija_accounts.json] [--tls-pfx cert.pfx --tls-password pw]"); return;
                }
            Hub.Accounts = new Accounts(file);
            X509Certificate2 pfx = cert != null ? X509CertificateLoader.LoadPkcs12FromFile(cert, certPw) : null;
            var listener = new TcpListener(IPAddress.Parse(host), port); listener.Start();
            Console.WriteLine($"Naija Animecs server on {host}:{port} ({(pfx != null ? "TLS" : "plain TCP - passwords are NOT encrypted, use --tls-pfx on the internet")}), {Hub.Accounts.Count} accounts, data: {Path.GetFullPath(file)}");
            _ = Task.Run(async () => { while (true) { await Task.Delay(1000); lock (Hub.Gate) Hub.Tick(); } });
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { lock (Hub.Gate) { Hub.Accounts.Dirty = true; Hub.Accounts.Save(); } };
            while (true)
            {
                var c = await listener.AcceptTcpClientAsync();
                _ = Task.Run(() => Serve(c, pfx));
            }
        }

        static async Task Serve(TcpClient c, X509Certificate2 pfx)
        {
            Session s = null;
            try
            {
                c.NoDelay = true; Stream st = c.GetStream();
                if (pfx != null) { var ssl = new SslStream(st, false); await ssl.AuthenticateAsServerAsync(pfx, false, SslProtocols.Tls12 | SslProtocols.Tls13, false); st = ssl; }
                s = new Session(st, (c.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?");
                lock (Hub.Gate) Hub.Live.Add(s);
                var buf = new List<byte>(256); var one = new byte[4096];
                while (!s.Closed)
                {
                    int n = await st.ReadAsync(one, 0, one.Length); if (n <= 0) break;
                    for (int i = 0; i < n; i++)
                    {
                        if (one[i] != (byte)'\n') { buf.Add(one[i]); if (buf.Count > Wire.MaxLine) throw new InvalidDataException("line too long"); continue; }
                        var line = Encoding.UTF8.GetString(buf.ToArray()); buf.Clear();
                        if (line.Length == 0) continue;
                        JsonObject msg; try { msg = JsonNode.Parse(line) as JsonObject; } catch { msg = null; }
                        if (msg == null) { s.Error("Invalid message"); continue; }
                        lock (Hub.Gate)
                        {
                            s.Last = DateTime.UtcNow;
                            if (!s.RateOk()) { s.Close(); break; }
                            try { Hub.Handle(s, msg); } catch (Exception e) { Console.Error.WriteLine("handler: " + e); s.Error("Server error"); }
                        }
                    }
                }
            }
            catch (Exception) { }
            finally
            {
                if (s != null) lock (Hub.Gate) { Hub.Disconnected(s); }
                try { c.Close(); } catch { }
            }
        }
    }
}
