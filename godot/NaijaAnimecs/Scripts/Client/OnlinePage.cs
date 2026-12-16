using System;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;
using Naija.Net;

namespace Naija.Client
{
    /// <summary>Online hub: log in / register, then quick match (1v1, 2v2, free-for-all) or private rooms with a code.</summary>
    public partial class OnlinePage : Page
    {
        LineEdit user, pass, code, addr; Label status; Control overlay; OnlineMatch pending; bool hooked;
        public override Page Clone() => new OnlinePage();

        public override void _ExitTree() { if (hooked) app.Online.Message -= OnMsg; }

        public override void Build(float top, float bottom)
        {
            Ui.PageBackground(this);
            app.Online.Message += OnMsg; hooked = true;
            Ui.Label(this, "Online", 30, Colors.White, HorizontalAlignment.Left).TL(16, top, 200, Skin.TopBarH);
            if (app.Online.LoggedIn) Lobby(top, bottom); else Account(top, bottom);
            NavBar.Build(this, Tab.Battle, bottom);
        }

        // ------------------------------------------------------------------ log in
        void Account(float top, float bottom)
        {
            float y = top + 62;
            var box = Ui.Panel(this, Skin.Panel, Skin.Ink, 22, 3.5f, true); box.TL(12, y, 366, 372);
            Ui.Label(box, "Log in to play online", 22, Skin.TextGold).TL(0, 14, 366, 32);
            Ui.Paragraph(box, "Your cards, packs and Naira live on the server, so nobody can fake a collection. Your offline save is untouched.", 13, Skin.TextSecondary, HorizontalAlignment.Center).TL(20, 48, 326, 52);
            user = Ui.Input(box, "Username", false); user.TL(20, 108, 326, 44); user.Text = app.Local.authUser ?? "";
            pass = Ui.Input(box, "Password", true); pass.TL(20, 160, 326, 44);
            pass.TextSubmitted += _ => Submit(false);
            Ui.BtnGold(box, "LOG IN", () => Submit(false), 156, 52, 22).TL(20, 214, 156, 52);
            Ui.BtnBlue(box, "REGISTER", () => Submit(true), 156, 52, 20).TL(190, 214, 156, 52);
            status = Ui.Label(box, app.Online.Status, 13, Skin.Red, HorizontalAlignment.Center, false); status.TL(10, 272, 346, 20);
            Ui.Label(box, "Server", 12, Skin.TextSecondary, HorizontalAlignment.Left, false).TL(22, 300, 100, 16);
            addr = Ui.Input(box, "host:port  (tls://host:port for encrypted)", false); addr.TL(20, 318, 326, 40); addr.Text = app.Local.serverAddr;
            addr.TextChanged += t => { app.Local.serverAddr = t.Trim(); };
            addr.FocusExited += () => app.Local.Write();
        }

        void Submit(bool register)
        {
            var u = user.Text.Trim(); if (u.Length < 3) { SetStatus("Pick a username (3-16 letters or digits)"); return; }
            if (pass.Text.Length < 6) { SetStatus("Password needs 6+ characters"); return; }
            app.Local.serverAddr = addr.Text.Trim(); app.Local.Write();
            SetStatus("Connecting..."); app.Online.Login(u, pass.Text, register);
        }
        void SetStatus(string s) { if (status != null && IsInstanceValid(status)) status.Text = s; }

        // ------------------------------------------------------------------ lobby
        void Lobby(float top, float bottom)
        {
            var save = app.Save; float y = top + 62;
            var strip = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 18, 3f, true); strip.TL(12, y, 366, 64);
            Ui.Label(strip, app.Online.Username, 20, Colors.White, HorizontalAlignment.Left).TL(16, 6, 190, 28);
            Ui.Label(strip, $"{save.trophies} trophies  ·  {save.wins}W {save.losses}L", 13, Skin.TextGold, HorizontalAlignment.Left, false).TL(16, 36, 220, 20);
            Ui.BtnBlue(strip, "Log out", () => { app.Online.Logout(); app.Go(new OnlinePage()); }, 92, 38, 14).TR(10, 13, 92, 38);
            y += 76;

            string deckErr = Naija.Core.Decks.Validate(save.DeckCards(), save.Owned());
            if (deckErr != null)
            {
                var warn = Ui.Panel(this, Skin.Hex("#5A2A2A"), Skin.Red, 14, 2.5f, false); warn.TL(12, y, 366, 52);
                Ui.Paragraph(warn, "Deck not ready: " + deckErr, 13, Colors.White, HorizontalAlignment.Center).TL(10, 6, 346, 40); y += 60;
            }

            Ui.Label(this, "QUICK MATCH", 16, Skin.TextSecondary, HorizontalAlignment.Left, false).TL(18, y, 200, 22); y += 24;
            Mode(y, "1v1", "DUEL", "You vs one rival", deckErr == null); y += 66;
            Mode(y, "2v2", "TEAM BATTLE", "You + partner vs two", deckErr == null); y += 66;
            Mode(y, "free-for-all", "FREE FOR ALL", "Four players, last one standing", deckErr == null); y += 74;

            Ui.Label(this, "PLAY WITH FRIENDS", 16, Skin.TextSecondary, HorizontalAlignment.Left, false).TL(18, y, 240, 22); y += 24;
            var row = Ui.Panel(this, Skin.Panel, Skin.Ink, 18, 3f, true); row.TL(12, y, 366, 118);
            Ui.BtnGold(row, "CREATE ROOM", () => ChooseRoomMode(), 160, 48, 17).TL(12, 12, 160, 48);
            code = Ui.Input(row, "CODE", false); code.TL(190, 14, 90, 44); code.MaxLength = 4;
            Ui.BtnBlue(row, "JOIN", () => { if (code.Text.Trim().Length == 4) app.Online.Client.Send(new JsonObject { ["t"] = "join_room", ["code"] = code.Text.Trim().ToUpperInvariant() }); }, 66, 44, 16).TL(288, 14, 66, 44);
            Ui.Paragraph(row, "Rated matches (2+ real players) pay Naira and trophies. Games with bots are practice.", 12, Skin.TextSecondary).TL(14, 70, 340, 40);
        }

        void Mode(float y, string key, string title, string sub, bool enabled)
        {
            var p = Ui.Panel(this, Skin.PanelRaised, Skin.Ink, 16, 3f, true); p.TL(12, y, 366, 58);
            Ui.Label(p, title, 20, Colors.White, HorizontalAlignment.Left).TL(16, 4, 200, 28);
            Ui.Label(p, sub, 12, Skin.TextSecondary, HorizontalAlignment.Left, false).TL(16, 32, 220, 18);
            if (enabled) Ui.BtnGold(p, "PLAY", () => { app.Online.Client.Send(new JsonObject { ["t"] = "quick", ["mode"] = key }); Searching(key, 1, key == "1v1" ? 2 : 4); }, 96, 42, 18).TR(8, 8, 96, 42);
            else Ui.BtnDisabled(p, "PLAY", 96, 42, 18).TR(8, 8, 96, 42);
        }

        void ChooseRoomMode()
        {
            var scrim = Ui.Rect(app.Overlay, new Color(0, 0, 0, 0.7f)); scrim.Fill(); scrim.MouseFilter = MouseFilterEnum.Stop;
            Ui.Tappable(scrim, scrim.QueueFree, false);
            var box = Ui.Panel(scrim, Skin.Panel, Skin.Gold, 22, 3.5f, true); box.Center(320, 270, 0, 0);
            Ui.Label(box, "Room mode", 26, Colors.White).TL(0, 14, 320, 34);
            foreach (var (i, key, label) in new[] { (0, "1v1", "DUEL (2 players)"), (1, "2v2", "TEAM BATTLE (4)"), (2, "free-for-all", "FREE FOR ALL (4)") })
                Ui.BtnBlue(box, label, () => { scrim.QueueFree(); app.Online.Client.Send(new JsonObject { ["t"] = "create_room", ["mode"] = key }); }, 270, 52, 19).TL(25, 62 + i * 62, 270, 52);
        }

        // ------------------------------------------------------------------ waiting overlays
        Label waitLabel;
        void Searching(string key, int have, int need)
        {
            ClearOverlay();
            overlay = Ui.Rect(app.Overlay, new Color(0, 0, 0, 0.78f)); overlay.Fill(); overlay.MouseFilter = MouseFilterEnum.Stop;
            var box = Ui.Panel(overlay, Skin.Panel, Skin.Gold, 22, 3.5f, true); box.Center(330, 290, 0, 0);
            Ui.Label(box, "Finding a match...", 26, Skin.TextGold).TL(0, 16, 330, 34);
            Ui.Label(box, key == "1v1" ? "Duel" : key == "2v2" ? "Team battle" : "Free for all", 16, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, 54, 330, 22);
            waitLabel = Ui.Label(box, have + " / " + need + " players", 22, Colors.White); waitLabel.TL(0, 90, 330, 30);
            Ui.Paragraph(box, "Bots join automatically after about 12 seconds so you are never stuck waiting.", 13, Skin.TextSecondary, HorizontalAlignment.Center).TL(24, 128, 282, 40);
            Ui.BtnGold(box, "PLAY VS BOTS NOW", () => app.Online.Client.Send(new JsonObject { ["t"] = "queue_bots" }), 270, 48, 17).TL(30, 178, 270, 48);
            Ui.BtnBlue(box, "Cancel", () => { app.Online.Client.Send(new JsonObject { ["t"] = "cancel" }); ClearOverlay(); }, 130, 40, 16).TL(100, 236, 130, 40);
        }

        void RoomView(JsonObject m)
        {
            ClearOverlay();
            bool host = (bool)m["host"]; string c = (string)m["code"]; var names = m["players"].AsArray().Select(x => (string)x).ToList(); int need = (int)m["need"];
            overlay = Ui.Rect(app.Overlay, new Color(0, 0, 0, 0.78f)); overlay.Fill(); overlay.MouseFilter = MouseFilterEnum.Stop;
            var box = Ui.Panel(overlay, Skin.Panel, Skin.Gold, 22, 3.5f, true); box.Center(340, 410, 0, 0);
            Ui.Label(box, "Room code", 18, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, 14, 340, 24);
            Ui.Label(box, c, 56, Skin.TextGold).TL(0, 34, 340, 70);
            Ui.Label(box, "Tell your friends to enter this code under Play With Friends", 12, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, 106, 340, 18);
            for (int i = 0; i < need; i++)
            {
                var slot = Ui.Panel(box, Skin.PanelDeep, i < names.Count ? Skin.Green : Skin.Ink, 12, 2.5f, false); slot.TL(30, 136 + i * 42, 280, 36);
                Ui.Label(slot, i < names.Count ? names[i] : "waiting...", 16, i < names.Count ? Colors.White : Skin.TextSecondary, HorizontalAlignment.Left, false).TL(14, 4, 250, 28);
            }
            float by = 136 + need * 42 + 12;
            if (host) Ui.BtnGold(box, names.Count < need ? "START (bots fill empty seats)" : "START", () => app.Online.Client.Send(new JsonObject { ["t"] = "start_room" }), 290, 50, 16).TL(25, by, 290, 50);
            else Ui.Label(box, "Waiting for the host to start...", 15, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, by + 12, 340, 22);
            Ui.BtnBlue(box, "Leave", () => { app.Online.Client.Send(new JsonObject { ["t"] = "leave" }); ClearOverlay(); }, 120, 38, 15).TL(110, by + 58, 120, 38);
        }

        void ClearOverlay() { if (overlay != null && IsInstanceValid(overlay)) overlay.QueueFree(); overlay = null; waitLabel = null; }

        // ------------------------------------------------------------------ server messages
        void OnMsg(JsonObject m)
        {
            if (!IsInstanceValid(this)) return;
            switch ((string)m["t"])
            {
                case "auth": app.Go(new OnlinePage()); break;
                case "_connfail": SetStatus(app.Online.Status); break;
                case "error": SetStatus((string)m["msg"]); break;
                case "queue": if (waitLabel != null && IsInstanceValid(waitLabel)) waitLabel.Text = (int)m["have"] + " / " + (int)m["need"] + " players"; break;
                case "room": RoomView(m); break;
                case "left": ClearOverlay(); break;
                case "start":
                    pending = new OnlineMatch(app.Online) { Seat = (int)m["seat"], Mode = (string)m["mode"], Rated = (bool)m["rated"], TurnSecs = (double)m["turnSecs"] }; break;
                case "state":
                    if (pending != null) { pending.FirstState = m; pending.Note(m); var mt = pending; pending = null; ClearOverlay(); app.Go(new BattlePage(mt)); }
                    break;
            }
        }
    }
}
