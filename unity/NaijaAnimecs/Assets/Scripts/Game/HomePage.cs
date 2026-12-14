using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>"Lagos Hub": the village-style home with tappable buildings and the main Battle button.</summary>
    public class HomePage : Page
    {
        public override void Build(RectTransform root, float top, float bottom)
        {
            var save = app.Save;
            // sky + ground backdrop
            var sky = Ui.Img(root, "Sky", new Color(0.12f, 0.14f, 0.36f)); sky.rectTransform.Fill();
            var glow = Ui.Img(root, "Sunset", new Color(0.99f, 0.45f, 0.25f, 0.55f), Sprites.Rounded(60), true);
            glow.rectTransform.TC(0, top + 150, 520, 260);
            var sun = Ui.Img(root, "Sun", Theme.Gold, Sprites.Circle());
            sun.rectTransform.TC(0, top + 205, 110, 110);
            var ground = Ui.Img(root, "Ground", Theme.Panel); ground.rectTransform.Fill(0, 0, 0, 0);
            ground.rectTransform.anchorMin = new Vector2(0, 0); ground.rectTransform.anchorMax = new Vector2(1, 0);
            ground.rectTransform.pivot = new Vector2(0.5f, 0); ground.rectTransform.sizeDelta = new Vector2(0, 560);
            ground.rectTransform.anchoredPosition = Vector2.zero;
            int[] hs = { 90, 140, 70, 170, 110, 150, 80, 120 };
            for (int i = 0; i < hs.Length; i++)
            {
                var b = Ui.Img(root, "Skyline", Theme.PanelDeep);
                b.rectTransform.anchorMin = b.rectTransform.anchorMax = new Vector2(0, 0);
                b.rectTransform.pivot = new Vector2(0, 0);
                b.rectTransform.anchoredPosition = new Vector2(i * 50 - 4, 560 + bottom * 0);
                b.rectTransform.sizeDelta = new Vector2(44, hs[i]);
            }

            // top bar
            var badge = Ui.Box(root, "Player", Theme.PanelDeep, Theme.Ink, 2.5f, 24);
            badge.Root.TL(12, top, 150, 48);
            var face = Ui.Img(badge.Content, "Avatar", Theme.Ally, Sprites.Circle());
            face.rectTransform.TL(4, 4, 36, 36);
            var nm = Ui.Label(badge.Content, save.playerName, 17, Color.white, TextAnchor.MiddleLeft);
            nm.rectTransform.Fill(46, 3, 4, 20);
            var sub = Ui.Label(badge.Content, save.trophies + " trophies", 11, Theme.TextGold, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            sub.rectTransform.Fill(46, 24, 4, 0);
            Resource(root, 170, top + 4, "N", Theme.Naira, save.naira.ToString("N0"), 104);
            Resource(root, 280, top + 4, "G", Theme.Gem, save.gems.ToString("N0"), 98);

            // title
            var title = Ui.Label(root, "LAGOS HUB", 46, Color.white);
            title.rectTransform.TC(0, top + 66, 390, 56);
            var tag = Ui.Label(root, "Rise from Oshodi to Eko Atlantic", 15, Theme.TextGold, TextAnchor.MiddleCenter, false);
            tag.rectTransform.TC(0, top + 120, 390, 22);

            // buildings
            float y0 = top + 160;
            Building(root, "Arena", "Battle a rival", Theme.Red, 20, y0, 170, 140, null, () => app.Go(new BattlePage()));
            Building(root, "Story Road", "Coming soon", Theme.Green, 200, y0, 170, 140, "SOON", () => app.Toast("Story Mode comes in the next milestone"));
            float y1 = y0 + 152;
            Building(root, "Card Vault", Roster.All.Count + " cards", new Color(0.69f, 0.36f, 1f), 20, y1, 110, 120, null, () => app.Go(new DeckPage()));
            Building(root, "Power Lab", "Upgrade boosts", Theme.Hype, 140, y1, 110, 120, "!", () => app.Go(new PowerupPage()));
            Building(root, "Market", "Packs soon", Theme.Gold, 260, y1, 110, 120, "SOON", () => app.Toast("Card packs come in the next milestone"));

            // record strip
            var rec = Ui.Box(root, "Record", Theme.PanelRaised, Theme.Ink, 2.5f, 16);
            rec.Root.TL(20, y1 + 134, 350, 44);
            Ui.Label(rec.Content, $"Wins {save.wins}   ·   Losses {save.losses}   ·   Deck {(Decks.Validate(save.DeckCards()) == null ? "ready" : "needs fixing")}",
                     15, Color.white).rectTransform.Fill();

            // CTA
            var cta = Ui.BtnPrimary(root, "Battle!", () => app.Go(new BattlePage()), 350, 62, 32);
            ((RectTransform)cta.transform).TL(20, y1 + 190, 350, 62);

            // bottom nav
            var nav = Ui.Img(root, "Nav", Theme.PanelDeep, null, false, true);
            nav.rectTransform.anchorMin = new Vector2(0, 0); nav.rectTransform.anchorMax = new Vector2(1, 0);
            nav.rectTransform.pivot = new Vector2(0.5f, 0); nav.rectTransform.sizeDelta = new Vector2(0, 74 + bottom);
            nav.rectTransform.anchoredPosition = Vector2.zero;
            NavTab(nav.transform, 0, "Home", true, () => { });
            NavTab(nav.transform, 1, "Cards", false, () => app.Go(new DeckPage()));
            NavTab(nav.transform, 2, "Powerups", false, () => app.Go(new PowerupPage()));
            NavTab(nav.transform, 3, "Battle", false, () => app.Go(new BattlePage()));
        }

        static void NavTab(Transform nav, int i, string label, bool active, System.Action tap)
        {
            float w = 390f / 4f;
            var box = Ui.Box(nav, "Tab " + label, active ? Theme.Gold : Theme.PanelRaised, active ? Theme.GoldEdge : Theme.Ink, 2.5f, 12);
            box.Root.TL(i * w + 10, 8, w - 20, 54);
            Ui.Tappable(box.Edge, tap);
            Ui.Label(box.Content, label, 14, active ? Theme.TextOnGold : Color.white, TextAnchor.MiddleCenter, false);
        }

        static void Resource(Transform p, float x, float y, string glyph, Color col, string value, float w)
        {
            var pill = Ui.Box(p, "Pill " + glyph, Theme.PanelDeep, Theme.Ink, 2.5f, 20);
            pill.Root.TL(x, y, w, 40);
            var dot = Ui.Img(pill.Content, "Icon", col, Sprites.Circle());
            dot.rectTransform.TL(5, 5, 26, 26);
            Ui.Label(dot.transform, glyph, 14, Theme.TextOnGold, TextAnchor.MiddleCenter, false);
            var v = Ui.Label(pill.Content, value, 17, Color.white, TextAnchor.MiddleLeft);
            v.rectTransform.Fill(36, 0, 4, 0);
        }

        static void Building(Transform p, string name, string sub, Color accent, float x, float y, float w, float h,
                             string badge, System.Action tap)
        {
            var b = Ui.Box(p, "Building: " + name, Theme.PanelRaised, accent, 3f, 18);
            b.Root.TL(x, y, w, h);
            Ui.Tappable(b.Edge, tap);
            var roof = Ui.Img(b.Content, "Roof", accent, Sprites.Rounded(9), true);
            roof.rectTransform.TL(w * 0.19f, h * 0.12f, w * 0.62f, h * 0.28f);
            var wall = Ui.Img(b.Content, "Wall", Theme.PanelDeep);
            wall.rectTransform.TL(w * 0.25f, h * 0.36f, w * 0.50f, h * 0.20f);
            var door = Ui.Img(b.Content, "Door", accent, Sprites.Rounded(5), true);
            door.rectTransform.TL(w * 0.43f, h * 0.43f, w * 0.14f, h * 0.13f);
            var l = Ui.Label(b.Content, name, 17, Color.white);
            l.rectTransform.TL(0, h - 48, w - 6, 24);
            var s = Ui.Label(b.Content, sub, 11, Theme.TextSecondary, TextAnchor.MiddleCenter, false, FontStyle.Bold);
            s.rectTransform.TL(0, h - 26, w - 6, 16);
            if (badge != null)
            {
                var bd = Ui.Box(b.Content, "Badge", Theme.Red, Theme.Ink, 2f, 10);
                bd.Root.TL(w - 56, 6, 48, 20);
                Ui.Label(bd.Content, badge, 11, Color.white, TextAnchor.MiddleCenter, false, FontStyle.Bold);
            }
        }
    }
}
