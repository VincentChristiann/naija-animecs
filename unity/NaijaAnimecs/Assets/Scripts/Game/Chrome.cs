using UnityEngine;
using UnityEngine.UI;

namespace Naija.Client
{
    /// <summary>Shared screen furniture: header with title and the currencies that screen can actually spend.</summary>
    public static class Chrome
    {
        public sealed class Header
        {
            public Text Naira, Gems;
            public int NairaShown, GemsShown;
        }

        /// <summary>Title on the left; Naira / gem pills on the right (only the ones asked for).</summary>
        public static Header TopBar(RectTransform root, float top, string title, bool naira, bool gems)
        {
            var h = new Header();
            var save = App.I.Save;
            var t = Ui.Label(root, title, 30, Color.white, TextAnchor.MiddleLeft);
            t.rectTransform.TL(16, top, 190, Theme.TopBarH);
            float x = 390f - 12f;
            if (gems)
            {
                x -= 92f;
                h.Gems = Ui.CurrencyPill(root, "cur_gem", save.gems, x, top + 5, 92, 34);
                h.GemsShown = save.gems; x -= 8f;
            }
            if (naira)
            {
                x -= 110f;
                h.Naira = Ui.CurrencyPill(root, "cur_naira", save.naira, x, top + 5, 110, 34);
                h.NairaShown = save.naira;
            }
            return h;
        }

        /// <summary>Animate the pills to the current save values (call after spending or earning).</summary>
        public static void Sync(Header h)
        {
            var save = App.I.Save;
            if (h.Naira != null && h.NairaShown != save.naira) { Anim.CountTo(h.Naira, h.NairaShown, save.naira); h.NairaShown = save.naira; }
            if (h.Gems != null && h.GemsShown != save.gems) { Anim.CountTo(h.Gems, h.GemsShown, save.gems); h.GemsShown = save.gems; }
        }

        public static string Clock(double seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return (s / 3600) + ":" + ((s / 60) % 60).ToString("00") + ":" + (s % 60).ToString("00");
        }
    }
}
