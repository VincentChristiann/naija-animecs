using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// "Battle" tab: arena scene with your strongest fighters, your deck at a glance, the free-pack slot, one big Battle button.
    /// Gold is reserved for that button (colour-role rule in docs/design/ui-spec.md).
    /// </summary>
    public class HomePage : Page
    {
        Text packTimer;
        Button packOpen;

        public override void Build(RectTransform root, float top, float bottom)
        {
            var save = app.Save;
            Ui.PageBackground(root);

            float navH = NavBar.Height(bottom);
            float canvasH = app.CanvasHeight;
            const float deckH = 176f, packH = 54f, ctaH = 66f, gap = 10f;
            float arenaY = top + 52f;
            float fixedBelow = gap + deckH + gap + packH + gap + ctaH + 14f + navH;
            float arenaH = Mathf.Clamp(canvasH - arenaY - fixedBelow, 190f, 290f);

            TopBar(root, top, save);
            Arena(root, arenaY, arenaH, save);

            float y = arenaY + arenaH + gap;
            DeckStrip(root, y, deckH, save); y += deckH + gap;
            PackSlot(root, y, packH, save); y += packH + gap;

            var cta = Ui.BtnGold(root, "BATTLE!", () => app.Go(new BattlePage()), 340, ctaH, 34);
            var crt = (RectTransform)cta.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0); crt.pivot = new Vector2(0.5f, 0);
            crt.anchoredPosition = new Vector2(0, navH + 12); crt.sizeDelta = new Vector2(340, ctaH);
            Anim.Pulse(cta.transform, 0.025f, 2.4f);

            NavBar.Build(root, Tab.Battle, bottom);
            app.Run(TimerLoop());
        }

        // ------------------------------------------------------------------ top bar
        void TopBar(RectTransform root, float top, SaveData save)
        {
            var badge = Ui.Box(root, "Player", Theme.PanelDeep, Theme.Ink, 2.5f, 22);
            badge.Root.TL(12, top, 170, 44);
            var face = Ui.Box(badge.Root, "Avatar", Theme.Green, Theme.Ink, 2.5f, 20);
            face.Root.TL(2, 2, 40, 40);
            Ui.Label(face.Content, save.playerName.Substring(0, 1).ToUpperInvariant(), 24, Color.white);
            Ui.Label(badge.Content, save.playerName, 18, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(46, 0, 118, 24);
            var tro = Ui.Label(badge.Content, save.trophies + " trophies", 12, Theme.TextGold, TextAnchor.MiddleLeft, false);
            tro.rectTransform.TL(46, 22, 118, 18);

            Ui.CurrencyPill(root, "cur_naira", save.naira, 192, top + 5, 100, 34);
            Ui.CurrencyPill(root, "cur_gem", save.gems, 298, top + 5, 80, 34);
        }

        // ------------------------------------------------------------------ arena
        void Arena(RectTransform root, float y, float h, SaveData save)
        {
            var frame = Ui.Box(root, "Arena", Theme.Hex("#5B3FA8"), Theme.Ink, 3.5f, 22);
            frame.Root.TL(12, y, 366, h);
            frame.Face.gameObject.AddComponent<Mask>().showMaskGraphic = false;   // rounded clipping for the scene
            var scene = frame.Content;

            var sky = Ui.Img(scene, "Sky", Theme.Hex("#7B55D8"), Sprites.Vertical()); sky.rectTransform.Fill();
            var glow = Ui.Img(scene, "SunGlow", new Color(1f, 0.62f, 0.25f, 0.45f), Sprites.Circle());
            glow.rectTransform.anchorMin = glow.rectTransform.anchorMax = new Vector2(0.5f, 0.42f);
            glow.rectTransform.sizeDelta = new Vector2(h * 1.15f, h * 1.15f);
            var sun = Ui.Img(scene, "Sun", Theme.Gold, Sprites.Circle());
            sun.rectTransform.anchorMin = sun.rectTransform.anchorMax = new Vector2(0.5f, 0.42f);
            sun.rectTransform.sizeDelta = new Vector2(h * 0.36f, h * 0.36f);

            // two skyline layers with lit windows
            Skyline(scene, h, 0.40f, Theme.Hex("#3B2E8A"), 7, 0.34f, 11);
            Skyline(scene, h, 0.26f, Theme.Hex("#1B1F66"), 9, 0.30f, 5);
            var ground = Ui.Img(scene, "Ground", Theme.Hex("#101A58"));
            ground.rectTransform.anchorMin = new Vector2(0, 0); ground.rectTransform.anchorMax = new Vector2(1, 0);
            ground.rectTransform.pivot = new Vector2(0.5f, 0); ground.rectTransform.sizeDelta = new Vector2(0, h * 0.22f);
            var lane = Ui.Img(scene, "Lane", new Color(1, 1, 1, 0.12f));
            lane.rectTransform.anchorMin = new Vector2(0, 0); lane.rectTransform.anchorMax = new Vector2(1, 0);
            lane.rectTransform.pivot = new Vector2(0.5f, 0); lane.rectTransform.sizeDelta = new Vector2(0, 3);
            lane.rectTransform.anchoredPosition = new Vector2(0, h * 0.22f);

            // the three rarest fighters in your deck stand on the floor
            var stars = save.DeckCards().OrderByDescending(c => (int)c.Rarity).ThenByDescending(c => c.Cost).Take(3).ToList();
            float cw = Mathf.Min(96f, h * 0.44f);
            for (int i = 0; i < stars.Count; i++)
            {
                int slot = i == 0 ? 1 : (i == 1 ? 0 : 2);                    // best in the middle
                float scale = i == 0 ? 1.12f : 1f;
                float w = cw * scale;
                var m = CardView.Mini(scene, stars[i], w);
                float x = 366f / 2f + (slot - 1) * (cw + 12f) - w / 2f;
                m.TL(x, h - w * 1.28f - h * 0.08f - 7, 100, 128);
                Anim.PopIn(m, 0.1f + 0.08f * i, 0.35f);
            }

            // plaque
            var plaque = Ui.Box(root, "Plaque", Theme.Gold, Theme.Ink, 3f, 14);
            plaque.Root.TL(12 + (366 - 210) / 2f, y - 12, 210, 34);
            Ui.Label(plaque.Content, "LAGOS ARENA", 20, Theme.TextOnGold);
            foreach (var o in plaque.Content.GetComponentsInChildren<Outline>()) o.effectColor = new Color(1f, 0.93f, 0.62f, 0.9f);
        }

        static void Skyline(RectTransform parent, float h, float baseline, Color col, int count, float maxH, int seed)
        {
            var rng = new System.Random(seed);
            float w = 366f / count;
            for (int i = 0; i < count; i++)
            {
                float bh = h * (0.12f + (float)rng.NextDouble() * maxH);
                float bw = w * (0.78f + (float)rng.NextDouble() * 0.28f);
                var b = Ui.Img(parent, "Tower", col);
                b.rectTransform.anchorMin = b.rectTransform.anchorMax = new Vector2(0, 0); b.rectTransform.pivot = new Vector2(0, 0);
                b.rectTransform.anchoredPosition = new Vector2(i * w - 4, h * baseline * 0.55f);
                b.rectTransform.sizeDelta = new Vector2(bw, bh);
                int rows = Mathf.Max(1, (int)(bh / 16f));
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < 2; c++)
                        if (rng.Next(3) != 0)
                        {
                            var win = Ui.Img(b.transform, "Window", new Color(1f, 0.85f, 0.4f, 0.8f));
                            win.rectTransform.anchorMin = win.rectTransform.anchorMax = new Vector2(0, 0); win.rectTransform.pivot = new Vector2(0, 0);
                            win.rectTransform.anchoredPosition = new Vector2(5 + c * (bw * 0.45f), 5 + r * 15);
                            win.rectTransform.sizeDelta = new Vector2(Mathf.Max(3, bw * 0.2f), 6);
                        }
            }
        }

        // ------------------------------------------------------------------ deck
        void DeckStrip(RectTransform root, float y, float h, SaveData save)
        {
            var panel = Ui.Box(root, "Deck", Theme.Panel, Theme.Ink, 3f, 18);
            panel.Root.TL(12, y, 366, h);
            Ui.Tappable(panel.Edge, () => app.Go(new DeckPage()), false);
            var cards = save.DeckCards().OrderBy(c => c.Cost).ThenBy(c => (int)c.Rarity).ToList();
            string err = Decks.Validate(cards, save.Owned());
            Ui.Label(panel.Content, "YOUR DECK", 19, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(12, 3, 150, 26);
            string right = cards.Count == 0 ? "tap to build" : $"avg cost {cards.Average(c => c.Cost):0.0}   ·   tap to edit";
            Ui.Label(panel.Content, err == null ? right : err, 12, err == null ? Theme.TextSecondary : Theme.TextGold, TextAnchor.MiddleRight, false)
                .rectTransform.TL(100, 5, 252, 22);

            float tile = 54f, g = (360f - 10f - 6 * tile) / 5f;
            for (int i = 0; i < Game.DeckSize; i++)
            {
                int row = i / 6, col = i % 6;
                float x = 8 + col * (tile + g), yy = 32 + row * (tile * 1.28f + 4);
                if (i < cards.Count)
                {
                    var m = CardView.Mini(panel.Content, cards[i], tile);
                    m.TL(x, yy, 100, 128);
                }
                else
                {
                    var empty = Ui.Box(panel.Content, "Empty", Theme.PanelDeep, Theme.Hex("#3A5BC7"), 2f, 8);
                    empty.Root.TL(x, yy, tile, tile * 1.28f);
                    Ui.Label(empty.Content, "+", 22, Theme.Hex("#5C6A9E"), TextAnchor.MiddleCenter, false);
                }
            }
        }

        // ------------------------------------------------------------------ free pack
        void PackSlot(RectTransform root, float y, float h, SaveData save)
        {
            var slot = Ui.Box(root, "FreePack", Theme.PanelRaised, Theme.Ink, 3f, 16);
            slot.Root.TL(12, y, 366, h);
            var art = ShopPage.PackArt(slot.Content, Theme.Green, 30, 40);
            art.TL(12, 5, 30, 40);
            Ui.Label(slot.Content, "FREE PACK", 20, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(54, 2, 170, 26);
            packTimer = Ui.Label(slot.Content, "", 14, Theme.TextGold, TextAnchor.MiddleLeft, false);
            packTimer.rectTransform.TL(54, 28, 170, 20);
            packOpen = Ui.BtnPrimary(slot.Content, "OPEN", () => app.Go(new ShopPage(true)), 92, 40, 20);
            ((RectTransform)packOpen.transform).TR(8, 5, 92, 40);
            Anim.Pulse(packOpen.transform, 0.05f, 3.2f);
            Ui.Tappable(slot.Edge, () => app.Go(new ShopPage()), false);
            UpdateTimer();
        }

        IEnumerator TimerLoop() { while (true) { UpdateTimer(); yield return new WaitForSeconds(0.5f); } }

        void UpdateTimer()
        {
            if (packTimer == null) return;
            bool ready = app.Save.FreePackReady;
            packTimer.text = ready ? "Ready to open!" : "Next in " + Chrome.Clock(app.Save.FreePackSecondsLeft());
            packTimer.color = ready ? Theme.Hp : Theme.TextGold;
            packOpen.gameObject.SetActive(ready);
        }
    }
}
