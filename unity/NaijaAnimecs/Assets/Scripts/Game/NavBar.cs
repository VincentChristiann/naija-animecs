using System;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    public enum Tab { Shop, Cards, Battle, Lab, Story }

    /// <summary>
    /// Bottom navigation: five destinations, Battle in the middle and raised (Clash Royale layout, thumb zone).
    /// Red pips mark reasons to visit and clear after the visit.
    /// </summary>
    public static class NavBar
    {
        public static float Height(float bottomInset) => Theme.NavH + bottomInset;

        public static RectTransform Build(Transform parent, Tab active, float bottomInset)
        {
            var app = App.I;
            var bar = Ui.Img(parent, "NavBar", Theme.Hex("#101C52"), Sprites.Vertical(), false, true);
            bar.color = Theme.Hex("#1F3485");
            var rt = bar.rectTransform;
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(1, 0); rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(0, Height(bottomInset)); rt.anchoredPosition = Vector2.zero;
            var edge = Ui.Img(bar.transform, "TopEdge", Theme.Ink);
            edge.rectTransform.anchorMin = new Vector2(0, 1); edge.rectTransform.anchorMax = new Vector2(1, 1);
            edge.rectTransform.pivot = new Vector2(0.5f, 1); edge.rectTransform.sizeDelta = new Vector2(0, 3);
            var hi = Ui.Img(bar.transform, "TopLight", new Color(1, 1, 1, 0.14f));
            hi.rectTransform.anchorMin = new Vector2(0, 1); hi.rectTransform.anchorMax = new Vector2(1, 1);
            hi.rectTransform.pivot = new Vector2(0.5f, 1); hi.rectTransform.sizeDelta = new Vector2(0, 2); hi.rectTransform.anchoredPosition = new Vector2(0, -3);

            var content = Ui.Node(bar.transform, "Tabs");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = new Vector2(0, Theme.NavH); content.anchoredPosition = Vector2.zero;

            AddTab(content, Tab.Shop, "SHOP", "nav_shop", 0, active, () => app.Go(new ShopPage()), ShopPip(app.Save));
            AddTab(content, Tab.Cards, "CARDS", "nav_cards", 1, active, () => app.Go(new DeckPage()), DeckPip(app.Save));
            AddTab(content, Tab.Battle, "BATTLE", "nav_battle", 2, active, () => app.Go(new HomePage()), false);
            AddTab(content, Tab.Lab, "LAB", "nav_lab", 3, active, () => app.Go(new PowerupPage()), LabPip(app.Save));
            AddTab(content, Tab.Story, "STORY", "nav_story", 4, active, () => app.Toast("Story Mode is coming in the next update"), false, locked: true);
            return rt;
        }

        // ---- pips (reasons to visit) ----
        public static bool ShopPip(SaveData s) => s.FreePackReady || !s.seenShop;
        public static bool DeckPip(SaveData s) => Decks.Validate(s.DeckCards(), s.Owned()) != null;
        public static bool LabPip(SaveData s)
        {
            foreach (var d in Powerups.All)
            {
                int lvl = s.PowerupLvl(d.Id);
                if (lvl < PowerupDef.MaxLevel && s.naira >= PowerupDef.UpgradeCost(lvl)) return true;
            }
            return false;
        }

        static void AddTab(RectTransform bar, Tab tab, string label, string icon, int index, Tab active, Action onTap, bool pip, bool locked = false)
        {
            float w = Theme.RefW / 5f;
            bool on = tab == active;
            bool center = tab == Tab.Battle;
            var slot = Ui.Node(bar, "Tab " + label);
            slot.TL(index * w, 0, w, Theme.NavH);

            if (center)
            {
                // raised gold button that pokes above the bar
                var pad = Ui.Box(slot, "Battle", on ? Theme.Gold : Theme.Hex("#E0A21F"), Theme.Ink, 3.5f, 20);
                pad.Root.TL((w - 70) / 2f, -22, 70, 74);
                var ic = Ui.Icon(pad.Content, icon, 52);
                ic.rectTransform.TL(5, 4, 52, 52);
                Ui.Tappable(pad.Edge, onTap);
                Ui.Label(slot, label, 14, Color.white).rectTransform.TL(0, 54, w, 22);
                if (!on) Anim.Pulse(pad.Root, 0.03f, 2.2f);
                return;
            }

            if (on)
            {
                var glow = Ui.Box(slot, "Active", Theme.Hex("#3A5BC7"), Theme.Ink, 2.5f, 16);
                glow.Root.TL(6, 6, w - 12, Theme.NavH - 12);
            }
            var tap = Ui.Img(slot, "Hit", new Color(0, 0, 0, 0.001f), null, false, true);
            tap.rectTransform.Fill();
            Ui.Tappable(tap, onTap, false);
            float s = on ? 46f : 40f;
            var icn = Ui.Icon(slot, icon, s);
            icn.rectTransform.TL((w - s) / 2f, on ? 8 : 12, s, s);
            if (locked) icn.color = new Color(1, 1, 1, 0.55f);
            var l = Ui.Label(slot, label, 12, on ? Theme.TextGold : (locked ? new Color(1, 1, 1, 0.55f) : Color.white));
            l.rectTransform.TL(0, 56, w, 20);
            if (pip && !on) Ui.Pip(slot, w - 28, 6, "!");
        }
    }
}
