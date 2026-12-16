using System;
using System.Collections.Generic;
using Godot;

namespace Naija.Client
{
    /// <summary>
    /// Visual kit: rounded outlined panels, glossy chunky buttons, outlined display text, icons, pills, pips, scroll lists.
    /// Everything is dark-ink outlined with a soft shadow (Supercell-style). Layout is absolute (x,y,w,h in 390-wide units).
    /// </summary>
    public static partial class Ui
    {
        // ------------------------------------------------------------------ resources
        static Font display, body;
        public static Font Display => display ??= GD.Load<Font>("res://Assets/Fonts/LilitaOne.ttf");
        public static Font Body => body ??= ThemeDB.FallbackFont;
        static readonly Dictionary<string, Texture2D> icons = new();
        public static Texture2D IconTex(string name)
        {
            if (!icons.TryGetValue(name, out var t)) icons[name] = t = GD.Load<Texture2D>("res://Assets/Icons/" + name + ".png");
            return t;
        }
        static readonly Dictionary<string, Texture2D> portraits = new();
        public static Texture2D Portrait(string cardId)
        {
            if (!portraits.TryGetValue(cardId, out var t)) portraits[cardId] = t = GD.Load<Texture2D>("res://Assets/Portraits/" + cardId + ".png");
            return t;
        }

        // ------------------------------------------------------------------ layout helpers (return the control)
        public static T TL<T>(this T c, float x, float y, float w, float h) where T : Control
        {
            c.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            c.Position = new Vector2(x, y); c.Size = new Vector2(w, h); c.CustomMinimumSize = Vector2.Zero;
            c.PivotOffset = new Vector2(w / 2, h / 2);
            // wrapping labels first grow to fit a 0-width column; shrink them back once their width is known
            if (c is Label lb && lb.AutowrapMode != TextServer.AutowrapMode.Off) lb.CallDeferred("set_size", new Vector2(w, h));
            return c;
        }
        public static T TC<T>(this T c, float x, float y, float w, float h) where T : Control
        {   // x = offset from horizontal centre
            c.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
            c.OffsetLeft = x - w / 2; c.OffsetRight = x + w / 2; c.OffsetTop = y; c.OffsetBottom = y + h;
            c.PivotOffset = new Vector2(w / 2, h / 2); return c;
        }
        public static T TR<T>(this T c, float x, float y, float w, float h) where T : Control
        {   // x = distance from the right edge
            c.SetAnchorsPreset(Control.LayoutPreset.TopRight);
            c.OffsetLeft = -x - w; c.OffsetRight = -x; c.OffsetTop = y; c.OffsetBottom = y + h;
            c.PivotOffset = new Vector2(w / 2, h / 2); return c;
        }
        public static T BC<T>(this T c, float x, float y, float w, float h) where T : Control
        {   // y = distance up from the bottom edge
            c.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
            c.OffsetLeft = x - w / 2; c.OffsetRight = x + w / 2; c.OffsetBottom = -y; c.OffsetTop = -y - h;
            c.PivotOffset = new Vector2(w / 2, h / 2); return c;
        }
        public static T Center<T>(this T c, float w, float h, float x = 0, float y = 0) where T : Control
        {
            c.SetAnchorsPreset(Control.LayoutPreset.Center);
            c.OffsetLeft = x - w / 2; c.OffsetRight = x + w / 2; c.OffsetTop = y - h / 2; c.OffsetBottom = y + h / 2;
            c.PivotOffset = new Vector2(w / 2, h / 2); return c;
        }
        public static T Fill<T>(this T c, float l = 0, float t = 0, float r = 0, float b = 0) where T : Control
        {
            c.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            c.OffsetLeft = l; c.OffsetTop = t; c.OffsetRight = -r; c.OffsetBottom = -b; return c;
        }

        public static Control Node(Node parent, string name = "Node")
        {
            var c = new Control { Name = name, MouseFilter = Control.MouseFilterEnum.Ignore };
            parent.AddChild(c); return c;
        }

        public static void Clear(Node n) { foreach (var ch in n.GetChildren()) ch.QueueFree(); }

        // ------------------------------------------------------------------ panels
        public static StyleBoxFlat Style(Color fill, Color? border = null, int radius = 14, float bw = 3f, bool shadow = false, Color? shadowColor = null, int shadowSize = 6)
        {
            var sb = new StyleBoxFlat { BgColor = fill };
            sb.SetCornerRadiusAll(radius);
            if (border.HasValue) { sb.SetBorderWidthAll((int)Math.Round(bw)); sb.BorderColor = border.Value; }
            if (shadow || shadowColor.HasValue)
            {
                sb.ShadowColor = shadowColor ?? new Color(0, 0, 0, 0.38f);
                sb.ShadowSize = shadowSize; sb.ShadowOffset = new Vector2(0, shadowColor.HasValue ? 0 : 3);
            }
            sb.AntiAliasing = true;
            return sb;
        }

        /// <summary>Rounded, outlined panel. Decorative by default (ignores the mouse); use Tappable to make it a button.</summary>
        public static Panel Panel(Node parent, Color fill, Color? border = null, int radius = 14, float bw = 3f, bool shadow = true, Color? glow = null)
        {
            var p = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
            p.AddThemeStyleboxOverride("panel", Style(fill, border ?? Skin.Ink, radius, bw, shadow, glow, glow.HasValue ? 14 : 6));
            parent.AddChild(p); return p;
        }

        public static void Recolor(Panel p, Color fill, Color? border = null, int radius = 14, float bw = 3f, bool shadow = true) =>
            p.AddThemeStyleboxOverride("panel", Style(fill, border ?? Skin.Ink, radius, bw, shadow));

        public static ColorRect Rect(Node parent, Color c)
        {
            var r = new ColorRect { Color = c, MouseFilter = Control.MouseFilterEnum.Ignore }; parent.AddChild(r); return r;
        }

        /// <summary>Vertical gradient panel with rounded corners (clips children when `clip` is set).</summary>
        public static TextureRect Gradient(Node parent, Color top, Color bottom)
        {
            var g = new Gradient();
            g.SetColor(0, top); g.SetColor(1, bottom);
            var tex = new GradientTexture2D { Gradient = g, FillFrom = new Vector2(0, 0), FillTo = new Vector2(0, 1), Width = 4, Height = 128 };
            var tr = new TextureRect { Texture = tex, StretchMode = TextureRect.StretchModeEnum.Scale, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore };
            parent.AddChild(tr); return tr;
        }

        static ImageTexture lattice;
        static Texture2D Lattice()
        {
            if (lattice != null) return lattice;
            const int n = 56; var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8); img.Fill(new Color(0, 0, 0, 0));
            for (int i = 0; i < n; i++)
            {
                int d = Mathf.Abs(i - n / 2);                                          // diamond outline
                foreach (var (x, y) in new[] { (i, n / 2 - (n / 2 - d)), (i, n / 2 + (n / 2 - d) - 1) })
                    if (x >= 0 && x < n && y >= 0 && y < n) img.SetPixel(x, y, new Color(1, 1, 1, 0.055f));
            }
            for (int c = 0; c < 4; c++) { int cx = n / 2 + (c % 2 == 0 ? 0 : 0), cy = n / 2; for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) img.SetPixel(cx + dx, cy + dy, new Color(1, 0.85f, 0.4f, 0.07f)); break; }
            lattice = ImageTexture.CreateFromImage(img); return lattice;
        }

        public static Control PageBackground(Node parent)
        {
            var host = Node(parent, "Background"); host.Fill();
            Gradient(host, Skin.BgTop, Skin.BgBottom).Fill();
            // soft warm glow low on the screen + cool glow up top: depth instead of one flat colour
            var glowTop = Panel(host, new Color(0.55f, 0.45f, 1f, 0.16f), null, 220, 0, false); glowTop.TC(0, -150, 560, 400);
            var glowLow = Panel(host, new Color(1f, 0.45f, 0.35f, 0.07f), null, 260, 0, false); glowLow.BC(0, -170, 620, 380);
            // faint woven (ankara-style) lattice
            var pat = new TextureRect { Texture = Lattice(), StretchMode = TextureRect.StretchModeEnum.Tile, MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0.55f) };
            host.AddChild(pat); pat.Fill();
            // vignette keeps the eye on the middle
            var vg = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.45f), FillTo = new Vector2(1.05f, 1.0f), Width = 128, Height = 256,
                Gradient = new Gradient { Colors = new[] { new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.5f) }, Offsets = new[] { 0.45f, 1f } } };
            var v = new TextureRect { Texture = vg, StretchMode = TextureRect.StretchModeEnum.Scale, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore };
            host.AddChild(v); v.Fill();
            return host;
        }

        // ------------------------------------------------------------------ text
        static Label MakeLabel(string text, int size, Color color, HorizontalAlignment h, bool outline, bool bodyFont)
        {
            var l = new Label
            {
                Text = text, HorizontalAlignment = h, VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore, ClipText = false
            };
            var ls = new LabelSettings { Font = bodyFont ? Body : Display, FontSize = size, FontColor = color };
            if (outline)
            {
                ls.OutlineSize = size >= 24 ? 7 : size >= 17 ? 5 : size >= 12 ? 4 : 3;
                ls.OutlineColor = Skin.Ink;
                ls.ShadowColor = new Color(0, 0, 0, 0.35f); ls.ShadowOffset = new Vector2(0, size >= 17 ? 2 : 1);
            }
            l.LabelSettings = ls;
            return l;
        }

        public static Label Label(Node parent, string text, int size, Color color, HorizontalAlignment h = HorizontalAlignment.Center,
                                  bool outline = true, bool bodyFont = false)
        {
            var l = MakeLabel(text, size, color, h, outline, bodyFont);
            parent.AddChild(l); return l;
        }

        public static void SetColor(Label l, Color c) { if (l.LabelSettings != null) l.LabelSettings.FontColor = c; }
        public static void FitText(Label l, int minSize)
        {   // shrink the font until the text fits the label width
            var ls = l.LabelSettings; if (ls == null) return;
            var font = ls.Font; int s = ls.FontSize;
            while (s > minSize && font.GetStringSize(l.Text, HorizontalAlignment.Left, -1, s).X > l.Size.X - 4) s--;
            ls.FontSize = s;
        }

        /// <summary>Wrapping body text in the readable body font. Position it with TL(x, y, w, h) (the width drives the wrapping).</summary>
        public static Label Paragraph(Node parent, string text, int size, Color color, HorizontalAlignment h = HorizontalAlignment.Left)
        {
            var l = MakeLabel(text, size, color, h, true, true);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.VerticalAlignment = VerticalAlignment.Top;
            l.LabelSettings.OutlineSize = 3; l.LabelSettings.ShadowOffset = new Vector2(0, 1);
                        parent.AddChild(l); return l;
        }

        // ------------------------------------------------------------------ icons
        public static TextureRect Icon(Node parent, string name, float size)
        {
            var t = new TextureRect
            {
                Texture = IconTex(name), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
            };
            t.CustomMinimumSize = Vector2.Zero; t.Size = new Vector2(size, size);
            parent.AddChild(t); return t;
        }

        // ------------------------------------------------------------------ tapping
        /// <summary>Make any control tappable. Uses press+release with a small movement limit so scroll drags are not taps.</summary>
        public static T Tappable<T>(T c, Action onTap, bool squash = true) where T : Control
        {
            c.MouseFilter = Control.MouseFilterEnum.Pass;
            Vector2 downAt = Vector2.Zero; bool down = false;
            c.GuiInput += ev =>
            {
                if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
                {
                    if (mb.Pressed) { down = true; downAt = mb.GlobalPosition; if (squash) Press(c, true); }
                    else if (down)
                    {
                        down = false; if (squash) Press(c, false);
                        if (mb.GlobalPosition.DistanceTo(downAt) < 14f && c.GetGlobalRect().HasPoint(mb.GlobalPosition)) onTap();
                    }
                }
                else if (ev is InputEventMouseMotion mm && down && mm.GlobalPosition.DistanceTo(downAt) >= 14f) { down = false; if (squash) Press(c, false); }
            };
            return c;
        }

        static void Press(Control c, bool on)
        {
            c.PivotOffset = c.Size / 2;
            var tw = c.CreateTween(); tw.TweenProperty(c, "scale", on ? new Vector2(0.95f, 0.95f) : Vector2.One, 0.07f);
        }

        // ------------------------------------------------------------------ buttons
        public sealed partial class GameButton : Control
        {
            public Label Text; public Panel Outline, Lip, Face, Gloss; public Action OnPress; public bool Enabled = true;
            float lipH; Vector2 downAt; bool down;
            public override void _GuiInput(InputEvent ev)
            {
                if (!Enabled) return;
                if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
                {
                    if (mb.Pressed) { down = true; downAt = mb.GlobalPosition; Visual(true); }
                    else if (down)
                    {
                        down = false; Visual(false);
                        if (mb.GlobalPosition.DistanceTo(downAt) < 14f && GetGlobalRect().HasPoint(mb.GlobalPosition)) AudioHub.Play("click"); OnPress?.Invoke();
                    }
                }
                else if (ev is InputEventMouseMotion mm && down && mm.GlobalPosition.DistanceTo(downAt) >= 14f) { down = false; Visual(false); }
            }
            public void Setup(float w, float h, Color face, Color edge, string label, int fs, Color? textColor)
            {
                MouseFilter = MouseFilterEnum.Pass;
                lipH = Mathf.Max(4f, h * 0.11f);
                int r = (int)Mathf.Min(16f, h * 0.30f);
                Outline = Ui.Panel(this, Skin.Ink, null, r + 2, 0, true); Outline.Fill();
                Lip = Ui.Panel(this, edge, null, r, 0, false); Lip.TL(3, 3, w - 6, h - 6);
                Face = Ui.Panel(this, face, null, r, 0, false); Face.TL(3, 3, w - 6, h - 6 - lipH);
                Gloss = Ui.Panel(this, new Color(1, 1, 1, 0.20f), null, r, 0, false);
                Gloss.TL(7, 6, w - 14, (h - 6 - lipH) * 0.42f);
                Text = Ui.Label(this, label, fs, textColor ?? Colors.White);
                Text.TL(3, 3, w - 6, h - 6 - lipH);
                Text.ClipText = false;
            }
            void Visual(bool pressed)
            {
                float d = pressed ? lipH - 1 : 0;
                Face.Position = new Vector2(Face.Position.X, 3 + d); Gloss.Position = new Vector2(Gloss.Position.X, 6 + d);
                Text.Position = new Vector2(Text.Position.X, 3 + d);
            }
        }

        public static GameButton Btn(Node parent, string label, Color face, Color edge, Action onClick, float w = 160, float h = 52, int fs = 22, Color? textColor = null)
        {
            var b = new GameButton { OnPress = onClick };
            b.TL(0, 0, w, h);
            parent.AddChild(b);
            b.Setup(w, h, face, edge, label, fs, textColor);
            return b;
        }
        public static GameButton BtnPrimary(Node p, string l, Action a, float w = 160, float h = 52, int fs = 22) => Btn(p, l, Skin.Green, Skin.GreenEdge, a, w, h, fs);
        public static GameButton BtnGold(Node p, string l, Action a, float w = 160, float h = 52, int fs = 22) => Btn(p, l, Skin.Gold, Skin.GoldEdge, a, w, h, fs);
        public static GameButton BtnBlue(Node p, string l, Action a, float w = 160, float h = 52, int fs = 22) => Btn(p, l, Skin.Blue, Skin.BlueEdge, a, w, h, fs);
        public static GameButton BtnRed(Node p, string l, Action a, float w = 160, float h = 52, int fs = 22) => Btn(p, l, Skin.Red, Skin.RedEdge, a, w, h, fs);
        public static GameButton BtnDisabled(Node p, string l, float w = 160, float h = 52, int fs = 22)
        {
            var b = Btn(p, l, Skin.Disabled, Skin.DisabledEdge, null, w, h, fs, new Color(1, 1, 1, 0.6f)); b.Enabled = false; return b;
        }

        /// <summary>Button with a price: "[coin] 400". Greys out (but keeps the price visible) when unaffordable.</summary>
        public static GameButton PriceBtn(Node parent, int price, string currencyIcon, bool affordable, Action onClick, float w = 110, float h = 40, int fs = 18)
        {
            var b = affordable ? BtnPrimary(parent, price.ToString("N0"), onClick, w, h, fs) : BtnDisabled(parent, price.ToString("N0"), w, h, fs);
            b.Text.TL(h * 0.9f, 3, w - h * 0.9f - 6, h - 6 - Mathf.Max(4f, h * 0.11f));
            if (!affordable) Ui.SetColor(b.Text, new Color(1f, 0.72f, 0.72f, 0.95f));
            float s = h * 0.78f;
            Icon(b, currencyIcon, s).TL(6, (h - 6 - s) / 2f - 1, s, s);
            return b;
        }

        // ------------------------------------------------------------------ small widgets
        /// <summary>Dark pill with the coin overlapping its left end. Returns the value label (so callers can count it).</summary>
        public static Label CurrencyPill(Node parent, string icon, int value, float x, float y, float w = 108, float h = 34)
        {
            var box = Panel(parent, Skin.PanelDeep, Skin.Ink, (int)(h / 2), 2.5f, true); box.TL(x, y, w, h);
            var ic = Icon(box, icon, h + 8); ic.TL(-6, -4, h + 8, h + 8);
            var t = Label(box, value.ToString("N0"), 17, Colors.White); t.TL(h * 0.8f, 0, w - h * 0.8f - 6, h);
            return t;
        }

        /// <summary>Red pip: a reason to visit. Place on a tab or button corner.</summary>
        public static Control Pip(Node parent, float x, float y, string text = "!")
        {
            var p = Panel(parent, Skin.Red, Colors.White, 10, 2f, true); p.TL(x, y, 20, 20);
            Label(p, text, 13, Colors.White).Fill();
            Anim.Pulse(p, 0.12f, 4f); return p;
        }

        // ------------------------------------------------------------------ scrolling
        /// <summary>Vertical scroll area; returns the content control. Set its CustomMinimumSize.Y to the content height.</summary>
        public static Control ScrollArea(Node parent, float top, float bottomInset, out ScrollContainer sc)
        {
            sc = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = Control.MouseFilterEnum.Pass };
            sc.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            sc.OffsetTop = top; sc.OffsetBottom = -bottomInset; sc.OffsetLeft = 0; sc.OffsetRight = 0;
            parent.AddChild(sc);
            sc.GetVScrollBar().Modulate = new Color(1, 1, 1, 0);
            var content = new Control { MouseFilter = Control.MouseFilterEnum.Pass };
            content.CustomMinimumSize = new Vector2(Skin.W, 100);
            sc.AddChild(content);
            return content;
        }
    }
}
