using System.Collections.Generic;
using System.Linq;
using Godot;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// Cards tab: the 12-slot battle deck on top, the whole collection below. Tap a card for its sheet; the sheet carries
    /// the ADD / REMOVE action and, when an action is impossible, says why (deck full, copy limit, rarity cap, not owned).
    /// </summary>
    public partial class DeckPage : Page
    {
        Control deckHost, gridContent; Label collected; Chrome.Header head;
        Rarity? filter; float top, bottom;
        readonly List<Panel> chips = new(); readonly List<Label> chipLabels = new();
        const float PanelY = 48f, PanelH = 200f, Tile = 54f;

        public override void Build(float t, float b)
        {
            top = t; bottom = b;
            Ui.PageBackground(this);
            float chipsY = top + PanelY + PanelH + 8f;
            gridContent = Ui.ScrollArea(this, chipsY + 40f, NavBar.Height(bottom) + 4, out _);
            head = Chrome.TopBar(this, top, "CARDS", true, false);
            if (app.Online.LoggedIn) { app.Online.Message += OnNet; netHooked = true; }
            collected = Ui.Label(this, "", 13, Skin.TextSecondary, HorizontalAlignment.Right, false); collected.TR(136, top + 8, 120, 28);
            deckHost = Ui.Node(this, "DeckHost"); deckHost.TL(12, top + PanelY, 366, PanelH);
            ChipRow(chipsY);
            RefreshDeck(); RefreshGrid();
            NavBar.Build(this, Tab.Cards, bottom);
        }

        // ------------------------------------------------------------------ rarity chips
        void ChipRow(float y)
        {
            string[] names = { "ALL", "COMMON", "RARE", "EPIC", "UNIQUE", "LEGEND" };
            float w = (366f - 5 * 4f) / 6f;
            for (int i = 0; i < names.Length; i++)
            {
                Rarity? rar = i == 0 ? null : (Rarity)(i - 1);
                var chip = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 12, 2.5f, true); chip.TL(12 + i * (w + 4), y, w, 32);
                var lbl = Ui.Label(chip, names[i], 11, Colors.White, HorizontalAlignment.Center, false); lbl.TL(0, 0, w, 30);
                var f = rar;
                Ui.Tappable(chip, () => { filter = f; RefreshChips(); RefreshGrid(); }, false);
                chips.Add(chip); chipLabels.Add(lbl);
            }
            RefreshChips();
        }

        void RefreshChips()
        {
            for (int i = 0; i < chips.Count; i++)
            {
                Rarity? rar = i == 0 ? null : (Rarity)(i - 1);
                bool on = filter == rar;
                var col = rar.HasValue ? Skin.RarityBase(rar.Value) : Skin.Gold;
                Ui.Recolor(chips[i], on ? col : Skin.PanelDeep, on ? Colors.White : Skin.Ink, 12, 2.5f, true);
                Ui.SetColor(chipLabels[i], on ? (rar.HasValue && rar.Value != Rarity.Legendary ? Colors.White : Skin.TextOnGold) : Skin.TextSecondary);
                chipLabels[i].LabelSettings.OutlineSize = on ? 3 : 0;
            }
        }

        // ------------------------------------------------------------------ deck panel
        void RefreshDeck()
        {
            var save = app.Save;
            Ui.Clear(deckHost);
            var panel = Ui.Panel(deckHost, Skin.Panel, Skin.Ink, 18, 3f, true); panel.TL(0, 0, 366, PanelH);
            var cards = save.DeckCards().OrderBy(c => c.Cost).ThenBy(c => (int)c.Rarity).ToList();
            string err = Decks.Validate(cards, save.Owned());

            Ui.Label(panel, $"DECK  {cards.Count}/{Game.DeckSize}", 20, err == null ? Skin.Hp : Colors.White, HorizontalAlignment.Left).TL(12, 3, 170, 26);
            string status = err != null ? err : cards.Count == 0 ? "Tap cards below to build your deck"
                : $"Ready  ·  avg cost {cards.Average(c => c.Cost):0.0}  ·  tap a card to remove";
            Ui.Label(panel, status, 11, err == null ? Skin.TextSecondary : Skin.TextGold, HorizontalAlignment.Left, false).TL(12, 28, 342, 16);

            Ui.BtnGold(panel, "AUTO", () => { save.AutoDeck(); save.Write(); RefreshDeck(); RefreshGrid(); app.Toast("Built your strongest legal deck"); }, 62, 28, 13).TR(76, 4, 62, 28);
            Ui.BtnRed(panel, "CLEAR", () => { save.deck.Clear(); save.Write(); RefreshDeck(); RefreshGrid(); }, 62, 28, 13).TR(10, 4, 62, 28);

            float g = (360f - 10f - 6 * Tile) / 5f;
            for (int i = 0; i < Game.DeckSize; i++)
            {
                int row = i / 6, col = i % 6;
                float x = 8 + col * (Tile + g), yy = 48 + row * (Tile * 1.28f + 4);
                if (i < cards.Count)
                {
                    var c = cards[i];
                    var m = CardView.Mini(panel, c, Tile); m.TL(x, yy, Tile, Tile * 1.28f);
                    Ui.Tappable(m, () => app.ShowCardDetail(c, "REMOVE", () => Remove(c), true));
                }
                else
                {
                    var empty = Ui.Panel(panel, Skin.PanelDeep, Skin.Hex("#3A5BC7"), 8, 2f, false); empty.TL(x, yy, Tile, Tile * 1.28f);
                    Ui.Label(empty, "+", 22, Skin.Hex("#5C6A9E"), HorizontalAlignment.Center, false).Fill();
                }
            }
            collected.Text = $"{save.Owned().Count}/{Roster.All.Count} collected";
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
                int owned = save.Count(c.Id), inDeck = save.deck.Count(id => id == c.Id);
                int col = i % 3, row = i / 3;
                var view = CardView.Mini(gridContent, c, cellW, owned > 1 ? owned : -1, locked: owned == 0);
                view.TL(12 + col * (cellW + gap), 6 + row * pitch, cellW, cellH);
                if (inDeck > 0)
                {
                    var tag = Ui.Panel(view, Skin.Green, Skin.Ink, 8, 2f, true); tag.TL(cellW * 0.2f, cellH * 0.60f, cellW * 0.6f, 20);
                    Ui.Label(tag, "IN DECK" + (inDeck > 1 ? " x" + inDeck : ""), 11, Colors.White, HorizontalAlignment.Center, false).Fill();
                }
                Ui.Tappable(view, () => ShowForGrid(c));
            }
            int rows = (cards.Count + 2) / 3;
            gridContent.CustomMinimumSize = new Vector2(Skin.W, 6 + rows * pitch + 12);
        }

        // ------------------------------------------------------------------ card sheet + rules
        string WhyNot(Card c)
        {
            var save = app.Save;
            if (save.Count(c.Id) == 0) return "Not owned yet. Buy it below or find it in packs.";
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
            int price = app.Save.Count(c.Id) < 2 ? Market.Price(c) : -1;   // a deck can use 2 copies, so nothing more to buy
            if (why == null) app.ShowCardDetail(c, "ADD TO DECK", () => Add(c), false, null, price, () => BuyCard(c));
            else app.ShowCardDetail(c, null, null, false, why, price, () => BuyCard(c));
        }

        void BuyCard(Card c)
        {
            if (app.Online.LoggedIn)
            {
                if (app.Save.naira < Market.Price(c)) { app.Toast("Not enough Jara"); return; }
                app.Online.BuyCard(c.Id); app.Toast("Buying " + c.Name + "...");   // the server's reply refreshes the page
                return;
            }
            var err = app.Save.BuyCard(c);
            if (err != null) { app.Toast(err); return; }
            app.Save.Write(); AudioHub.Play("pack_burst"); app.Toast("Bought " + c.Name + "!");
            RefreshDeck(); RefreshGrid(); Chrome.Sync(head);
        }

        bool netHooked;
        void OnNet(System.Text.Json.Nodes.JsonObject m)
        {
            if (!IsInstanceValid(this) || IsQueuedForDeletion()) return;
            if ((string)m["t"] == "profile") { RefreshDeck(); RefreshGrid(); Chrome.Sync(head); }
        }
        public override void _ExitTree() { if (netHooked) app.Online.Message -= OnNet; }

        void Add(Card c) { if (WhyNot(c) != null) return; app.Save.deck.Add(c.Id); app.Save.Write(); RefreshDeck(); RefreshGrid(); }
        void Remove(Card c)
        {
            int i = app.Save.deck.IndexOf(c.Id); if (i >= 0) app.Save.deck.RemoveAt(i);
            app.Save.Write(); RefreshDeck(); RefreshGrid();
        }

        public void DemoSheet(string id) { var c = Roster.Get(id); ShowForGrid(c); }
    }
}
