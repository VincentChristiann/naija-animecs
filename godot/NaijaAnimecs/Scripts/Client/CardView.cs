using Godot;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>Card renderers. Both return a control with the exact on-screen size, so callers can place them with TL().</summary>
    public static class CardView
    {
        public const float W = 150f, H = 205f, MW = 100f, MH = 128f;

        /// <summary>Full card (150x205 design size, scaled to `width`).</summary>
        public static Control Build(Node parent, Card c, float width, int count = -1, bool dim = false, bool locked = false)
        {
            float s = width / W;
            var holder = new Control { Name = "Card " + c.Name, MouseFilter = Control.MouseFilterEnum.Ignore };
            holder.TL(0, 0, width, H * s);
            parent.AddChild(holder);
            var card = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
            card.TL(0, 0, W, H); card.PivotOffset = Vector2.Zero; card.Scale = new Vector2(s, s);
            holder.AddChild(card);

            var baseC = Skin.RarityBase(c.Rarity); var dark = Skin.RarityDark(c.Rarity);
            Color? glow = c.Rarity >= Rarity.Epic ? Skin.A(baseC, c.Rarity == Rarity.Legendary ? 0.75f : 0.55f) : null;
            var frame = Ui.Panel(card, baseC, Skin.Ink, 16, 3.5f, true, glow); frame.Fill();
            var body = Ui.Panel(frame, Skin.PanelDeep, null, 9, 0, false); body.Fill(8, 8, 8, 8);

            // art window (clips the portrait to rounded corners)
            var artFrame = Ui.Panel(body, dark, null, 9, 0, false); artFrame.TL(0, 0, 134, 118);
            artFrame.ClipChildren = CanvasItem.ClipChildrenMode.AndDraw;
            var art = new TextureRect
            {
                Texture = Ui.Portrait(c.Id), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
            };
            artFrame.AddChild(art); art.Fill();
            if (locked) art.Modulate = new Color(0.1f, 0.12f, 0.25f);

            // cost gem
            var gem = Ui.Panel(body, Skin.Vibes, Skin.Ink, 16, 2.5f, true); gem.TL(4, 4, 32, 32);
            Ui.Label(gem, c.Cost.ToString(), 21, Skin.TextOnGold, HorizontalAlignment.Center, false).Fill(0, 0, 0, 2);

            // rarity ribbon over the foot of the art
            var rib = Ui.Panel(body, dark, null, 5, 0, false); rib.TL(28, 102, 78, 16);
            Ui.Label(rib, c.Rarity.ToString().ToUpperInvariant(), 10, Colors.White, HorizontalAlignment.Center, false).Fill();

            // name plate
            var plate = Ui.Panel(body, baseC, Skin.Ink, 7, 2f, false); plate.TL(0, 122, 134, 34);
            var nm = Ui.Label(plate, c.Name, 16, c.Rarity == Rarity.Legendary ? Skin.TextOnGold : Colors.White, HorizontalAlignment.Center, c.Rarity != Rarity.Legendary);
            nm.TL(3, 0, 128, 34); Ui.FitText(nm, 10);

            StatChip(body, 0, 161, "HP", c.Hp, Skin.Hp);
            StatChip(body, 46, 161, "ATK", c.Atk, Skin.Atk);
            StatChip(body, 92, 161, "DEF", c.Def, Skin.Def);

            if (count >= 0)
            {
                var badge = Ui.Panel(card, Skin.Ink, Colors.White, 10, 2f, false); badge.TL(W - 36, 2, 34, 22);
                Ui.Label(badge, "x" + count, 14, Colors.White, HorizontalAlignment.Center, false).Fill();
            }
            if (dim || locked)
            {
                var veil = Ui.Panel(card, new Color(0.04f, 0.05f, 0.12f, locked ? 0.82f : 0.55f), null, 16, 0, false); veil.Fill();
                if (locked) Ui.Label(veil, "?", 60, new Color(1, 1, 1, 0.5f)).Fill();
            }
            return holder;
        }

        static void StatChip(Control p, float x, float y, string label, int value, Color col)
        {
            var chip = Ui.Panel(p, Skin.Panel, null, 6, 0, false); chip.TL(x, y, 42, 22);
            Ui.Label(chip, label, 9, Skin.TextSecondary, HorizontalAlignment.Left, false).TL(4, 0, 22, 22);
            Ui.Label(chip, value.ToString(), 15, col, HorizontalAlignment.Right).TL(12, 0, 28, 22);
        }

        /// <summary>Compact art tile (100x128 design size, scaled to `width`): portrait, cost gem, name strip, optional copy count.</summary>
        public static Control Mini(Node parent, Card c, float width, int count = -1, bool locked = false, bool dim = false)
        {
            float s = width / MW;
            var holder = new Control { Name = "Mini " + c.Name, MouseFilter = Control.MouseFilterEnum.Ignore };
            holder.TL(0, 0, width, MH * s);
            parent.AddChild(holder);
            var tile = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
            tile.TL(0, 0, MW, MH); tile.PivotOffset = Vector2.Zero; tile.Scale = new Vector2(s, s);
            holder.AddChild(tile);

            var baseC = Skin.RarityBase(c.Rarity); var dark = Skin.RarityDark(c.Rarity);
            Color? glow = c.Rarity >= Rarity.Epic ? Skin.A(baseC, 0.5f) : null;
            var frame = Ui.Panel(tile, baseC, Skin.Ink, 14, 3.5f, true, glow); frame.Fill();
            var artFrame = Ui.Panel(frame, dark, null, 9, 0, false); artFrame.TL(6.5f, 6.5f, MW - 13, MH - 13 - 22);
            artFrame.ClipChildren = CanvasItem.ClipChildrenMode.AndDraw;
            var art = new TextureRect
            {
                Texture = Ui.Portrait(c.Id), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
            };
            artFrame.AddChild(art); art.Fill();
            if (locked) { art.Modulate = new Color(0.1f, 0.12f, 0.25f); Ui.Label(artFrame, "?", 54, new Color(1, 1, 1, 0.55f)).Fill(); }

            var strip = Ui.Panel(frame, dark, null, 6, 0, false); strip.TL(6.5f, MH - 6.5f - 22, MW - 13, 22);
            var nm = Ui.Label(strip, locked ? "???" : c.Name, 13, Colors.White); nm.TL(2, 0, MW - 17, 22); Ui.FitText(nm, 8);

            var gem = Ui.Panel(frame, Skin.Vibes, Skin.Ink, 14, 2.5f, true); gem.TL(1, 1, 28, 28);
            Ui.Label(gem, c.Cost.ToString(), 19, Skin.TextOnGold, HorizontalAlignment.Center, false).Fill(0, 0, 0, 2);

            if (count > 0)
            {
                var badge = Ui.Panel(frame, Skin.Ink, Colors.White, 10, 2f, false); badge.TL(MW - 38, 2, 36, 22);
                Ui.Label(badge, "x" + count, 14, Colors.White, HorizontalAlignment.Center, false).Fill();
            }
            if (dim) Ui.Panel(frame, new Color(0.04f, 0.05f, 0.14f, 0.55f), null, 14, 0, false).Fill();
            return holder;
        }
    }
}
