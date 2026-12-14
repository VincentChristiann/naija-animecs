using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>Power Lab: upgrade powerups with Naira and pick the 3 you take into battle.</summary>
    public class PowerupPage : Page
    {
        RectTransform root, list;
        Text naira, equippedLabel;
        float top, bottom;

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
            var bg = Ui.Img(root, "Bg", Theme.BgApp); bg.rectTransform.Fill();
            var back = Ui.BtnBlue(root, "Back", () => app.Go(new HomePage()), 84, 40, 18);
            ((RectTransform)back.transform).TL(12, top, 84, 40);
            Ui.Label(root, "POWER LAB", 28, Color.white).rectTransform.TC(0, top - 2, 200, 44);
            var pill = Ui.Box(root, "Naira", Theme.PanelDeep, Theme.Ink, 2.5f, 20);
            pill.Root.TL(284, top, 94, 40);
            naira = Ui.Label(pill.Content, "", 17, Theme.Naira); naira.rectTransform.Fill();

            equippedLabel = Ui.Label(root, "", 15, Theme.TextGold, TextAnchor.MiddleCenter, false, FontStyle.Bold);
            equippedLabel.rectTransform.TC(0, top + 50, 380, 24);

            var scrollRt = Ui.Node(root, "List");
            scrollRt.anchorMin = Vector2.zero; scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(0, bottom + 8); scrollRt.offsetMax = new Vector2(0, -(top + 80));
            var scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            var vp = Ui.Img(scrollRt, "Viewport", new Color(0, 0, 0, 0.01f), null, false, true);
            vp.rectTransform.Fill(); vp.gameObject.AddComponent<RectMask2D>();
            list = Ui.Node(vp.transform, "Content");
            list.anchorMin = new Vector2(0, 1); list.anchorMax = new Vector2(1, 1); list.pivot = new Vector2(0.5f, 1);
            var vl = list.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 8; vl.padding = new RectOffset(12, 12, 4, 12);
            vl.childControlWidth = true; vl.childControlHeight = true; vl.childForceExpandHeight = false;
            list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = vp.rectTransform; scroll.content = list;
            Refresh();
        }

        void Refresh()
        {
            var save = app.Save;
            Ui.Clear(list);
            naira.text = save.naira.ToString("N0");
            equippedLabel.text = $"Equipped {save.equipped.Count}/{Game.MaxPowerups}  ·  each is single-use, fired with Hype";
            foreach (var d in Powerups.All) Row(d);
        }

        void Row(PowerupDef d)
        {
            var save = app.Save;
            int lvl = save.PowerupLvl(d.Id);
            bool on = save.equipped.Contains(d.Id);
            var row = Ui.Box(list, "Row " + d.Name, Theme.PanelRaised, on ? Theme.Gold : Theme.Ink, 3f, 16);
            var le = row.Root.gameObject.AddComponent<LayoutElement>(); le.preferredHeight = 92;

            var orb = Ui.Img(row.Content, "Orb", Theme.Hype, Sprites.Circle());
            orb.rectTransform.TL(10, 12, 56, 56);
            Ui.Label(orb.transform, d.Icon, 28, Theme.TextOnGold, TextAnchor.MiddleCenter, false);
            var cost = Ui.Box(row.Content, "Cost", Theme.PanelDeep, Theme.Ink, 2f, 9);
            cost.Root.TL(10, 66, 56, 18);
            Ui.Label(cost.Content, d.HypeCost + " hype", 11, Theme.Hype, TextAnchor.MiddleCenter, false, FontStyle.Bold);

            Ui.Label(row.Content, d.Name, 19, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(76, 6, 170, 24);
            var desc = Ui.Paragraph(row.Content, Describe(d, lvl), 12, Theme.TextSecondary);
            desc.rectTransform.TL(76, 30, 170, 34);
            for (int i = 1; i <= PowerupDef.MaxLevel; i++)
            {
                var pip = Ui.Img(row.Content, "Pip", i <= lvl ? Theme.Gold : Theme.PanelDeep, Sprites.Circle());
                pip.rectTransform.TL(76 + (i - 1) * 18, 68, 14, 14);
            }

            if (lvl < PowerupDef.MaxLevel)
            {
                int price = PowerupDef.UpgradeCost(lvl);
                var up = save.naira >= price
                    ? Ui.BtnGold(row.Content, "Up " + price, () => Upgrade(d), 86, 34, 14)
                    : Ui.BtnDisabled(row.Content, "Up " + price, 86, 34, 14);
                ((RectTransform)up.transform).TL(254, 8, 86, 34);
            }
            else
            {
                var max = Ui.Label(row.Content, "MAX", 16, Theme.TextGold);
                max.rectTransform.TL(254, 8, 86, 34);
            }
            var eq = on ? Ui.BtnPrimary(row.Content, "Equipped", () => Toggle(d), 86, 34, 13)
                        : Ui.BtnBlue(row.Content, "Equip", () => Toggle(d), 86, 34, 14);
            ((RectTransform)eq.transform).TL(254, 48, 86, 34);
        }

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

        void Toggle(PowerupDef d)
        {
            var save = app.Save;
            if (save.equipped.Contains(d.Id)) save.equipped.Remove(d.Id);
            else
            {
                if (save.equipped.Count >= Game.MaxPowerups) { app.Toast("You can equip only " + Game.MaxPowerups + ". Unequip one first."); return; }
                save.equipped.Add(d.Id);
            }
            save.Write(); Refresh();
        }
    }
}
