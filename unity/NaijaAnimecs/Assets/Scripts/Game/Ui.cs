using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Naija.Client
{
    /// <summary>Runtime sprites (rounded rects, circles) so the UI needs no imported art to look right.</summary>
    public static class Sprites
    {
        static readonly Dictionary<int, Sprite> rounded = new Dictionary<int, Sprite>();
        static Sprite circle, white;

        public static Sprite Rounded(int radius)
        {
            if (rounded.TryGetValue(radius, out var s)) return s;
            int size = radius * 2 + 2;
            var tex = NewTex(size, size);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                              SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            rounded[radius] = s;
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

        static Texture2D NewTex(int w, int h) =>
            new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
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

    /// <summary>Tiny layout + widget helpers. Everything is positioned with top-left / bottom-left anchored rects.</summary>
    public static class Ui
    {
        static Font font;
        public static Font Font
        {
            get
            {
                if (font != null) return font;
                font = Resources.Load<Font>("Fonts/LilitaOne");      // optional: drop a TTF here to restyle everything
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

        public sealed class BoxRef
        {
            public RectTransform Root;   // outline layer (position/size this one)
            public Image Edge, Face;     // outline colour, fill colour
            public RectTransform Content => Face.rectTransform;
        }

        /// <summary>Rounded panel with an ink outline. Parent children to .Content.</summary>
        public static BoxRef Box(Transform parent, string name, Color fill, Color? outline = null, float outlineW = 3f, int radius = 14)
        {
            var edge = Img(parent, name, outline ?? Theme.Ink, Sprites.Rounded(radius), true);
            var face = Img(edge.transform, "Fill", fill, Sprites.Rounded(Mathf.Max(2, radius - (int)outlineW)), true);
            face.rectTransform.Fill(outlineW, outlineW, outlineW, outlineW);
            return new BoxRef { Root = edge.rectTransform, Edge = edge, Face = face };
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter,
                                 bool shadow = true, FontStyle style = FontStyle.Normal)
        {
            var rt = Node(parent, "Text");
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font; t.text = text; t.fontSize = size; t.color = color; t.alignment = align; t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = false; t.raycastTarget = false;
            if (shadow)
            {
                var o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(Theme.Ink.r, Theme.Ink.g, Theme.Ink.b, 0.9f);
                o.effectDistance = new Vector2(1.2f, -1.2f);
            }
            rt.Fill();
            return t;
        }

        /// <summary>Wrapping text box of fixed size (no overflow) for descriptions.</summary>
        public static Text Paragraph(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.UpperLeft)
        {
            var t = Label(parent, text, size, color, align, false);
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        /// <summary>Chunky Clash-style button: coloured lip underneath, glossy face, squash on press.</summary>
        public static Button Btn(Transform parent, string label, Color face, Color edge, Action onClick,
                                 float w = 160, float h = 52, int fontSize = 22, Color? textColor = null)
        {
            var box = Box(parent, "Button: " + label, edge, Theme.Ink, 3f, 14);
            box.Root.sizeDelta = new Vector2(w, h);
            // face sits above the lip
            var f = Img(box.Content, "Face", face, Sprites.Rounded(11), true);
            var frt = f.rectTransform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = new Vector2(0, 5); frt.offsetMax = Vector2.zero;
            var gloss = Img(f.transform, "Gloss", new Color(1, 1, 1, 0.22f), Sprites.Rounded(8), true);
            gloss.rectTransform.anchorMin = new Vector2(0, 0.55f); gloss.rectTransform.anchorMax = Vector2.one;
            gloss.rectTransform.offsetMin = new Vector2(4, 0); gloss.rectTransform.offsetMax = new Vector2(-4, -3);
            var t = Label(f.transform, label, fontSize, textColor ?? Color.white);
            box.Edge.raycastTarget = true;
            var btn = box.Root.gameObject.AddComponent<Button>();
            btn.targetGraphic = box.Edge; btn.transition = Selectable.Transition.None;
            box.Root.gameObject.AddComponent<PressFx>();
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        public static Button BtnPrimary(Transform p, string l, Action a, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Green, Theme.GreenEdge, a, w, h, fs);
        public static Button BtnGold(Transform p, string l, Action a, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Gold, Theme.GoldEdge, a, w, h, fs, Theme.TextOnGold);
        public static Button BtnBlue(Transform p, string l, Action a, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Blue, Theme.BlueEdge, a, w, h, fs);
        public static Button BtnRed(Transform p, string l, Action a, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Red, Theme.RedEdge, a, w, h, fs);
        public static Button BtnDisabled(Transform p, string l, float w = 160, float h = 52, int fs = 22) =>
            Btn(p, l, Theme.Disabled, Theme.DisabledEdge, null, w, h, fs, new Color(1, 1, 1, 0.5f));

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
    }
}
