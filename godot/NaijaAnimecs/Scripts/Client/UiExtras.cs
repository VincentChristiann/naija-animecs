using Godot;

namespace Naija.Client
{
    public static partial class Ui
    {
        /// <summary>
        /// Puts a card portrait into an (already clipped) frame, covering it with the crop biased towards the top, where the
        /// faces are. `bias` 0 = top-aligned, 0.5 = centred.
        /// </summary>
        public static TextureRect PlaceArt(Control frame, string cardId, float w, float h, float bias = 0.25f)
        {
            var tex = Portrait(cardId);
            float pw = tex.GetWidth(), ph = tex.GetHeight();
            float s = Mathf.Max(w / pw, h / ph);
            float tw = pw * s, th = ph * s;
            var art = new TextureRect
            {
                Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
            };
            frame.AddChild(art);
            art.TL((w - tw) / 2f, -(th - h) * bias, tw, th);
            return art;
        }

        /// <summary>Round (or rounded-square) portrait badge with a coloured ring, used for story characters.</summary>
        public static Panel PortraitBadge(Node parent, string cardId, float size, Color ring, int radius = -1)
        {
            if (radius < 0) radius = (int)(size / 2);
            var outer = Panel(parent, ring, Skin.Ink, radius, 3f, true); outer.TL(0, 0, size, size);
            var inner = Panel(outer, Skin.PanelDeep, null, Mathf.Max(2, radius - 3), 0, false); inner.Fill(3, 3, 3, 3);
            inner.ClipChildren = CanvasItem.ClipChildrenMode.AndDraw;
            PlaceArt(inner, cardId, size - 6, size - 6, 0.12f);
            return outer;
        }

        /// <summary>Small padlock drawn from shapes (the display font has no lock glyph).</summary>
        /// <summary>Single-line text field in the game's style (set secret for passwords).</summary>
        public static LineEdit Input(Node parent, string placeholder, bool secret)
        {
            var le = new LineEdit { PlaceholderText = placeholder, Secret = secret, MaxLength = 64, ContextMenuEnabled = false, VirtualKeyboardEnabled = true };
            le.AddThemeFontOverride("font", Body); le.AddThemeFontSizeOverride("font_size", 18);
            le.AddThemeColorOverride("font_color", Colors.White); le.AddThemeColorOverride("font_placeholder_color", Skin.TextSecondary);
            le.AddThemeColorOverride("caret_color", Skin.TextGold); le.AddThemeColorOverride("font_selected_color", Colors.White);
            StyleBoxFlat Box(Color fill, Color border) => new StyleBoxFlat { BgColor = fill, BorderColor = border, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12, CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12,
                BorderWidthBottom = 3, BorderWidthTop = 3, BorderWidthLeft = 3, BorderWidthRight = 3, ContentMarginLeft = 12, ContentMarginRight = 12 };
            le.AddThemeStyleboxOverride("normal", Box(Skin.PanelDeep, Skin.Ink));
            le.AddThemeStyleboxOverride("focus", Box(Skin.PanelDeep, Skin.Gold));
            parent.AddChild(le); return le;
        }

        public static Control Lock(Node parent, float size, Color color)
        {
            var holder = Node(parent, "Lock"); holder.TL(0, 0, size, size);
            float bw = size * 0.62f, bh = size * 0.46f, bx = (size - bw) / 2f, by = size * 0.44f;
            var line = new Line2D { Width = size * 0.12f, DefaultColor = color, JointMode = Line2D.LineJointMode.Round, BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round, Antialiased = true };
            float r = bw * 0.3f, cx = size / 2f;
            line.AddPoint(new Vector2(cx - r, by + 1));
            for (int i = 0; i <= 10; i++) { float a = Mathf.Pi + Mathf.Pi * i / 10f; line.AddPoint(new Vector2(cx + Mathf.Cos(a) * r, by - 1 + Mathf.Sin(a) * r * 1.15f)); }
            line.AddPoint(new Vector2(cx + r, by + 1));
            holder.AddChild(line);
            Panel(holder, color, Skin.Ink, (int)(size * 0.1f), 2f, false).TL(bx, by, bw, bh);
            return holder;
        }

        /// <summary>White check mark drawn with a rounded polyline.</summary>
        public static Control Check(Node parent, float size, Color color)
        {
            var holder = Node(parent, "Check"); holder.TL(0, 0, size, size);
            var line = new Line2D { Width = size * 0.16f, DefaultColor = color, JointMode = Line2D.LineJointMode.Round, BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round, Antialiased = true };
            line.AddPoint(new Vector2(size * 0.18f, size * 0.54f)); line.AddPoint(new Vector2(size * 0.42f, size * 0.76f)); line.AddPoint(new Vector2(size * 0.84f, size * 0.26f));
            holder.AddChild(line); return holder;
        }

        /// <summary>Small coloured label pill (mode chips, BOSS tags, player tags).</summary>
        public static Panel Chip(Node parent, string text, Color fill, Color edge, float x, float y, float w, float h = 18, int fs = 11, Color? textColor = null)
        {
            var p = Panel(parent, fill, edge, (int)(h / 2), 2f, false); p.TL(x, y, w, h);
            Label(p, text, fs, textColor ?? Colors.White, HorizontalAlignment.Center, false).Fill(0, 0, 0, 1);
            return p;
        }
    }
}
