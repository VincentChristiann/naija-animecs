using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// Cards tab: the 12-slot battle deck on top, the whole collection below. Tap a card for its sheet; the sheet carries
    /// the ADD / REMOVE action and, when an action is impossible, says why (deck full, copy limit, rarity cap, not owned).
    /// </summary>
    public class DeckPage : Page
    {
        RectTransform root, deckPanel, gridContent;
        Text collected;
        Rarity? filter;
        float top, bottom;
        readonly List<Ui.BoxRef> chips = new List<Ui.BoxRef>();

        const float PanelY = 48f, PanelH = 200f;
        const float Tile = 54f;

        public override void Build(RectTransform r, float t, float b)
        {
            root = r; top = t; bottom = b;
            Ui.PageBackground(root);

            float chipsY = top + PanelY + PanelH + 8f;
            float gridTop = chipsY + 40f;
            gridContent = Ui.ScrollArea(root, gridTop, NavBar.Height(bottom) + 4, out var scroll);

            Chrome.TopBar(root, top, "CARDS", false, false);
            collected = Ui.Label(root, "", 14, Theme.TextSecondary, TextAnchor.MiddleRight, false);
            collected.rectTransform.TR(16, top + 8, 170, 28);

            deckPanel = Ui.Node(root, "DeckPanelHost");
            deckPanel.TL(12, top + PanelY, 366, PanelH);
            ChipRow(chipsY);

            RefreshDeck();
            RefreshGrid();
            NavBar.Build(root, Tab.Cards, bottom);
        }

        // ------------------------------------------------------------------ rarity chips
        void ChipRow(float y)
        {
            string[] names = { "ALL", "COMMON", "RARE", "EPIC", "UNIQUE", "LEGEND" };
            float w = (366f - 5 * 4f) / 6f;
            for (int i = 0; i < names.Length; i++)
            {
                Rarity? rar = i == 0 ? (Rarity?)null : (Rarity)(i - 1);
                var chip = Ui.Box(root, "Chip " + names[i], Theme.PanelDeep, Theme.Ink, 2.5f, 12);
                chip.Root.TL(12 + i * (w + 4), y, w, 32);
                var lbl = Ui.Label(chip.Content, names[i], 11, Color.white, TextAnchor.MiddleCenter, false);
                lbl.rectTransform.Fill(0, 0, 0, 2);
                var f = rar;
                Ui.Tappable(chip.Edge, () => { filter = f; RefreshChips(); RefreshGrid(); }, false);
                chips.Add(chip);
            }
            RefreshChips();
        }

        void RefreshChips()
        {
            for (int i = 0; i < chips.Count; i++)
            {
                Rarity? rar = i == 0 ? (Rarity?)null : (Rarity)(i - 1);
                bool on = filter == rar;
                var col = rar.HasValue ? Theme.RarityBase(rar.Value) : Theme.Gold;
                chips[i].Face.color = on ? col : Theme.PanelDeep;
                chips[i].Edge.color = on ? Color.white : Theme.Ink;
                var lbl = chips[i].Content.GetComponentInChildren<Text>();
                lbl.color = on ? (rar.HasValue && rar.Value != Rarity.Legendary ? Color.white : Theme.TextOnGold) : Theme.TextSecondary;
            }
        }

        // ------------------------------------------------------------------ deck panel
        void RefreshDeck()
        {
            var save = app.Save;
            Ui.Clear(deckPanel);
            var panel = Ui.Box(deckPanel, "Deck", Theme.Panel, Theme.Ink, 3f, 18);
            panel.Root.TL(0, 0, 366, PanelH);

            var cards = save.DeckCards().OrderBy(c => c.Cost).ThenBy(c => (int)c.Rarity).ToList();
            string err = Decks.Validate(cards, save.Owned());

            Ui.Label(panel.Content, $"DECK  {cards.Count}/{Game.DeckSize}", 20, err == null ? Theme.Hp : Color.white, TextAnchor.MiddleLeft)
                .rectTransform.TL(12, 3, 170, 26);
            string status = err != null ? err
                : cards.Count == 0 ? "Tap cards below to build your deck"
                : $"Ready  ·  avg cost {cards.Average(c => c.Cost):0.0}  ·  tap a card to remove";
            var st = Ui.Label(panel.Content, status, 11, err == null ? Theme.TextSecondary : Theme.TextGold, TextAnchor.MiddleLeft, false);
            st.rectTransform.TL(12, 28, 342, 16);

            var auto = Ui.BtnGold(panel.Content, "AUTO", () =>
            {
                save.AutoDeck(); save.Write(); RefreshDeck(); RefreshGrid(); app.Toast("Built your strongest legal deck");
            }, 62, 28, 13);
            ((RectTransform)auto.transform).TR(76, 4, 62, 28);
            var clear = Ui.BtnRed(panel.Content, "CLEAR", () =>
            {
                save.deck.Clear(); save.Write(); RefreshDeck(); RefreshGrid();
            }, 62, 28, 13);
            ((RectTransform)clear.transform).TR(10, 4, 62, 28);

            float g = (360f - 10f - 6 * Tile) / 5f;
            for (int i = 0; i < Game.DeckSize; i++)
            {
                int row = i / 6, col = i % 6;
                float x = 8 + col * (Tile + g), yy = 48 + row * (Tile * 1.28f + 4);
                if (i < cards.Count)
                {
                    var c = cards[i];
                    var m = CardView.Mini(panel.Content, c, Tile);
                    m.TL(x, yy, 100, 128);
                    Hit(m, () => ShowForDeckSlot(c));
                }
                else
                {
                    var empty = Ui.Box(panel.Content, "Empty", Theme.PanelDeep, Theme.Hex("#3A5BC7"), 2f, 8);
                    empty.Root.TL(x, yy, Tile, Tile * 1.28f);
                    Ui.Label(empty.Content, "+", 22, Theme.Hex("#5C6A9E"), TextAnchor.MiddleCenter, false);
                }
            }
            collected.text = $"{save.Owned().Count}/{Roster.All.Count} collected";
        }

        // ------------------------------------------------------------------ collection grid
        void RefreshGrid()
        {
            var save = app.Save;
            Ui.Clear(gridContent);
            var cards = Roster.All.Where(c => !filter.HasValue || c.Rarity == filter.Value)
                .OrderBy(c => save.Count(c.Id) == 0 ? 1 : 0)
                .ThenByDescending(c => (int)c.Rarity).ThenBy(c => c.Cost).ThenBy(c => c.Name).ToList();

            const float cellW = 116f, gap = 9f, cellH = cellW * 1.28f, pitch = cellH + 8f;
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                int owned = save.Count(c.Id);
                int inDeck = save.deck.Count(id => id == c.Id);
                int col = i % 3, row = i / 3;
                var view = CardView.Mini(gridContent, c, cellW, owned > 1 ? owned : -1, locked: owned == 0);
                view.TL(12 + col * (cellW + gap), 6 + row * pitch, 100, 128);
                if (inDeck > 0)
                {
                    var tag = Ui.Box(view, "InDeck", Theme.Green, Theme.Ink, 2f, 8);
                    tag.Root.TL(24, 76, 72, 18);
                    Ui.Label(tag.Content, "IN DECK" + (inDeck > 1 ? " x" + inDeck : ""), 11, Color.white, TextAnchor.MiddleCenter, false);
                }
                Hit(view, () => ShowForGrid(c));
            }
            int rows = (cards.Count + 2) / 3;
            gridContent.sizeDelta = new Vector2(0, 6 + rows * pitch + 12);
        }

        /// <summary>Transparent tap target over a tile (Mini returns only the frame root).</summary>
        static void Hit(RectTransform tile, System.Action onTap)
        {
            var hit = Ui.Img(tile, "Hit", new Color(0, 0, 0, 0.001f), null, false, true);
            hit.rectTransform.Fill();
            Ui.Tappable(hit, onTap);
        }

        // ------------------------------------------------------------------ card sheet + rules
        /// <summary>null when the card can be added, otherwise the reason it cannot.</summary>
        string WhyNot(Card c)
        {
            var save = app.Save;
            if (save.Count(c.Id) == 0) return "Not owned yet. Find it in card packs.";
            if (save.deck.Count >= Game.DeckSize) return "Deck is full. Remove a card first.";
            int inDeck = save.deck.Count(id => id == c.Id);
            if (inDeck >= 2) return "Max 2 copies of a card per deck.";
            if (inDeck >= save.Count(c.Id)) return "You've used every copy you own.";
            int cap = c.Rarity.DeckLimit();
            if (save.deck.Count(id => Roster.Get(id).Rarity == c.Rarity) >= cap)
                return $"Decks hold only {cap} {c.Rarity} card{(cap == 1 ? "" : "s")}.";
            return null;
        }

        void ShowForGrid(Card c)
        {
            string why = WhyNot(c);
            if (why == null) app.ShowCardDetail(c, "ADD TO DECK", () => Add(c));
            else app.ShowCardDetail(c, null, null, false, why);
        }

        void ShowForDeckSlot(Card c) =>
            app.ShowCardDetail(c, "REMOVE", () => Remove(c), true);

        void Add(Card c)
        {
            if (WhyNot(c) != null) return;
            app.Save.deck.Add(c.Id); app.Save.Write(); RefreshDeck(); RefreshGrid();
        }

        void Remove(Card c)
        {
            int i = app.Save.deck.IndexOf(c.Id);
            if (i >= 0) app.Save.deck.RemoveAt(i);
            app.Save.Write(); RefreshDeck(); RefreshGrid();
        }
    }
}
