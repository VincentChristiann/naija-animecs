using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Naija.Client
{
    /// <summary>
    /// Runtime sprites so the UI needs no imported art: rounded rects (9-sliced), glossy gradient faces, circles.
    /// Visual recipe (see docs/design/ui-spec.md): ink outline, gradient face, darker lip, soft shadow.
    /// </summary>
    public static class Sprites
    {
        static readonly Dictionary<int, Sprite> rounded = new Dictionary<int, Sprite>();
        static readonly Dictionary<int, Sprite> faces = new Dictionary<int, Sprite>();
        static Sprite circle, white, vertical;

        static Texture2D NewTex(int w, int h) =>
            new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };

        static float Coverage(int x, int y, int w, int h, int radius)
        {
            float cx = Mathf.Clamp(x + 0.5f, radius, w - radius);
            float cy = Mathf.Clamp(y + 0.5f, radius, h - radius);
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
            return Mathf.Clamp01(radius - d + 0.5f);
        }

        /// <summary>Solid white rounded rectangle, 9-sliced. Tint with Image.color.</summary>
        public static Sprite Rounded(int radius)
        {
            if (rounded.TryGetValue(radius, out var s)) return s;
            int size = radius * 2 + 2;
            var tex = NewTex(size, size);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Coverage(x, y, size, size, radius) * 255));
            tex.SetPixels32(px); tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                              SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            rounded[radius] = s;
            return s;
        }

        /// <summary>
        /// Rounded rect whose brightness falls from 1.0 (top) to 0.80 (bottom): tinted by Image.color it reads as a glossy,
        /// lit surface. The texture is tall so the 9-slice middle carries the gradient continuously at any height.
        /// </summary>
        public static Sprite Face(int radius)
        {
            if (faces.TryGetValue(radius, out var s)) return s;
            int w = radius * 2 + 2, h = Mathf.Max(radius * 2 + 2, 96);
            var tex = NewTex(w, h);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);                 // y=0 is the bottom row
                byte v = (byte)(Mathf.Lerp(0.80f, 1f, t) * 255);
                for (int x = 0; x < w; x++)
                    px[y * w + x] = new Color32(v, v, v, (byte)(Coverage(x, y, w, h, radius) * 255));
            }
            tex.SetPixels32(px); tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0,
                              SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            faces[radius] = s;
            return s;
        }

        public static Sprite Circle()
        {
            if (circle != null) return circle;
            const int size = 64;
            var tex = NewTex(size, size);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(size / 2f - d + 0.5f) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            circle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return circle;
        }

        public static Sprite White()
        {
            if (white != null) return white;
            var tex = NewTex(4, 4);
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px); tex.Apply();
            white = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
            return white;
        }

        /// <summary>Full-bleed vertical gradient, brightness 1.0 (top) to 0.55 (bottom). Tint with the top colour.</summary>
        public static Sprite Vertical()
        {
            if (vertical != null) return vertical;
            const int h = 128;
            var tex = NewTex(4, h);
            var px = new Color32[4 * h];
            for (int y = 0; y < h; y++)
            {
                byte v = (byte)(Mathf.Lerp(0.55f, 1f, y / (float)(h - 1)) * 255);
                for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(v, v, v, 255);
            }
            tex.SetPixels32(px); tex.Apply();
            vertical = Sprite.Create(tex, new Rect(0, 0, 4, h), new Vector2(0.5f, 0.5f), 100f);
            return vertical;
        }
    }

    /// <summary>Icons drawn by tools/make_icons.py (Resources/Icons). Falls back to a plain disc if one is missing.</summary>
    public static class Icons
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        public static Sprite Get(string name)
        {
            if (cache.TryGetValue(name, out var s)) return s;
            var tex = Resources.Load<Texture2D>("Icons/" + name);
            s = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : Sprites.Circle();
            cache[name] = s;
            return s;
        }
    }

    /// <summary>Squash-on-press feedback for any tappable UI element.</summary>
    public class PressFx : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        Vector3 baseScale = Vector3.one;
        bool captured;
        void Capture() { if (!captured) { baseScale = transform.localScale; captured = true; } }
        public void OnPointerDown(PointerEventData e) { Capture(); transform.localScale = baseScale * 0.94f; }
        public void OnPointerUp(PointerEventData e) { Capture(); transform.localScale = baseScale; }
        public void OnPointerExit(PointerEventData e) { Capture(); transform.localScale = baseScale; }
    }

    /// <summary>Layout + widget helpers. Everything is positioned with top-left / bottom-left anchored rects.</summary>
    public static class Ui
    {
        static Font font;
        static bool fontIsLilita;
        public static Font Font
        {
            get
            {
                if (font != null) return font;
                font = Resources.Load<Font>("Fonts/LilitaOne");       // bundled, SIL OFL (see OFL-LilitaOne.txt)
                fontIsLilita = font != null;
                if (font == null) { try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch (Exception) { } }
                if (font == null) { try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch (Exception) { } }
                if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 16);
                return font;
            }
        }

        public static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Top-left anchored rect: x,y measured from the parent's top-left.</summary>
        public static RectTransform TL(this RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(w, h); return rt;
        }

        /// <summary>Top-center anchored (x offset from center).</summary>
        public static RectTransform TC(this RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(w, h); return rt;
        }

        /// <summary>Top-right anchored (x measured leftwards from the right edge).</summary>
        public static RectTransform TR(this RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = new Vector2(-x, -y); rt.sizeDelta = new Vector2(w, h); return rt;
        }

        /// <summary>Bottom-center anchored (y measured up from the bottom edge).</summary>
        public static RectTransform BC(this RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0); rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(x, y); rt.sizeDelta = new Vector2(w, h); return rt;
        }

        public static RectTransform Fill(this RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t); return rt;
        }

        public static RectTransform Center(this RectTransform rt, float w, float h, float x = 0, float y = 0)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y); rt.sizeDelta = new Vector2(w, h); return rt;
        }

        public static Image Img(Transform parent, string name, Color color, Sprite sprite = null, bool sliced = false, bool raycast = false)
        {
            var rt = Node(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite; img.color = color; img.raycastTarget = raycast;
            if (sprite != null && sliced) img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>A picture from the icon set, keeping its aspect ratio.</summary>
        public static Image Icon(Transform parent, string icon, float size)
        {
            var img = Img(parent, "Icon " + icon, Color.white, Icons.Get(icon));
            img.preserveAspect = true;
            img.rectTransform.sizeDelta = new Vector2(size, size);
            return img;
        }

        /// <summary>Full-bleed page background: vertical blue gradient.</summary>
        public static Image PageBackground(Transform parent)
        {
            var bg = Img(parent, "Background", Theme.BgTop, Sprites.Vertical());
            bg.rectTransform.Fill();
            return bg;
        }

        public sealed class BoxRef
        {
            public RectTransform Root;   // position/size this one
            public Image Edge, Face;     // outline colour layer, fill colour layer
            public RectTransform Content => Face.rectTransform;
        }

        /// <summary>Panel with an ink outline and a lit gradient fill. Parent children to .Content.</summary>
        public static BoxRef Box(Transform parent, string name, Color fill, Color? outline = null, float outlineW = 3f, int radius = 14)
        {
            var edge = Img(parent, name, outline ?? Theme.Ink, Sprites.Rounded(radius), true);
            var face = Img(edge.transform, "Fill", fill, Sprites.Face(Mathf.Max(2, radius - (int)outlineW)), true);
            face.rectTransform.Fill(outlineW, outlineW, outlineW, outlineW);
            return new BoxRef { Root = edge.rectTransform, Edge = edge, Face = face };
        }

        static void AddOutline(GameObject go, float dx, float dy, Color col)
        {
            var o = go.AddComponent<Outline>();
            o.effectColor = col; o.effectDistance = new Vector2(dx, dy);
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter,
                                 bool shadow = true, FontStyle style = FontStyle.Normal)
        {
            var rt = Node(parent, "Text");
            var t = rt.gameObject.AddComponent<Text>();
            var f = Font;
            t.font = f; t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
            t.fontStyle = fontIsLilita ? FontStyle.Normal : style;   // Lilita is already heavy; synthetic bold smears it
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = false; t.raycastTarget = false;
            if (shadow)
            {
                var ink = new Color(Theme.Ink.r, Theme.Ink.g, Theme.Ink.b, 1f);
                if (size >= 18)
                {   // display text: thick all-round outline + soft drop shadow (Supercell lettering)
                    AddOutline(rt.gameObject, 2f, -2f, ink);
                    AddOutline(rt.gameObject, 2.8f, 0f, ink);
                    AddOutline(rt.gameObject, 0f, 2.8f, ink);
                    var sh = rt.gameObject.AddComponent<Shadow>();
                    sh.effectColor = new Color(0, 0, 0, 0.35f); sh.effectDistance = new Vector2(0, -3.5f);
                }
                else AddOutline(rt.gameObject, 1.4f, -1.4f, new Color(ink.r, ink.g, ink.b, 0.95f));
            }
            rt.Fill();
            return t;
        }

        /// <summary>Wrapping text box of fixed size (no overflow) for descriptions.</summary>
        public static Text Paragraph(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.UpperLeft)
        {
            var t = Label(parent, text, size, color, align, false);
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(Theme.Ink.r, Theme.Ink.g, Theme.Ink.b, 0.55f); sh.effectDistance = new Vector2(1f, -1.2f);
            return t;
        }

        /// <summary>
        /// Chunky button: soft shadow, ink outline, coloured lip underneath, lit gradient face, sheen, outlined label.
        /// The returned Button sits on a transparent container so the shadow can draw *under* the outline.
        /// </summary>
        public static Button Btn(Transform parent, string label, Color face, Color edge, Action onClick,
                                 float w = 160, float h = 52, int fontSize = 22, Color? textColor = null)
        {
            var root = Node(parent, "Button: " + label);
            root.sizeDelta = new Vector2(w, h);
            int r = Mathf.Clamp(Mathf.RoundToInt(h * 0.28f), 8, 18);

            var shadow = Img(root, "Shadow", new Color(0, 0, 0, 0.38f), Sprites.Rounded(r), true);
            shadow.rectTransform.Fill(2, 4, 2, -4);
            var outline = Img(root, "Outline", Theme.Ink, Sprites.Rounded(r), true, true);
            outline.rectTransform.Fill();
            var lip = Img(root, "Lip", edge, Sprites.Rounded(r - 3), true);
            lip.rectTransform.Fill(3, 3, 3, 3);
            var f = Img(root, "Face", face, Sprites.Face(r - 3), true);
            f.rectTransform.Fill(3, 3, 3, 3 + Mathf.Min(6f, h * 0.12f));
            var sheen = Img(f.transform, "Sheen", new Color(1, 1, 1, 0.2f), Sprites.Rounded(Mathf.Max(4, r - 6)), true);
            sheen.rectTransform.anchorMin = new Vector2(0, 0.52f); sheen.rectTransform.anchorMax = Vector2.one;
            sheen.rectTransform.offsetMin = new Vector2(5, 0); sheen.rectTransform.offsetMax = new Vector2(-5, -3);

            var t = Label(f.transform, label, fontSize, textColor ?? Color.white);
            t.rectTransform.Fill(2, 0, 2, 0);
            if (textColor.HasValue && textColor.Value == Theme.TextOnGold)
            {   // dark text on a gold button: swap the heavy ink outline for a light one so it stays crisp
                foreach (var o in t.GetComponents<Outline>()) o.effectColor = new Color(1f, 0.93f, 0.62f, 0.9f);
            }

            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = outline; btn.transition = Selectable.Transition.None;
            root.gameObject.AddComponent<PressFx>();
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        public static Button BtnPrimary(Transform p, string l, Action a, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Green, Theme.GreenEdge, a, w, h, fs);
        public static Button BtnGold(Transform p, string l, Action a, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Gold, Theme.GoldEdge, a, w, h, fs);
        public static Button BtnBlue(Transform p, string l, Action a, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Blue, Theme.BlueEdge, a, w, h, fs);
        public static Button BtnRed(Transform p, string l, Action a, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Red, Theme.RedEdge, a, w, h, fs);
        public static Button BtnDisabled(Transform p, string l, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Disabled, Theme.DisabledEdge, null, w, h, fs, new Color(1, 1, 1, 0.55f));

        /// <summary>Button with a price: "[coin] 400". `affordable=false` greys it (and never hides the price).</summary>
        public static Button PriceBtn(Transform parent, int price, string currencyIcon, bool affordable, Action onClick, float w = 110, float h = 40, int fs = 18)
        {
            var b = affordable ? BtnPrimary(parent, "", onClick, w, h, fs) : BtnDisabled(parent, "", w, h, fs);
            var face = b.transform.Find("Face");
            var label = face.GetComponentInChildren<Text>();
            label.text = price.ToString("N0");
            label.rectTransform.Fill((h * 0.9f), 0, 2, 0);
            label.alignment = TextAnchor.MiddleCenter;
            var ic = Icon(face, currencyIcon, h * 0.78f);
            ic.rectTransform.TL(6, (h - 6 - h * 0.78f) / 2f, h * 0.78f, h * 0.78f);
            if (!affordable) label.color = new Color(1f, 0.7f, 0.7f, 0.9f);   // keep the "can't afford" cue
            return b;
        }

        /// <summary>Make any Graphic tappable.</summary>
        public static Button Tappable(Graphic g, Action onClick, bool squash = true)
        {
            g.raycastTarget = true;
            var b = g.gameObject.AddComponent<Button>();
            b.targetGraphic = g; b.transition = Selectable.Transition.None;
            if (squash) g.gameObject.AddComponent<PressFx>();
            b.onClick.AddListener(() => onClick());
            return b;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
        }

        public static void SetAlpha(Graphic g, float a) { var c = g.color; c.a = a; g.color = c; }

        public static Image Pill(Transform parent, string name, Color fill, float w, float h)
        {
            var box = Box(parent, name, fill, Theme.Ink, 2.5f, Mathf.RoundToInt(h / 2));
            box.Root.sizeDelta = new Vector2(w, h);
            return box.Face;
        }

        /// <summary>
        /// Currency readout: dark pill with the coin overlapping its left end. Returns the value label so callers can
        /// update or count it. Only show the currencies a screen can spend (Supercell UI rule).
        /// </summary>
        public static Text CurrencyPill(Transform parent, string icon, int value, float x, float y, float w = 108, float h = 34, Action onPlus = null)
        {
            var box = Box(parent, "Currency " + icon, Theme.PanelDeep, Theme.Ink, 2.5f, (int)(h / 2));
            box.Root.TL(x, y, w, h);
            var ic = Icon(box.Root, icon, h + 8);
            ic.rectTransform.TL(-6, -4, h + 8, h + 8);
            var t = Label(box.Content, value.ToString("N0"), 17, Color.white, TextAnchor.MiddleCenter);
            t.rectTransform.Fill(h * 0.8f, 0, onPlus != null ? h * 0.85f : 6, 0);
            if (onPlus != null)
            {
                var plus = Btn(box.Root, "+", Theme.Green, Theme.GreenEdge, onPlus, h - 6, h - 6, 20);
                ((RectTransform)plus.transform).TR(3, 3, h - 6, h - 6);
            }
            return t;
        }

        /// <summary>Red pip for "there is a reason to visit"; place it on a tab/button corner.</summary>
        public static RectTransform Pip(Transform parent, float x, float y, string text = "!")
        {
            var pip = Box(parent, "Pip", Theme.Red, Color.white, 2f, 10);
            pip.Root.TL(x, y, 20, 20);
            Label(pip.Content, text, 13, Color.white);
            Anim.Pulse(pip.Root, 0.12f, 4f);
            return pip.Root;
        }

        /// <summary>Scrollable vertical list area. Returns the content rect; add a layout group to it.</summary>
        public static RectTransform ScrollArea(Transform parent, float top, float bottom, out ScrollRect scroll)
        {
            var scrollRt = Node(parent, "Scroll");
            scrollRt.anchorMin = Vector2.zero; scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(0, bottom); scrollRt.offsetMax = new Vector2(0, -top);
            scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Elastic; scroll.scrollSensitivity = 30f;
            var vp = Img(scrollRt, "Viewport", new Color(0, 0, 0, 0.01f), null, false, true);
            vp.rectTransform.Fill(); vp.gameObject.AddComponent<RectMask2D>();
            var content = Node(vp.transform, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = new Vector2(0, 100);
            scroll.viewport = vp.rectTransform; scroll.content = content;
            return content;
        }
    }
}
