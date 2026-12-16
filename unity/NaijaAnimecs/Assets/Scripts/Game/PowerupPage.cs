using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// Lab tab: the three powerups you take into battle (loadout panel on top, tap a slot to unequip) and one row per
    /// powerup to upgrade with Naira or equip. Powerups are single-use and fired with Hype, so each row shows its Hype cost.
    /// </summary>
    public class PowerupPage : Page
    {
        RectTransform root, loadoutHost, list;
        Chrome.Header head;
        float top, bottom;

        const float LoadoutY = 48f, LoadoutH = 118f;

        public static string Describe(PowerupDef d, int level)
        {
            var e = d.EffectsAt(level)[0];
            switch (e.Kind)
            {
                case EffectKind.Heal: return $"Heal your team for {e.Amount}.";
                case EffectKind.Shield: return $"Give your team {e.Amount} shield.";
                case EffectKind.Energy: return $"Gain {e.Amount} Vibes now.";
                case EffectKind.Draw: return $"Draw {e.Amount} cards.";
                case EffectKind.Burn: return $"Burn all enemies for {e.Amount} x {e.Duration} turns.";
                case EffectKind.TrueDamage: return $"{e.Amount} true damage to all enemies.";
                case EffectKind.Refresh: return "One fighter that already acted acts again.";
                default: return d.Blurb;
            }
        }

        public override void Build(RectTransform r, float t, float b)
        {
            root = r; top = t; bottom = b;
            Ui.PageBackground(root);

            list = Ui.ScrollArea(root, top + LoadoutY + LoadoutH + 8, NavBar.Height(bottom) + 4, out var scroll);
            var vl = list.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 10; vl.padding = new RectOffset(12, 12, 4, 16);
            vl.childControlWidth = true; vl.childControlHeight = true; vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;
            list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            head = Chrome.TopBar(root, top, "LAB", true, false);
            loadoutHost = Ui.Node(root, "LoadoutHost");
            loadoutHost.TL(12, top + LoadoutY, 366, LoadoutH);

            Refresh();
            NavBar.Build(root, Tab.Lab, bottom);
        }

        void Refresh()
        {
            Loadout();
            Ui.Clear(list);
            foreach (var d in Powerups.All) Row(d);
            Chrome.Sync(head);
        }

        // ------------------------------------------------------------------ loadout
        void Loadout()
        {
            var save = app.Save;
            Ui.Clear(loadoutHost);
            var panel = Ui.Box(loadoutHost, "Loadout", Theme.Panel, Theme.Ink, 3f, 18);
            panel.Root.TL(0, 0, 366, LoadoutH);
            Ui.Label(panel.Content, "BATTLE LOADOUT", 18, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(12, 3, 190, 24);
            Ui.Label(panel.Content, $"{save.equipped.Count}/{Game.MaxPowerups}  ·  single-use, fired with Hype", 11,
                Theme.TextSecondary, TextAnchor.MiddleRight, false).rectTransform.TL(150, 7, 204, 18);

            const float w = 108f, gap = 9f;
            for (int i = 0; i < Game.MaxPowerups; i++)
            {
                float x = 12 + i * (w + gap);
                bool filled = i < save.equipped.Count && Powerups.TryGet(save.equipped[i], out _);
                if (filled)
                {
                    var d = Powerups.Get(save.equipped[i]);
                    var slot = Ui.Box(panel.Content, "Slot " + d.Name, Theme.PanelRaised, Theme.Gold, 2.5f, 14);
                    slot.Root.TL(x, 30, w, 80);
                    Ui.Icon(slot.Content, "pu_" + d.Id, 44).rectTransform.TC(0, 3, 44, 44);
                    var nm = Ui.Label(slot.Content, d.Name, 12, Color.white, TextAnchor.MiddleCenter, false);
                    nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 8; nm.resizeTextMaxSize = 12;
                    nm.rectTransform.TL(2, 49, w - 10, 16);
                    Ui.Label(slot.Content, "LV " + save.PowerupLvl(d.Id), 10, Theme.TextGold, TextAnchor.MiddleCenter, false)
                        .rectTransform.TL(2, 63, w - 10, 12);
                    var id = d.Id;
                    Ui.Tappable(slot.Edge, () => Unequip(id));
                }
                else
                {
                    var slot = Ui.Box(panel.Content, "Empty slot", Theme.PanelDeep, Theme.Hex("#3A5BC7"), 2.5f, 14);
                    slot.Root.TL(x, 30, w, 80);
                    Ui.Label(slot.Content, "+", 34, Theme.Hex("#5C6A9E"), TextAnchor.MiddleCenter, false).rectTransform.TL(0, 8, w - 6, 40);
                    Ui.Label(slot.Content, "EMPTY", 11, Theme.Hex("#5C6A9E"), TextAnchor.MiddleCenter, false).rectTransform.TL(0, 52, w - 6, 16);
                }
            }
        }

        // ------------------------------------------------------------------ rows
        void Row(PowerupDef d)
        {
            var save = app.Save;
            int lvl = save.PowerupLvl(d.Id);
            bool on = save.equipped.Contains(d.Id);
            var row = Ui.Box(list, "Row " + d.Name, Theme.Panel, on ? Theme.Gold : Theme.Ink, 3f, 16);
            row.Root.gameObject.AddComponent<LayoutElement>().preferredHeight = 100;

            var orb = Ui.Box(row.Content, "Orb", Theme.PanelDeep, Theme.Ink, 2.5f, 28);
            orb.Root.TL(10, 12, 60, 60);
            Ui.Icon(orb.Content, "pu_" + d.Id, 52).rectTransform.Center(52, 52);

            Ui.Label(row.Content, d.Name, 19, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(80, 5, 170, 24);
            var desc = Ui.Paragraph(row.Content, Describe(d, lvl), 12, Theme.TextSecondary);
            desc.rectTransform.TL(80, 29, 168, 34);

            // level pips + hype cost
            for (int i = 1; i <= PowerupDef.MaxLevel; i++)
            {
                var pip = Ui.Img(row.Content, "Pip", i <= lvl ? Theme.Gold : Theme.PanelDeep, Sprites.Circle());
                pip.rectTransform.TL(80 + (i - 1) * 17, 72, 13, 13);
            }
            var cost = Ui.Box(row.Content, "HypeCost", Theme.PanelDeep, Theme.Ink, 2f, 9);
            cost.Root.TL(136, 68, 66, 20);
            Ui.Icon(cost.Content, "cur_hype", 18).rectTransform.TL(2, 0, 18, 18);
            Ui.Label(cost.Content, d.HypeCost.ToString(), 13, Theme.Hype, TextAnchor.MiddleCenter, false).rectTransform.Fill(20, 0, 3, 0);

            if (lvl < PowerupDef.MaxLevel)
            {
                int price = PowerupDef.UpgradeCost(lvl);
                var up = Ui.PriceBtn(row.Content, price, "cur_naira", save.naira >= price, () => Upgrade(d), 100, 40, 17);
                ((RectTransform)up.transform).TR(10, 8, 100, 40);
            }
            else
            {
                Ui.Label(row.Content, "MAX", 20, Theme.TextGold).rectTransform.TR(10, 8, 100, 40);
            }
            var eq = on ? Ui.BtnDisabled(row.Content, "EQUIPPED", 100, 34, 13)
                        : Ui.BtnBlue(row.Content, "EQUIP", () => Equip(d), 100, 34, 15);
            ((RectTransform)eq.transform).TR(10, 56, 100, 34);
        }

        // ------------------------------------------------------------------ actions
        void Upgrade(PowerupDef d)
        {
            var save = app.Save;
            int lvl = save.PowerupLvl(d.Id);
            int price = PowerupDef.UpgradeCost(lvl);
            if (lvl >= PowerupDef.MaxLevel || save.naira < price) return;
            save.naira -= price; save.SetPowerupLvl(d.Id, lvl + 1); save.Write();
            app.Toast(d.Name + " is now level " + (lvl + 1));
            Refresh();
        }

        void Equip(PowerupDef d)
        {
            var save = app.Save;
            if (save.equipped.Contains(d.Id)) return;
            if (save.equipped.Count >= Game.MaxPowerups) { app.Toast("Loadout full. Tap a slot above to free it."); return; }
            save.equipped.Add(d.Id); save.Write(); Refresh();
        }

        void Unequip(string id)
        {
            var save = app.Save;
            if (save.equipped.Remove(id)) { save.Write(); Refresh(); }
        }
    }
}
