using System;
using Godot;

namespace Naija.Client
{
    /// <summary>Test hooks: NAIJA_PAGE picks the first screen, NAIJA_SHOT saves a screenshot and quits (used for visual checks).</summary>
    public static class Demo
    {
        public static void Open(App app, string which)
        {
            var parts = which.Split(':'); string key = parts[0];
            switch (key)
            {
                case "shop":
                    var sp = new ShopPage(); app.Go(sp);
                    if (parts.Length > 1 && parts[1] == "free") Ceremony(app, sp, parts.Length > 2 ? int.Parse(parts[2]) : 1);
                    break;
                case "cards":
                    var dp = new DeckPage(); app.Go(dp);
                    if (parts.Length > 1) dp.DemoSheet(parts[1]);
                    break;
                case "lab": app.Go(new PowerupPage()); break;
                case "battle":
                    var bp = new BattlePage(); app.Go(bp);
                    if (parts.Length > 1) BattleDemo(app, bp, parts[1]);
                    break;
                default: app.Go(new HomePage()); break;
            }
        }

        static async void Ceremony(App app, ShopPage sp, int taps)
        {
            await app.Wait(0.3f); sp.DemoOpenFree();
            await app.Wait(0.5f);
            for (int i = 0; i < taps; i++) { sp.Ceremony.OnTap(); await app.Wait(1.3f); }
        }

        static async void BattleDemo(App app, BattlePage bp, string what)
        {
            await app.Wait(0.3f);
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
