using System;
using Godot;
using Naija.Core;

namespace Naija.Client
{
    public enum Tab { Shop, Cards, Battle, Lab, Story }

    /// <summary>Bottom navigation: five destinations, Battle in the middle and raised. Red pips mark reasons to visit.</summary>
    public static class NavBar
    {
        public static float Height(float bottomInset) => Skin.NavH + bottomInset;

        public static Control Build(Node parent, Tab active, float bottomInset)
        {
            var app = App.I;
            var bar = Ui.Panel(parent, Hex("#1F3485"), null, 0, 0, false);
            bar.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
            bar.OffsetTop = -Height(bottomInset); bar.OffsetBottom = 0; bar.OffsetLeft = 0; bar.OffsetRight = 0;
            var top = Ui.Rect(bar, Skin.Ink); top.SetAnchorsPreset(Control.LayoutPreset.TopWide); top.OffsetBottom = 3;
            var hi = Ui.Rect(bar, new Color(1, 1, 1, 0.14f)); hi.SetAnchorsPreset(Control.LayoutPreset.TopWide); hi.OffsetTop = 3; hi.OffsetBottom = 5;

            var tabs = Ui.Node(bar, "Tabs"); tabs.SetAnchorsPreset(Control.LayoutPreset.TopWide); tabs.OffsetBottom = Skin.NavH; tabs.OffsetLeft = 0; tabs.OffsetRight = 0;
            AddTab(tabs, Tab.Shop, "SHOP", "nav_shop", 0, active, () => app.Go(new ShopPage()), ShopPip(app.Save));
            AddTab(tabs, Tab.Cards, "CARDS", "nav_cards", 1, active, () => app.Go(new DeckPage()), DeckPip(app.Save));
            AddTab(tabs, Tab.Battle, "BATTLE", "nav_battle", 2, active, () => app.Go(new HomePage()), false);
            AddTab(tabs, Tab.Lab, "LAB", "nav_lab", 3, active, () => app.Go(new PowerupPage()), LabPip(app.Save));
            AddTab(tabs, Tab.Story, "STORY", "nav_story", 4, active, () => { if (app.Online.LoggedIn) app.Toast("Story mode is played offline. Log out of Online to play it."); else app.Go(new StoryPage()); }, StoryPip(app.Local));
            return bar;
        }

        static Color Hex(string h) => Skin.Hex(h);

        public static bool ShopPip(SaveData s) => s.FreePackReady || !s.seenShop;
        public static bool StoryPip(SaveData s) => s.storyDone.Count == 0;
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

        static void AddTab(Control bar, Tab tab, string label, string icon, int index, Tab active, Action onTap, bool pip, bool locked = false)
        {
            float w = Skin.W / 5f;
            bool on = tab == active, center = tab == Tab.Battle;
            var slot = Ui.Node(bar, "Tab " + label); slot.TL(index * w, 0, w, Skin.NavH);
            if (center)
            {
                var pad = Ui.Panel(slot, on ? Skin.Gold : Hex("#E0A21F"), Skin.Ink, 20, 3.5f, true); pad.TL((w - 70) / 2f, -24, 70, 76);
                Ui.Icon(pad, icon, 54).TL(8, 6, 54, 54);
                Ui.Tappable(pad, onTap);
                Ui.Label(slot, label, 14, Colors.White).TL(0, 54, w, 22);
                if (!on) Anim.Pulse(pad, 0.03f, 2.2f);
                return;
            }
            if (on) Ui.Panel(slot, Hex("#3A5BC7"), Skin.Ink, 16, 2.5f, false).TL(6, 6, w - 12, Skin.NavH - 12);
            var hit = Ui.Node(slot, "Hit"); hit.Fill(); Ui.Tappable(hit, onTap, false);
            float s = on ? 46f : 40f;
            var icn = Ui.Icon(slot, icon, s); icn.TL((w - s) / 2f, on ? 8 : 12, s, s);
            if (locked) icn.Modulate = new Color(1, 1, 1, 0.55f);
            Ui.Label(slot, label, 12, on ? Skin.TextGold : (locked ? new Color(1, 1, 1, 0.55f) : Colors.White)).TL(0, 56, w, 20);
            if (pip && !on) Ui.Pip(slot, w - 28, 6, "!");
        }
    }
}
