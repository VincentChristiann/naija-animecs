using System;
using Godot;

namespace Naija.Client
{
    /// <summary>Test hooks: NAIJA_PAGE picks the first screen, NAIJA_SHOT saves a screenshot and quits (used for visual checks).</summary>
    public static class Demo
    {
        public static void Open(App app, string which)
        {
            var sd = System.Environment.GetEnvironmentVariable("NAIJA_STORY_DONE");   // test hook: pretend the first N chapters are cleared
            if (!string.IsNullOrEmpty(sd)) { app.Save.storyDone.Clear(); for (int i = 1; i <= int.Parse(sd); i++) app.Save.storyDone.Add(i); }
            var parts = which.Split(':'); string key = parts[0];
            if (key != "tutorial") app.Save.seenTutorial = true;
            switch (key)
            {
                case "shop":
                    var sp = new ShopPage(); app.Go(sp);
                    if (parts.Length > 1 && (parts[1] == "free" || parts[1] == "starter")) { sp.DemoStarter = parts[1] == "starter"; Ceremony(app, sp, parts.Length > 2 ? int.Parse(parts[2]) : 1); }
                    break;
                case "cards":
                    var dp = new DeckPage(); app.Go(dp);
                    if (parts.Length > 1) dp.DemoSheet(parts[1]);
                    break;
                case "lab": app.Go(new PowerupPage()); break;
                case "home" when parts.Length > 1 && parts[1] == "starter":   // test hook: a player who has just opened the Starter Pack
                    app.Save.starterClaimed = true; app.Save.StartFreePackTimer();
                    foreach (var id in Naija.Core.Packs.OpenStarter(new System.Random(4)).Cards) app.Save.AddCard(id);
                    app.Save.TopUpDeck(); app.Go(new HomePage()); break;
                case "online": OnlineDemo(app); break;
                case "settings": app.Go(new HomePage()); SettingsOverlay.Show(app); break;
                case "tutorial": app.Save.seenTutorial = false; app.Go(new BattlePage()); TutorialTaps(app, parts.Length > 1 ? int.Parse(parts[1]) : 0); break;
                case "story":
                    var st = new StoryPage(); app.Go(st);
                    if (parts.Length > 2 && parts[1] == "brief") st.DemoBrief(int.Parse(parts[2]));
                    if (parts.Length > 2 && (parts[1] == "dlg" || parts[1] == "outro")) st.DemoDialogue(int.Parse(parts[2]), parts[1] == "outro");
                    if (parts.Length > 3 && parts[1] == "dlg") StoryTaps(app, int.Parse(parts[3]));
                    break;
                case "battle":
                    // battle[:deploy|hand|sheet|round]   or   battle:story:<chapter>[:deploy|round|win|lose]
                    bool story = parts.Length > 2 && parts[1] == "story";
                    var bp = story ? new BattlePage(Naija.Core.Story.Get(int.Parse(parts[2]))) : new BattlePage(); app.Go(bp);
                    string what = story ? (parts.Length > 3 ? parts[3] : null) : (parts.Length > 1 ? parts[1] : null);
                    if (what != null) BattleDemo(app, bp, what);
                    break;
                default: app.Go(new HomePage()); break;
            }
        }

        static async void Ceremony(App app, ShopPage sp, int taps)
        {
            await app.Wait(0.3f); if (sp.DemoStarter) sp.DemoOpenStarter(); else sp.DemoOpenFree();
            await app.Wait(0.5f);
            for (int i = 0; i < taps; i++) { sp.Ceremony.OnTap(); await app.Wait(1.3f); }
        }

        /// <summary>Test hook: NAIJA_LOGIN=user:pw[:new] NAIJA_SERVER=host:port NAIJA_AFTER=quick|bots|room:1v1|shop|lab</summary>
        static async void OnlineDemo(App app)
        {
            var login = System.Environment.GetEnvironmentVariable("NAIJA_LOGIN");
            var srv = System.Environment.GetEnvironmentVariable("NAIJA_SERVER"); if (!string.IsNullOrEmpty(srv)) app.Local.serverAddr = srv;
            app.Go(new OnlinePage());
            if (string.IsNullOrEmpty(login)) return;
            var p = login.Split(':'); app.Online.Login(p[0], p[1], p.Length > 2);
            await app.Wait(2.0f);
            var after = System.Environment.GetEnvironmentVariable("NAIJA_AFTER") ?? "";
            var c = app.Online.Client;
            if (System.Environment.GetEnvironmentVariable("NAIJA_AUTOPLAY") == "1") AutoWhenBattle(app);
            if (after == "quick") c.Send(new System.Text.Json.Nodes.JsonObject { ["t"] = "quick", ["mode"] = "1v1" });
            else if (after == "bots") { c.Send(new System.Text.Json.Nodes.JsonObject { ["t"] = "quick", ["mode"] = "1v1" }); await app.Wait(0.4f); c.Send(new System.Text.Json.Nodes.JsonObject { ["t"] = "queue_bots" }); }
            else if (after.StartsWith("room:")) c.Send(new System.Text.Json.Nodes.JsonObject { ["t"] = "create_room", ["mode"] = after.Substring(5) });
            else if (after == "shop") app.Go(new ShopPage());
            else if (after == "lab") app.Go(new PowerupPage());
            else if (after == "shopfree") { var sp = new ShopPage(); app.Go(sp); await app.Wait(0.5f); sp.DemoOpenFree(); }
        }

        static async void AutoWhenBattle(App app)
        {
            for (int i = 0; i < 400; i++)
            {
                await app.Wait(0.25f);
                foreach (var c in app.GetChildren()) foreach (var d in c.GetChildren()) if (d is BattlePage bp) { bp.DemoAuto(); return; }
            }
        }

        static async void TutorialTaps(App app, int n)
        {
            await app.Wait(1.2f);
            for (int i = 0; i < n; i++) { Tutorial.DemoAdvance?.Invoke(); await app.Wait(0.5f); }
        }

        static async void StoryTaps(App app, int n, float first = 0.6f)
        {
            await app.Wait(first);
            for (int i = 0; i < n; i++)
            {
                foreach (var d in app.Overlay.GetChildren()) if (d is Dialogue dl) dl.DemoTap();
                await app.Wait(0.7f);
            }
        }

        static async void BattleDemo(App app, BattlePage bp, string what)
        {
            await app.Wait(0.3f);
            if (what == "win" || what == "lose") { bp.DemoFinish(what == "win"); if (what == "win") StoryTaps(app, 12, 3.4f); return; }
            if (what == "deploy") bp.DemoPlay();
            else if (what == "hand") bp.DemoSelectHand();
            else if (what == "sheet") { bp.DemoPlay(); await app.Wait(0.4f); bp.DemoOpenSheet(); }
            else if (what == "round") bp.DemoBotRound();
        }

        static void Dump(Node n)
        {
            if (n is Label l && l.AutowrapMode != TextServer.AutowrapMode.Off)
                GD.Print("WRAP '", l.Text.Substring(0, Math.Min(20, l.Text.Length)), "' size=", l.Size, " lines=", l.GetLineCount(), " mode=", l.AutowrapMode);
            foreach (var c in n.GetChildren()) Dump(c);
        }

        public static async void Capture(App app, string path)
        {
            float wait = float.TryParse(System.Environment.GetEnvironmentVariable("NAIJA_WAIT"), out var w) ? w : 1.0f;
            await app.Wait(wait);
            if (System.Environment.GetEnvironmentVariable("NAIJA_DEBUG") == "1") Dump(app);
            app.GetViewport().GetTexture().GetImage().SavePng(path);
            app.GetTree().Quit();
        }
    }
}
