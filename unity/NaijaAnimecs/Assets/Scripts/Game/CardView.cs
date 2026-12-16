using System;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>Builds a rarity-framed card. Design size is 150x205; pass a target width to scale it.</summary>
    public static class CardView
    {
        public const float W = 150f, H = 205f;

        public static RectTransform Build(Transform parent, Card c, float width, int count = -1, bool dim = false, bool locked = false)
        {
            var baseC = Theme.RarityBase(c.Rarity);
            var dark = Theme.RarityDark(c.Rarity);
            var frame = Ui.Box(parent, "Card: " + c.Name, baseC, Theme.Ink, 3.5f, 14);
            var root = frame.Root;
            root.sizeDelta = new Vector2(W, H);
            root.localScale = Vector3.one * (width / W);
            frame.Edge.raycastTarget = true;

            // glow for Epic+
            if (c.Rarity >= Rarity.Epic)
            {
                var glow = Ui.Img(root, "Glow", new Color(baseC.r, baseC.g, baseC.b, 0.35f), Sprites.Rounded(20), true);
                glow.rectTransform.Fill(-5, -5, -5, -5);
                glow.transform.SetAsFirstSibling();
            }

            var body = Ui.Img(frame.Content, "Body", Theme.PanelDeep, Sprites.Rounded(10), true);
            body.rectTransform.Fill(4, 4, 4, 4);

            // art
            var artFrame = Ui.Img(body.transform, "Art", dark, Sprites.Rounded(8), true);
            artFrame.rectTransform.TL(0, 0, 134, 112);
            artFrame.gameObject.AddComponent<RectMask2D>();
            var art = Ui.Img(artFrame.transform, "Portrait", Color.white, Portraits.Get(c));
            var prt = art.rectTransform;
            // fill width, keep aspect, align to top
            var sp = art.sprite;
            float aspect = sp.rect.height / sp.rect.width;
            prt.anchorMin = new Vector2(0, 1); prt.anchorMax = new Vector2(1, 1); prt.pivot = new Vector2(0.5f, 1);
            prt.anchoredPosition = Vector2.zero; prt.sizeDelta = new Vector2(0, 134 * aspect);
            if (Portraits.IsPlaceholder(c))
            {
                var initials = c.Name.Length >= 2 ? c.Name.Substring(0, 1) : c.Name;
                var t = Ui.Label(artFrame.transform, initials, 46, new Color(1, 1, 1, 0.9f));
                t.rectTransform.Fill(0, 18, 0, 0);
            }

            // cost gem
            var gem = Ui.Box(body.transform, "Cost", Theme.Vibes, Theme.Ink, 2.5f, 15);
            gem.Root.TL(5, 5, 30, 30);
            Ui.Label(gem.Content, c.Cost.ToString(), 20, Theme.TextOnGold, TextAnchor.MiddleCenter, false);

            // rarity ribbon
            var rib = Ui.Img(body.transform, "Ribbon", dark, Sprites.Rounded(4), true);
            rib.rectTransform.TL(0, 96, 134, 16);
            Ui.Label(rib.transform, c.Rarity.ToString().ToUpperInvariant(), 10, Color.white, TextAnchor.MiddleCenter, false, FontStyle.Bold);

            // name plate
            var plate = Ui.Img(body.transform, "NamePlate", baseC, Sprites.Rounded(6), true);
            plate.rectTransform.TL(0, 114, 134, 32);
            var nm = Ui.Label(plate.transform, c.Name, 16, c.Rarity == Rarity.Legendary ? Theme.TextOnGold : Color.white);
            nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 10; nm.resizeTextMaxSize = 16;
            nm.rectTransform.Fill(3, 0, 3, 0);
            nm.horizontalOverflow = HorizontalWrapMode.Wrap; nm.verticalOverflow = VerticalWrapMode.Truncate;

            // stats
            StatChip(body.transform, 0, 150, "HP", c.Hp, Theme.Hp);
            StatChip(body.transform, 46, 150, "ATK", c.Atk, Theme.Atk);
            StatChip(body.transform, 92, 150, "DEF", c.Def, Theme.Def);

            if (count >= 0)
            {
                var badge = Ui.Box(root, "Count", Theme.Ink, Color.white, 2f, 10);
                badge.Root.TL(W - 34, 2, 32, 22);
                Ui.Label(badge.Content, "x" + count, 14, Color.white, TextAnchor.MiddleCenter, false);
            }
            if (dim || locked)
            {
                var veil = Ui.Img(root, "Veil", new Color(0.04f, 0.05f, 0.12f, locked ? 0.82f : 0.55f), Sprites.Rounded(14), true);
                veil.rectTransform.Fill();
                if (locked) Ui.Label(veil.transform, "?", 60, new Color(1, 1, 1, 0.5f));
            }
            return root;
        }

        /// <summary>Compact art tile for deck strips and grids: rarity frame, portrait, cost gem, optional copy count.</summary>
        public static RectTransform Mini(Transform parent, Card c, float width, int count = -1, bool locked = false, bool dim = false)
        {
            float w = 100f, h = 128f;
            var baseC = Theme.RarityBase(c.Rarity); var dark = Theme.RarityDark(c.Rarity);
            var frame = Ui.Box(parent, "Mini: " + c.Name, baseC, Theme.Ink, 3.5f, 14);
            var root = frame.Root;
            root.sizeDelta = new Vector2(w, h);
            root.localScale = Vector3.one * (width / w);
            frame.Edge.raycastTarget = true;

            var artFrame = Ui.Img(frame.Content, "Art", dark, Sprites.Rounded(9), true);
            artFrame.rectTransform.TL(0, 0, w - 7, h - 7 - 22);
            artFrame.gameObject.AddComponent<RectMask2D>();
            var art = Ui.Img(artFrame.transform, "Portrait", locked ? new Color(0.1f, 0.12f, 0.25f) : Color.white, Portraits.Get(c));
            var sp = art.sprite; float aspect = sp.rect.height / sp.rect.width;
            var prt = art.rectTransform;
            prt.anchorMin = new Vector2(0, 1); prt.anchorMax = new Vector2(1, 1); prt.pivot = new Vector2(0.5f, 1);
            prt.anchoredPosition = Vector2.zero; prt.sizeDelta = new Vector2(0, (w - 7) * aspect);
            if (locked) Ui.Label(artFrame.transform, "?", 54, new Color(1, 1, 1, 0.55f));
            else if (Portraits.IsPlaceholder(c)) Ui.Label(artFrame.transform, c.Name.Substring(0, 1), 40, new Color(1, 1, 1, 0.9f)).rectTransform.Fill(0, 16, 0, 0);

            var strip = Ui.Img(frame.Content, "Name", dark, Sprites.Rounded(6), true);
            strip.rectTransform.TL(0, h - 7 - 22, w - 7, 22);
            var nm = Ui.Label(strip.transform, locked ? "???" : c.Name, 13, Color.white);
            nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 8; nm.resizeTextMaxSize = 13;
            nm.rectTransform.Fill(2, 0, 2, 0);

            var gem = Ui.Box(frame.Content, "Cost", Theme.Vibes, Theme.Ink, 2.5f, 14);
            gem.Root.TL(2, 2, 28, 28);
            Ui.Label(gem.Content, c.Cost.ToString(), 19, Theme.TextOnGold, TextAnchor.MiddleCenter, false);

            if (count > 0)
            {
                var badge = Ui.Box(root, "Count", Theme.Ink, Color.white, 2f, 10);
                badge.Root.TL(w - 36, 2, 34, 22);
                Ui.Label(badge.Content, "x" + count, 14, Color.white, TextAnchor.MiddleCenter, false);
            }
            if (dim)
            {
                var veil = Ui.Img(root, "Veil", new Color(0.04f, 0.05f, 0.14f, 0.55f), Sprites.Rounded(14), true);
                veil.rectTransform.Fill();
            }
            return root;
        }

        static void StatChip(Transform p, float x, float y, string label, int value, Color col)
        {
            var chip = Ui.Img(p, "Stat " + label, Theme.Panel, Sprites.Rounded(6), true);
            chip.rectTransform.TL(x, y, 42, 20);
            var l = Ui.Label(chip.transform, label, 8, Theme.TextSecondary, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            l.rectTransform.Fill(4, 0, 0, 0);
            var v = Ui.Label(chip.transform, value.ToString(), 14, col, TextAnchor.MiddleRight, false);
            v.rectTransform.Fill(0, 0, 4, 0);
        }

        /// <summary>Compact detail popup content: full text for moves and passive.</summary>
        public static string DetailText(Card c)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"{c.Title} - {c.Archetype}");
            if (c.HasPassive) sb.AppendLine($"Passive: {c.PassiveName} - {c.PassiveDesc}");
            foreach (var m in c.Moves)
                sb.AppendLine($"{m.Name} (cost {m.Cost}, cd {m.Cooldown}): {m.Description}");
            return sb.ToString();
        }
    }
}
