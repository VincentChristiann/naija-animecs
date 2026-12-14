using UnityEngine;

namespace Naija.Client
{
    /// <summary>Design tokens, mirrored from the Figma "Naija Arcade" kit (variables in the Color collection).</summary>
    public static class Theme
    {
        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        public static readonly Color BgApp = Hex("#0B0F1E");
        public static readonly Color Panel = Hex("#151C38");
        public static readonly Color PanelRaised = Hex("#1F2850");
        public static readonly Color PanelDeep = Hex("#0F1429");
        public static readonly Color Ink = Hex("#1A1033");

        public static readonly Color TextPrimary = Color.white;
        public static readonly Color TextSecondary = Hex("#A8B3D6");
        public static readonly Color TextGold = Hex("#FFC83D");
        public static readonly Color TextOnGold = Hex("#2B1A00");

        public static readonly Color Green = Hex("#00A859"), GreenEdge = Hex("#007A3F");
        public static readonly Color Gold = Hex("#FFC83D"), GoldEdge = Hex("#C98F0A");
        public static readonly Color Blue = Hex("#3DA5FF"), BlueEdge = Hex("#1F6FC4");
        public static readonly Color Red = Hex("#FF4F4F"), RedEdge = Hex("#B52A2A");
        public static readonly Color Disabled = Hex("#3A4478"), DisabledEdge = Hex("#262D54");

        public static readonly Color Naira = Hex("#FFC83D"), Gem = Hex("#B15CFF");
        public static readonly Color Vibes = Hex("#4FE3F5"), VibesDark = Hex("#14606B");
        public static readonly Color Hype = Hex("#FF8A1F"), HypeDark = Hex("#8A4300");
        public static readonly Color Hp = Hex("#4ADE80"), Atk = Hex("#FF8A1F"), Def = Hex("#8CC8FF");
        public static readonly Color Ally = Hex("#00A859"), Enemy = Hex("#FF4F4F");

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

        public const float RefW = 390f, RefH = 844f;
    }
}
