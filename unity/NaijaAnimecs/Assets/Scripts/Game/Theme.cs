using UnityEngine;

namespace Naija.Client
{
    /// <summary>
    /// Design tokens. Colour roles follow the Clash Royale analysis in docs/design/ui-spec.md:
    /// gold = the single key action, green = transactional, red = alerts/destructive, blue = dominant background.
    /// </summary>
    public static class Theme
    {
        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        // ---- backgrounds & surfaces (blue family) ----
        public static readonly Color BgTop = Hex("#2B4AB8"), BgBottom = Hex("#14236B");
        public static readonly Color BgApp = Hex("#14236B");
        public static readonly Color Panel = Hex("#2644A0");          // standard panel face
        public static readonly Color PanelRaised = Hex("#3A5BC7");    // raised / interactive surface
        public static readonly Color PanelDeep = Hex("#14204F");      // recessed wells, pills, bars
        public static readonly Color Ink = Hex("#0A0F2E");            // outline colour for everything

        // ---- text ----
        public static readonly Color TextPrimary = Color.white;
        public static readonly Color TextSecondary = Hex("#B9C6F2");
        public static readonly Color TextGold = Hex("#FFD65C");
        public static readonly Color TextOnGold = Hex("#3A2400");

        // ---- action colours (face, edge/lip) ----
        public static readonly Color Green = Hex("#3CC15A"), GreenEdge = Hex("#1F7A35");
        public static readonly Color Gold = Hex("#FFC83D"), GoldEdge = Hex("#B87800");
        public static readonly Color Blue = Hex("#3DA5FF"), BlueEdge = Hex("#1D5FB8");
        public static readonly Color Red = Hex("#FF4F4F"), RedEdge = Hex("#A82424");
        public static readonly Color Disabled = Hex("#5C6A9E"), DisabledEdge = Hex("#36406E");

        // ---- currencies & stats ----
        public static readonly Color Naira = Hex("#FFC83D"), Gem = Hex("#B15CFF");
        public static readonly Color Vibes = Hex("#4FE3F5"), VibesDark = Hex("#14606B");
        public static readonly Color Hype = Hex("#FF8A1F"), HypeDark = Hex("#8A4300");
        public static readonly Color Hp = Hex("#4ADE80"), Atk = Hex("#FF8A1F"), Def = Hex("#8CC8FF");
        public static readonly Color Ally = Hex("#3CC15A"), Enemy = Hex("#FF4F4F");

        public static Color RarityBase(Naija.Core.Rarity r)
        {
            switch (r)
            {
                case Naija.Core.Rarity.Common: return Hex("#9AA7B8");
                case Naija.Core.Rarity.Rare: return Hex("#3DA5FF");
                case Naija.Core.Rarity.Epic: return Hex("#B15CFF");
                case Naija.Core.Rarity.Unique: return Hex("#FF4F9A");
                default: return Hex("#FFC83D");
            }
        }

        public static Color RarityDark(Naija.Core.Rarity r)
        {
            switch (r)
            {
                case Naija.Core.Rarity.Common: return Hex("#5B6678");
                case Naija.Core.Rarity.Rare: return Hex("#1D5FB8");
                case Naija.Core.Rarity.Epic: return Hex("#6A2DB5");
                case Naija.Core.Rarity.Unique: return Hex("#B22B68");
                default: return Hex("#B87800");
            }
        }

        public static Color Shade(Color c, float f) => new Color(c.r * f, c.g * f, c.b * f, c.a);
        public static Color Lighten(Color c, float f) => new Color(c.r + (1 - c.r) * f, c.g + (1 - c.g) * f, c.b + (1 - c.b) * f, c.a);

        public const float RefW = 390f, RefH = 844f;
        public const float NavH = 84f;      // bottom navigation bar height (without safe-area inset)
        public const float TopBarH = 44f;
    }
}
