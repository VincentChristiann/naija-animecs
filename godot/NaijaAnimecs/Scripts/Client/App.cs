using System;
using System.Linq;
using Godot;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>Scene root: owns the save, the current page, the overlay layer, toasts and the card sheet.</summary>
    public partial class App : Control
    {
        public static App I;
        public SaveData Local;
        /// <summary>The profile in use: the server profile while logged in, otherwise the offline save.</summary>
        public SaveData Save => Online?.Profile ?? Local;
        public Naija.Net.Online Online;
        public Control Overlay { get; private set; }
        public float CanvasHeight => Size.Y;
        public float Top = 12f, Bottom = 0f;
        Control pageHost; Control toast; ColorRect fade; Page current;

        public override void _Ready()
        {
            I = this;
            Local = SaveData.Load();
            Online = new Naija.Net.Online(this);
            AddChild(new AudioHub());
            this.Fill();
            pageHost = new Control { MouseFilter = MouseFilterEnum.Ignore }; AddChild(pageHost); pageHost.Fill();
            Overlay = new Control { MouseFilter = MouseFilterEnum.Ignore }; AddChild(Overlay); Overlay.Fill();
            fade = new ColorRect { Color = new Color(0.04f, 0.07f, 0.25f, 0), MouseFilter = MouseFilterEnum.Ignore }; AddChild(fade); fade.Fill();
            ComputeInsets();
            GetViewport().SizeChanged += () => { if (current != null) Go(NewSame(current)); };
            Start();
            if (System.Environment.GetEnvironmentVariable("NAIJA_PAGE") == null) Online.TryResume();
        }

        static Page NewSame(Page p) => p.Clone();

        public override void _Process(double delta) => Online?.Pump();

        void ComputeInsets()
        {
            try
            {
                var safe = DisplayServer.GetDisplaySafeArea(); var win = DisplayServer.WindowGetSize();
                if (win.X > 0 && safe.Size.X > 0)
                {
                    float scale = win.X / Skin.W;
                    Top = Mathf.Max(12f, safe.Position.Y / scale + 6f);
                    Bottom = Mathf.Max(0f, (win.Y - safe.End.Y) / scale);
                }
            }
            catch { }
        }

        public SignalAwaiter Wait(float seconds) => ToSignal(GetTree().CreateTimer(seconds), "timeout");

        // ------------------------------------------------------------------ navigation
        public void Go(Page page)
        {
            foreach (var c in pageHost.GetChildren()) c.QueueFree();
            foreach (var c in Overlay.GetChildren()) c.QueueFree();
            toast = null; current = page;
            if (AudioHub.I != null) AudioHub.Music(page is BattlePage ? "battle" : "menu");
            pageHost.AddChild(page);
            page.Fill();
            page.Build(Top, Bottom);
            FadeIn();
        }

        void FadeIn()
        {
            fade.Color = new Color(0.04f, 0.07f, 0.25f, 0.55f);
            var tw = fade.CreateTween(); tw.TweenProperty(fade, "color:a", 0f, 0.22f);
        }

        public void Toast(string msg)
        {
            toast?.QueueFree();
            var box = Ui.Panel(Overlay, Skin.PanelDeep, Skin.Gold, 16, 2.5f, true);
            box.BC(0, Bottom + 110, 330, 46); box.SetAnchorsPreset(LayoutPreset.CenterBottom);
            box.OffsetLeft = -165; box.OffsetRight = 165; box.OffsetBottom = -(Bottom + 110); box.OffsetTop = -(Bottom + 110) - 46;
            var t = Ui.Label(box, msg, 16, Colors.White); t.Fill(10, 2, 10, 2); t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            toast = box;
            var tw = box.CreateTween(); tw.TweenInterval(1.7); tw.TweenProperty(box, "modulate:a", 0f, 0.2f); tw.TweenCallback(Callable.From(box.QueueFree));
        }

        // ------------------------------------------------------------------ card sheet
        /// <summary>Card sheet (tap outside to close). Optional primary action, e.g. ADD TO DECK / REMOVE in the deck builder.</summary>
        public void ShowCardDetail(Card c, string actionLabel = null, Action action = null, bool destructive = false, string note = null, int buyPrice = -1, Action buy = null)
        {
            var scrim = Ui.Rect(Overlay, new Color(0.02f, 0.03f, 0.12f, 0.74f)); scrim.Fill(); scrim.MouseFilter = MouseFilterEnum.Stop;
            Ui.Tappable(scrim, scrim.QueueFree, false);

            int rows = c.Moves.Length + (c.HasPassive ? 1 : 0);
            float sheetH = 56 + rows * 62 + (string.IsNullOrEmpty(note) ? 0 : 30) + (buyPrice >= 0 ? 58 : 0) + 68 + 8;
            float cardW = 168f, cardH = cardW * CardView.H / CardView.W;
            float block = cardH - 24 + sheetH;
            float top = Mathf.Max(16f, (CanvasHeight - block) / 2f - 10f);

            var host = Ui.Node(scrim, "Sheet"); host.TC(0, top, 358, block);
            var sheet = Ui.Panel(host, Skin.Panel, Skin.Ink, 22, 3.5f, true); sheet.TL(0, cardH - 24, 358, sheetH);
            Ui.Tappable(sheet, () => { }, false); sheet.MouseFilter = MouseFilterEnum.Stop;
            Ui.Label(sheet, c.Title + "  ·  " + c.Archetype, 14, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, 30, 358, 22);

            float y = 56;
            if (c.HasPassive) { InfoRow(sheet, y, "PASSIVE", c.PassiveName, c.PassiveDesc, Skin.RarityBase(c.Rarity)); y += 62; }
            foreach (var m in c.Moves) { InfoRow(sheet, y, "COST " + m.Cost + "  ·  CD " + m.Cooldown, m.Name, m.Description, Skin.Vibes); y += 62; }
            if (!string.IsNullOrEmpty(note)) { Ui.Label(sheet, note, 14, Skin.TextGold, HorizontalAlignment.Center, false).TL(0, y, 358, 26); y += 30; }

            if (buyPrice >= 0)
            {
                var row = Ui.Panel(sheet, Skin.PanelDeep, Skin.Gold, 12, 2.5f, false); row.TL(12, y, 334, 50);
                Ui.Label(row, "Buy a copy", 16, Colors.White, HorizontalAlignment.Left).TL(12, 2, 150, 26);
                Ui.Label(row, "market price", 11, Skin.TextSecondary, HorizontalAlignment.Left, false).TL(12, 28, 150, 16);
                bool can = Save.naira >= buyPrice;
                Ui.PriceBtn(row, buyPrice, "cur_jara", can, () => { scrim.QueueFree(); buy(); }, 160, 40, 20).TR(6, 4, 160, 40);
                y += 58;
            }
            if (action == null) Ui.BtnBlue(sheet, "Close", scrim.QueueFree, 200, 48, 20).TL(79, y + 8, 200, 48);
            else
            {
                Ui.BtnBlue(sheet, "Back", scrim.QueueFree, 110, 48, 20).TL(14, y + 8, 110, 48);
                Action go = () => { scrim.QueueFree(); action(); };
                (destructive ? Ui.BtnRed(sheet, actionLabel, go, 210, 48, 20) : Ui.BtnGold(sheet, actionLabel, go, 210, 48, 20)).TL(134, y + 8, 210, 48);
            }
            var card = CardView.Build(host, c, cardW); card.TL((358 - cardW) / 2f, 0, cardW, cardH);
            Anim.PopIn(host, 0f, 0.26f);
        }

        static void InfoRow(Control parent, float y, string kicker, string title, string body, Color accent)
        {
            var row = Ui.Panel(parent, Skin.PanelDeep, accent, 12, 2.5f, false); row.TL(12, y, 334, 56);
            Ui.Label(row, title, 16, Colors.White, HorizontalAlignment.Left).TL(9, 2, 210, 22);
            Ui.Label(row, kicker, 11, accent, HorizontalAlignment.Right, false).TL(150, 5, 176, 16);
            Ui.Paragraph(row, body, 13, Skin.TextSecondary).TL(9, 24, 316, 30);
        }

        // ------------------------------------------------------------------ start / demo hooks
        void Start()
        {
            string which = System.Environment.GetEnvironmentVariable("NAIJA_PAGE") ?? "home";
            Demo.Open(this, which);
            var shot = System.Environment.GetEnvironmentVariable("NAIJA_SHOT");
            if (!string.IsNullOrEmpty(shot)) Demo.Capture(this, shot);
        }
    }
}
