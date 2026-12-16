using Godot;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>Design tokens (see docs/design/ui-spec.md). Gold = the one key action, green = transactional, red = alerts.</summary>
    public static class Skin
    {
        public static Color Hex(string h) => Color.FromHtml(h);

        public const float W = 390f;            // reference width of the layout
        public const float NavH = 84f;
        public const float TopBarH = 44f;

        public static readonly Color BgTop = Hex("#2B4AB8"), BgBottom = Hex("#14236B");
        public static readonly Color Panel = Hex("#2644A0"), PanelRaised = Hex("#3A5BC7"), PanelDeep = Hex("#14204F");
        public static readonly Color Ink = Hex("#0A0F2E");

        public static readonly Color TextSecondary = Hex("#B9C6F2"), TextGold = Hex("#FFD65C"), TextOnGold = Hex("#3A2400");

        public static readonly Color Green = Hex("#3CC15A"), GreenEdge = Hex("#1F7A35");
        public static readonly Color Gold = Hex("#FFC83D"), GoldEdge = Hex("#B87800");
        public static readonly Color Blue = Hex("#3DA5FF"), BlueEdge = Hex("#1D5FB8");
        public static readonly Color Red = Hex("#FF4F4F"), RedEdge = Hex("#A82424");
        public static readonly Color Disabled = Hex("#5C6A9E"), DisabledEdge = Hex("#36406E");
        public static readonly Color Purple = Hex("#B15CFF"), PurpleEdge = Hex("#6A2DB5");

        public static readonly Color Naira = Hex("#FFC83D"), Gem = Hex("#B15CFF");
        public static readonly Color Vibes = Hex("#4FE3F5");
        public static readonly Color Hype = Hex("#FF8A1F"), HypeDark = Hex("#8A4300");
        public static readonly Color Hp = Hex("#4ADE80"), Atk = Hex("#FF8A1F"), Def = Hex("#8CC8FF");
        public static readonly Color Ally = Hex("#3CC15A"), Enemy = Hex("#FF4F4F");

        public static Color RarityBase(Rarity r) => r switch
        {
            Rarity.Common => Hex("#9AA7B8"), Rarity.Rare => Hex("#3DA5FF"), Rarity.Epic => Hex("#B15CFF"),
            Rarity.Unique => Hex("#FF4F9A"), _ => Hex("#FFC83D")
        };
        public static Color RarityDark(Rarity r) => r switch
        {
            Rarity.Common => Hex("#5B6678"), Rarity.Rare => Hex("#1D5FB8"), Rarity.Epic => Hex("#6A2DB5"),
            Rarity.Unique => Hex("#B22B68"), _ => Hex("#B87800")
        };

        public static Color Shade(Color c, float f) => new Color(c.R * f, c.G * f, c.B * f, c.A);
        public static Color Lighten(Color c, float f) => new Color(c.R + (1 - c.R) * f, c.G + (1 - c.G) * f, c.B + (1 - c.B) * f, c.A);
        public static Color A(Color c, float a) => new Color(c.R, c.G, c.B, a);
    }
}
