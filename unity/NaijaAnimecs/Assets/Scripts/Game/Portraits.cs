using System.Collections.Generic;
using UnityEngine;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// Card portraits. Real art: drop Assets/Resources/Portraits/&lt;card_id&gt;.png. Anything missing gets a generated
    /// placeholder silhouette (tinted by rarity, hue-shifted per card) so every card is still distinguishable.
    /// </summary>
    public static class Portraits
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        static readonly HashSet<string> real = new HashSet<string>();

        public static bool IsPlaceholder(Card c) { Get(c); return !real.Contains(c.Id); }

        public static Sprite Get(Card c)
        {
            if (cache.TryGetValue(c.Id, out var s)) return s;
            var tex = Resources.Load<Texture2D>("Portraits/" + c.Id);
            if (tex != null)
            {
                s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                real.Add(c.Id);
            }
            else s = MakePlaceholder(c);
            cache[c.Id] = s;
            return s;
        }

        static Sprite MakePlaceholder(Card c)
        {
            const int w = 128, h = 160;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            Color dark = Theme.RarityDark(c.Rarity), baseC = Theme.RarityBase(c.Rarity);
            // per-card hue shift so placeholders differ
            int hash = Mathf.Abs(c.Id.GetHashCode());
            Color.RGBToHSV(baseC, out float bh, out float bs, out float bv);
            Color body = Color.HSVToRGB((bh + (hash % 40) / 200f) % 1f, bs * 0.85f, bv);
            Color.RGBToHSV(dark, out float dh, out float ds, out float dv);
            Color bgTop = Color.HSVToRGB((dh + (hash % 40) / 200f) % 1f, ds, dv * 0.65f);
            Color bgBot = Color.HSVToRGB((dh + (hash % 40) / 200f) % 1f, ds, dv);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                Color bg = Color.Lerp(bgBot, bgTop, y / (float)h);
                for (int x = 0; x < w; x++)
                {
                    // head ellipse + shoulders ellipse
                    float hx = (x - 64f) / 24f, hy = (y - 104f) / 28f;
                    float sx = (x - 64f) / 52f, sy = (y - 30f) / 46f;
                    bool inShape = hx * hx + hy * hy < 1f || sx * sx + sy * sy < 1f;
                    px[y * w + x] = inShape ? (Color32)body : (Color32)bg;
                }
            }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
