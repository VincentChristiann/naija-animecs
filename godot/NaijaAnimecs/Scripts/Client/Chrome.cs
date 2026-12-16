using System;
using Godot;

namespace Naija.Client
{
    /// <summary>Shared screen furniture: title plus only the currencies this screen can spend.</summary>
    public static class Chrome
    {
        public sealed class Header { public Label Naira, Gems; public int NairaShown, GemsShown; }

        public static Header TopBar(Control root, float top, string title, bool naira, bool gems)
        {
            var h = new Header(); var save = App.I.Save;
            Ui.Label(root, title, 30, Colors.White, HorizontalAlignment.Left).TL(16, top, 190, Skin.TopBarH);
            float x = Skin.W - 12f;
            if (gems) { x -= 92f; h.Gems = Ui.CurrencyPill(root, "cur_gem", save.gems, x, top + 5, 92, 34); h.GemsShown = save.gems; x -= 8f; }
            if (naira) { x -= 110f; h.Naira = Ui.CurrencyPill(root, "cur_naira", save.naira, x, top + 5, 110, 34); h.NairaShown = save.naira; }
            return h;
        }

        public static void Sync(Header h)
        {
            if (h == null) return; var save = App.I.Save;
            if (h.Naira != null && h.NairaShown != save.naira) { Anim.CountTo(h.Naira, h.NairaShown, save.naira); h.NairaShown = save.naira; }
            if (h.Gems != null && h.GemsShown != save.gems) { Anim.CountTo(h.Gems, h.GemsShown, save.gems); h.GemsShown = save.gems; }
        }

        public static string Clock(double seconds)
        {
            int s = Math.Max(0, (int)Math.Ceiling(seconds));
            return (s / 3600) + ":" + ((s / 60) % 60).ToString("00") + ":" + (s % 60).ToString("00");
        }
    }
}
