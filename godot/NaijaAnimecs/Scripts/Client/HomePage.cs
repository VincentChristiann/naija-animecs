using System;
using System.Linq;
using Godot;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// "Battle" tab: arena scene with your strongest fighters, your deck at a glance, the free-pack slot, one big Battle button.
    /// Gold is reserved for that button (colour-role rule in docs/design/ui-spec.md).
    /// </summary>
    public partial class HomePage : Page
    {
        Label packTimer; Ui.GameButton packOpen;

        public override void Build(float top, float bottom)
        {
            var save = app.Save;
            Ui.PageBackground(this);

            float navH = NavBar.Height(bottom);
            float canvasH = app.CanvasHeight;
            const float deckH = 176f, packH = 54f, ctaH = 66f, gap = 10f;
            float arenaY = top + 54f;
            float fixedBelow = gap + deckH + gap + packH + gap + ctaH + 14f + navH;
            float arenaH = Mathf.Clamp(canvasH - arenaY - fixedBelow, 190f, 420f);

            TopBar(top, save);
            Arena(arenaY, arenaH, save);

            float y = arenaY + arenaH + gap;
            DeckStrip(y, deckH, save); y += deckH + gap;
            PackSlot(y, packH, save);

            var cta = Ui.BtnGold(this, "BATTLE!", () => app.Go(new BattlePage()), 222, ctaH, 32);
            cta.BC(-59, navH + 12, 222, ctaH);
            Anim.Pulse(cta, 0.025f, 2.4f);
            var onl = Ui.BtnBlue(this, app.Online.LoggedIn ? "ONLINE" : "ONLINE", () => app.Go(new OnlinePage()), 112, ctaH, 20);
            onl.BC(114, navH + 12, 112, ctaH);

            NavBar.Build(this, Tab.Battle, bottom);
            var t = new Godot.Timer { WaitTime = 0.5, Autostart = true }; AddChild(t); t.Timeout += UpdateTimer;
        }

        // ------------------------------------------------------------------ top bar
        void TopBar(float top, SaveData save)
        {
            var badge = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 22, 2.5f, true); badge.TL(12, top, 170, 46);
            Ui.Tappable(badge, () => SettingsOverlay.Show(app), false);
            var face = Ui.Panel(badge, Skin.Green, Skin.Ink, 21, 2.5f, false); face.TL(2, 2, 42, 42);
            Ui.Label(face, save.playerName.Substring(0, 1).ToUpperInvariant(), 24, Colors.White).Fill(0, 0, 0, 2);
            Ui.Label(badge, save.playerName, 18, Colors.White, HorizontalAlignment.Left).TL(52, 2, 112, 24);
            Ui.Label(badge, save.trophies + " trophies", 12, Skin.TextGold, HorizontalAlignment.Left, false).TL(52, 24, 112, 18);
            Ui.CurrencyPill(this, "cur_naira", save.naira, 192, top + 6, 100, 34);
            Ui.CurrencyPill(this, "cur_gem", save.gems, 298, top + 6, 80, 34);
        }

        // ------------------------------------------------------------------ arena
        void Arena(float y, float h, SaveData save)
        {
            var frame = Ui.Panel(this, Skin.Hex("#5B3FA8"), Skin.Ink, 12, 3.5f, true); frame.TL(12, y, 366, h);
            var scene = Ui.Node(frame, "Scene"); scene.Fill(3, 3, 3, 3);
            var clip = Ui.Panel(scene, Skin.Hex("#7B55D8"), null, 0, 0, false); clip.Fill();
            clip.ClipContents = true;
            float sw = 360, sh = h - 6;

            Ui.Gradient(clip, Skin.Hex("#4B3AB0"), Skin.Hex("#E7745F")).Fill();
            var glow = Ui.Panel(clip, new Color(1f, 0.62f, 0.25f, 0.22f), null, 999, 0, false); glow.Center(sh * 0.8f, sh * 0.8f, 0, -sh * 0.10f);
            var sun = Ui.Panel(clip, Skin.Gold, null, 999, 0, false); sun.Center(sh * 0.34f, sh * 0.34f, 0, -sh * 0.12f);

            Skyline(clip, sw, sh, 0.30f, Skin.Hex("#3B2E8A"), 7, 0.34f, 11);
            Skyline(clip, sw, sh, 0.16f, Skin.Hex("#1B1F66"), 9, 0.30f, 5);
            var ground = Ui.Rect(clip, Skin.Hex("#101A58")); ground.TL(0, sh * 0.86f, sw, sh * 0.14f);
            Ui.Rect(clip, new Color(1, 1, 1, 0.14f)).TL(0, sh * 0.86f, sw, 3);

            var stars = save.DeckCards().OrderByDescending(c => (int)c.Rarity).ThenByDescending(c => c.Cost).Take(3).ToList();
            float cw = Mathf.Min(106f, sh * 0.44f);
            for (int i = 0; i < stars.Count; i++)
            {
                int slot = i == 0 ? 1 : (i == 1 ? 0 : 2);                    // best in the middle
                float w = cw * (i == 0 ? 1.14f : 1f);
                var m = CardView.Mini(clip, stars[i], w);
                float x = sw / 2f + (slot - 1) * (cw + 10f) - w / 2f;
                m.TL(x, sh * 0.92f - w * 1.28f, w, w * 1.28f);
                Anim.PopIn(m, 0.1f + 0.08f * i, 0.35f);
            }

            var ring = new Panel { MouseFilter = MouseFilterEnum.Ignore };
            var rsb = Ui.Style(new Color(0, 0, 0, 0), Skin.Ink, 12, 3.5f); rsb.DrawCenter = false; ring.AddThemeStyleboxOverride("panel", rsb);
            frame.AddChild(ring); ring.Fill();
            var plaque = Ui.Panel(this, Skin.Gold, Skin.Ink, 14, 3f, true); plaque.TL(12 + (366 - 210) / 2f, y - 14, 210, 34);
            Ui.Label(plaque, "LAGOS ARENA", 20, Skin.TextOnGold, HorizontalAlignment.Center, false).Fill(0, 0, 0, 2);
        }

        static void Skyline(Control parent, float w, float h, float baseline, Color col, int count, float maxH, int seed)
        {
            var rng = new Random(seed);
            float step = w / count;
            for (int i = 0; i < count; i++)
            {
                float bh = h * (0.14f + (float)rng.NextDouble() * maxH);
                float bw = step * (0.80f + (float)rng.NextDouble() * 0.28f);
                float bx = i * step - 4, by = h * (1f - baseline - 0.22f) - bh + h * 0.22f;
                by = h * 0.86f - bh + h * baseline * 0.2f;
                var b = Ui.Rect(parent, col); b.TL(bx, by, bw, h * 0.86f - by + 1);
                int rows = Math.Max(1, (int)(bh / 16f));
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < 2; c++)
                        if (rng.Next(3) != 0)
                            Ui.Rect(b, new Color(1f, 0.85f, 0.4f, 0.8f)).TL(5 + c * bw * 0.45f, 6 + r * 15, Math.Max(3, bw * 0.2f), 6);
            }
        }

        // ------------------------------------------------------------------ deck strip
        void DeckStrip(float y, float h, SaveData save)
        {
            var panel = Ui.Panel(this, Skin.Panel, Skin.Ink, 18, 3f, true); panel.TL(12, y, 366, h);
            Ui.Tappable(panel, () => app.Go(new DeckPage()), false);
            var cards = save.DeckCards().OrderBy(c => c.Cost).ThenBy(c => (int)c.Rarity).ToList();
            string err = save.DeckProblem();
            Ui.Label(panel, "YOUR DECK", 19, Colors.White, HorizontalAlignment.Left).TL(12, 3, 150, 26);
            string right = cards.Count == 0 ? "tap to build" : $"avg cost {cards.Average(c => c.Cost):0.0}   ·   tap to edit";
            Ui.Label(panel, err == null ? right : err, 12, err == null ? Skin.TextSecondary : Skin.TextGold, HorizontalAlignment.Right, false).TL(100, 5, 252, 22);

            float tile = 54f, g = (360f - 10f - 6 * tile) / 5f;
            for (int i = 0; i < Game.DeckSize; i++)
            {
                int row = i / 6, col = i % 6;
                float x = 8 + col * (tile + g), yy = 32 + row * (tile * 1.28f + 4);
                if (i < cards.Count) CardView.Mini(panel, cards[i], tile).TL(x, yy, tile, tile * 1.28f);
                else
                {
                    var empty = Ui.Panel(panel, Skin.PanelDeep, Skin.Hex("#3A5BC7"), 8, 2f, false); empty.TL(x, yy, tile, tile * 1.28f);
                    Ui.Label(empty, "+", 22, Skin.Hex("#5C6A9E"), HorizontalAlignment.Center, false).Fill();
                }
            }
        }

        // ------------------------------------------------------------------ free pack
        void PackSlot(float y, float h, SaveData save)
        {
            bool starter = !save.starterClaimed;
            var slot = Ui.Panel(this, starter ? Skin.Hex("#5B4A12") : Skin.PanelRaised, starter ? Skin.Gold : Skin.Ink, 16, 3f, true); slot.TL(12, y, 366, h);
            var art = ShopPage.PackArt(slot, starter ? Skin.Gold : Skin.Green, 30, 40); art.TL(12, 7, 30, 40);
            Ui.Label(slot, starter ? "STARTER PACK" : "FREE PACK", 20, starter ? Skin.TextGold : Colors.White, HorizontalAlignment.Left).TL(54, 3, 200, 26);
            packTimer = Ui.Label(slot, "", 14, Skin.TextGold, HorizontalAlignment.Left, false); packTimer.TL(54, 28, 170, 20);
            packOpen = Ui.BtnPrimary(slot, "OPEN", () => app.Go(starter ? new ShopPage(false, true) : new ShopPage(true)), 92, 40, 20); packOpen.TR(8, 7, 92, 40);
            Anim.Pulse(packOpen, 0.05f, 3.2f);
            Ui.Tappable(slot, () => app.Go(new ShopPage()), false);
            UpdateTimer();
        }

        void UpdateTimer()
        {
            if (packTimer == null) return;
            if (!app.Save.starterClaimed) { packTimer.Text = "Your first 3 cards. Tap OPEN!"; Ui.SetColor(packTimer, Skin.Hp); packOpen.Visible = true; return; }
            bool ready = app.Save.FreePackReady;
            packTimer.Text = ready ? "Ready to open!" : "Next in " + Chrome.Clock(app.Save.FreePackSecondsLeft());
            Ui.SetColor(packTimer, ready ? Skin.Hp : Skin.TextGold);
            packOpen.Visible = ready;
        }
    }
}
