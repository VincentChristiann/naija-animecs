using System.Linq;
using Godot;
using Naija.Core;
using Naija.Net;
using System.Text.Json.Nodes;

namespace Naija.Client
{
    /// <summary>
    /// Lab tab: the three powerups you take into battle (loadout panel on top, tap a slot to unequip) and one row per
    /// powerup to upgrade with Naira or equip. Powerups are single-use and fired with Hype, so each row shows its Hype cost.
    /// </summary>
    public partial class PowerupPage : Page
    {
        Control loadoutHost, list; Chrome.Header head; float top, bottom;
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

        bool netHooked;
        public override void _ExitTree() { if (netHooked) app.Online.Message -= OnNet; }
        void OnNet(JsonObject m) { if (IsInstanceValid(this) && !IsQueuedForDeletion() && (string)m["t"] == "profile") { app.Toast("Upgraded!"); app.Go(new PowerupPage()); } }

        public override void Build(float t, float b)
        {
            top = t; bottom = b;
            if (app.Online.LoggedIn) { app.Online.Message += OnNet; netHooked = true; }
            Ui.PageBackground(this);
            list = Ui.ScrollArea(this, top + LoadoutY + LoadoutH + 8, NavBar.Height(bottom) + 4, out _);
            head = Chrome.TopBar(this, top, "LAB", true, false);
            loadoutHost = Ui.Node(this, "LoadoutHost"); loadoutHost.TL(12, top + LoadoutY, 366, LoadoutH);
            Refresh();
            NavBar.Build(this, Tab.Lab, bottom);
        }

        void Refresh()
        {
            Loadout();
            Ui.Clear(list);
            float y = 4;
            foreach (var d in Powerups.All) { Row(d, y); y += 110; }
            list.CustomMinimumSize = new Vector2(Skin.W, y + 12);
            Chrome.Sync(head);
        }

        // ------------------------------------------------------------------ loadout
        void Loadout()
        {
            var save = app.Save;
            Ui.Clear(loadoutHost);
            var panel = Ui.Panel(loadoutHost, Skin.Panel, Skin.Ink, 18, 3f, true); panel.TL(0, 0, 366, LoadoutH);
            Ui.Label(panel, "BATTLE LOADOUT", 18, Colors.White, HorizontalAlignment.Left).TL(12, 3, 190, 24);
            Ui.Label(panel, $"{save.equipped.Count}/{Game.MaxPowerups}  ·  single-use, fired with Hype", 11, Skin.TextSecondary, HorizontalAlignment.Right, false).TL(150, 6, 204, 18);

            const float w = 108f, gap = 9f;
            for (int i = 0; i < Game.MaxPowerups; i++)
            {
                float x = 12 + i * (w + gap);
                bool filled = i < save.equipped.Count && Powerups.TryGet(save.equipped[i], out _);
                if (filled)
                {
                    var d = Powerups.Get(save.equipped[i]);
                    var slot = Ui.Panel(panel, Skin.PanelRaised, Skin.Gold, 14, 2.5f, true); slot.TL(x, 30, w, 80);
                    Ui.Icon(slot, "pu_" + d.Id, 44).TL((w - 44) / 2f, 3, 44, 44);
                    var nm = Ui.Label(slot, d.Name, 12, Colors.White); nm.TL(3, 47, w - 6, 16); Ui.FitText(nm, 8);
                    Ui.Label(slot, "LV " + save.PowerupLvl(d.Id), 10, Skin.TextGold, HorizontalAlignment.Center, false).TL(0, 62, w, 14);
                    var id = d.Id; Ui.Tappable(slot, () => Unequip(id));
                }
                else
                {
                    var slot = Ui.Panel(panel, Skin.PanelDeep, Skin.Hex("#3A5BC7"), 14, 2.5f, false); slot.TL(x, 30, w, 80);
                    Ui.Label(slot, "+", 34, Skin.Hex("#5C6A9E"), HorizontalAlignment.Center, false).TL(0, 8, w, 40);
                    Ui.Label(slot, "EMPTY", 11, Skin.Hex("#5C6A9E"), HorizontalAlignment.Center, false).TL(0, 52, w, 16);
                }
            }
        }

        // ------------------------------------------------------------------ rows
        void Row(PowerupDef d, float y)
        {
            var save = app.Save;
            int lvl = save.PowerupLvl(d.Id); bool on = save.equipped.Contains(d.Id);
            var row = Ui.Panel(list, Skin.Panel, on ? Skin.Gold : Skin.Ink, 16, 3f, true); row.TL(12, y, 366, 100);

            var orb = Ui.Panel(row, Skin.PanelDeep, Skin.Ink, 30, 2.5f, false); orb.TL(10, 14, 60, 60);
            Ui.Icon(orb, "pu_" + d.Id, 52).TL(4, 4, 52, 52);

            Ui.Label(row, d.Name, 19, Colors.White, HorizontalAlignment.Left).TL(80, 5, 170, 24);
            Ui.Paragraph(row, Describe(d, lvl), 12, Skin.TextSecondary).TL(80, 30, 164, 34);
            for (int i = 1; i <= PowerupDef.MaxLevel; i++)
            {
                var pip = Ui.Panel(row, i <= lvl ? Skin.Gold : Skin.PanelDeep, Skin.Ink, 7, 1.5f, false); pip.TL(80 + (i - 1) * 17, 74, 14, 14);
            }
            var cost = Ui.Panel(row, Skin.PanelDeep, Skin.Ink, 9, 2f, false); cost.TL(136, 70, 66, 22);
            Ui.Icon(cost, "cur_hype", 18).TL(3, 2, 18, 18);
            Ui.Label(cost, d.HypeCost.ToString(), 13, Skin.Hype, HorizontalAlignment.Center, false).TL(20, 0, 44, 22);

            if (lvl < PowerupDef.MaxLevel)
            {
                int price = PowerupDef.UpgradeCost(lvl);
                Ui.PriceBtn(row, price, "cur_naira", save.naira >= price, () => Upgrade(d), 104, 40, 17).TR(8, 8, 104, 40);
            }
            else Ui.Label(row, "MAX", 20, Skin.TextGold).TR(8, 8, 104, 40);
            if (on) Ui.BtnDisabled(row, "EQUIPPED", 104, 34, 13).TR(8, 56, 104, 34);
            else Ui.BtnBlue(row, "EQUIP", () => Equip(d), 104, 34, 15).TR(8, 56, 104, 34);
        }

        // ------------------------------------------------------------------ actions
        void Upgrade(PowerupDef d)
        {
            var save = app.Save; int lvl = save.PowerupLvl(d.Id); int price = PowerupDef.UpgradeCost(lvl);
            if (lvl >= PowerupDef.MaxLevel || save.naira < price) return;
            if (app.Online.LoggedIn) { app.Online.Upgrade(d.Id); return; }
            save.naira -= price; save.SetPowerupLvl(d.Id, lvl + 1); save.Write();
            app.Toast(d.Name + " is now level " + (lvl + 1)); Refresh();
        }
        void Equip(PowerupDef d)
        {
            var save = app.Save; if (save.equipped.Contains(d.Id)) return;
            if (save.equipped.Count >= Game.MaxPowerups) { app.Toast("Loadout full. Tap a slot above to free it."); return; }
            save.equipped.Add(d.Id); save.Write(); Refresh();
        }
        void Unequip(string id) { var save = app.Save; if (save.equipped.Remove(id)) { save.Write(); Refresh(); } }
    }
}
