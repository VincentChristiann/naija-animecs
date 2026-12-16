using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Naija.Client;
using Naija.Core;

namespace Naija.Net
{
    /// <summary>
    /// Connection + account state for online play. While logged in, <see cref="Profile"/> (a mirror of the server's
    /// profile) replaces the offline save everywhere (App.Save). Collection, currency and levels only change when the
    /// server says so; decks and loadouts are pushed to the server, which validates them.
    /// </summary>
    public sealed class Online
    {
        readonly App app; public readonly NetClient Client = new();
        public SaveData Profile; public string Username;
        public bool LoggedIn => Profile != null;
        /// <summary>Every server message after default handling (pages subscribe while visible).</summary>
        public event Action<JsonObject> Message;
        public string Status = "";          // last connection problem, shown on the account screen
        bool connecting; string pushed = "";
        static readonly JsonSerializerOptions Opt = new() { IncludeFields = true };

        public Online(App a) { app = a; }

        // ------------------------------------------------------------------ connection
        public void EnsureConnected(Action<string> then)
        {
            if (Client.Connected) { then(null); return; }
            if (connecting) return;
            connecting = true; Status = "Connecting...";
            Client.Connect(app.Local.serverAddr, err => Callable.From(() =>
            {
                connecting = false; Status = err == null ? "" : "Can't reach the server: " + err; then(err == null ? null : Status);
            }).CallDeferred());
        }

        /// <summary>At startup: silently sign back in with the saved token.</summary>
        public void TryResume()
        {
            var l = app.Local; if (string.IsNullOrEmpty(l.authToken)) return;
            EnsureConnected(err => { if (err == null) Client.Send(new JsonObject { ["t"] = "resume", ["token"] = l.authToken }); });
        }

        public void Login(string user, string pw, bool register)
            => EnsureConnected(err =>
            {
                if (err != null) { app.Toast(err); Message?.Invoke(new JsonObject { ["t"] = "_connfail" }); return; }
                Client.Send(new JsonObject { ["t"] = register ? "register" : "login", ["username"] = user, ["password"] = pw });
            });

        public void Logout()
        {
            Client.Send(new JsonObject { ["t"] = "logout" });
            Drop(); app.Local.authToken = null; app.Local.authUser = null; app.Local.Write();
        }

        void Drop() { Profile = null; Username = null; pushed = ""; }

        // ------------------------------------------------------------------ message pump (called by App every frame)
        public void Pump() => Client.Poll(Handle);

        void Handle(JsonObject m)
        {
            string t = (string)m["t"];
            switch (t)
            {
                case "_closed": Drop(); Status = "Disconnected from the server"; app.Toast("Disconnected from the server"); break;
                case "auth":
                    Username = (string)m["username"]; app.Local.authToken = (string)m["token"]; app.Local.authUser = Username; app.Local.Write();
                    SetProfile(m["profile"]); break;
                case "authfail": app.Local.authToken = null; app.Local.Write(); break;
                case "loggedout": Drop(); break;
                case "profile": case "pack": case "sold": case "over": if (m["profile"] != null) SetProfile(m["profile"]); break;
                case "error": app.Toast((string)m["msg"]); break;
                case "notice": app.Toast((string)m["msg"]); break;
            }
            Message?.Invoke(m);
        }

        void SetProfile(JsonNode node)
        {
            var p = JsonSerializer.Deserialize<SaveData>(node.ToJsonString(), Opt);
            var l = app.Local;
            p.musicVol = l.musicVol; p.sfxVol = l.sfxVol; p.muted = l.muted; p.seenTutorial = l.seenTutorial; p.serverAddr = l.serverAddr;
            p.OnWrite = PushWrite;
            Profile = p;
            pushed = Sig(p);
        }

        static string Sig(SaveData p) => string.Join(",", p.deck) + "|" + string.Join(",", p.equipped);

        /// <summary>SaveData.Write() on the online profile: settings go to the local file, deck/loadout changes go to the server.</summary>
        void PushWrite()
        {
            var p = Profile; if (p == null) return;
            var l = app.Local; l.musicVol = p.musicVol; l.sfxVol = p.sfxVol; l.muted = p.muted; l.seenTutorial = p.seenTutorial; l.Write();
            var sig = Sig(p); if (sig == pushed) return; pushed = sig;
            Client.Send(new JsonObject { ["t"] = "set_deck", ["deck"] = new JsonArray(p.deck.Select(x => (JsonNode)x).ToArray()) });
            Client.Send(new JsonObject { ["t"] = "set_equipped", ["equipped"] = new JsonArray(p.equipped.Select(x => (JsonNode)x).ToArray()) });
        }

        // ------------------------------------------------------------------ server-side shop / lab
        public void BuyPack(string pack) => Client.Send(new JsonObject { ["t"] = "buy_pack", ["pack"] = pack });
        public void BuyCard(string id) => Client.Send(new JsonObject { ["t"] = "buy_card", ["id"] = id });
        public void SellExtras() => Client.Send(new JsonObject { ["t"] = "sell_extras" });
        public void Upgrade(string id) => Client.Send(new JsonObject { ["t"] = "upgrade", ["id"] = id });
    }
}
