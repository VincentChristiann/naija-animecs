using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>Card Vault: browse the collection and build the 12-card deck used in battle.</summary>
    public class DeckPage : Page
    {
        RectTransform root, gridContent, deckContent;
        Text deckHeader, deckStatus;
        Rarity? filter;
        bool inspect;
        float top, bottom;
        readonly List<Image> chips = new List<Image>();

        public override void Build(RectTransform r, float t, float b)
        {
            root = r; top = t; bottom = b;
            var bg = Ui.Img(root, "Bg", Theme.BgApp); bg.rectTransform.Fill();
            Header();
            FilterRow();
            // scrolling grid
            var scrollRt = Ui.Node(root, "Grid");
            scrollRt.anchorMin = new Vector2(0, 0); scrollRt.anchorMax = new Vector2(1, 1);
            scrollRt.offsetMin = new Vector2(0, bottom + 196); scrollRt.offsetMax = new Vector2(0, -(top + 98));
            var scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Elastic;
            var vp = Ui.Img(scrollRt, "Viewport", new Color(0, 0, 0, 0.01f), null, false, true);
            vp.rectTransform.Fill(); vp.gameObject.AddComponent<RectMask2D>();
            gridContent = Ui.Node(vp.transform, "Content");
            gridContent.anchorMin = new Vector2(0, 1); gridContent.anchorMax = new Vector2(1, 1); gridContent.pivot = new Vector2(0.5f, 1);
            gridContent.sizeDelta = new Vector2(0, 100);
            var grid = gridContent.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(112, 154); grid.spacing = new Vector2(8, 8);
            grid.padding = new RectOffset(12, 12, 6, 12); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 3;
            gridContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = vp.rectTransform; scroll.content = gridContent;

            DeckPanel();
            RefreshGrid(); RefreshDeck();
        }

        void Header()
        {
            var back = Ui.BtnBlue(root, "Back", () => app.Go(new HomePage()), 84, 40, 18);
            ((RectTransform)back.transform).TL(12, top, 84, 40);
            var title = Ui.Label(root, "CARD VAULT", 28, Color.white);
            title.rectTransform.TC(0, top - 2, 200, 44);
            var insp = Ui.Btn(root, "Inspect", Theme.PanelRaised, Theme.Ink, ToggleInspect, 84, 40, 16);
            ((RectTransform)insp.transform).TL(294, top, 84, 40);
            inspectLabel = insp.GetComponentInChildren<Text>();
        }
        Text inspectLabel;
        void ToggleInspect()
        {
            inspect = !inspect;
            inspectLabel.text = inspect ? "Inspect: ON" : "Inspect";
            app.Toast(inspect ? "Tap a card to read its moves" : "Tap a card to add it to your deck");
        }

        void FilterRow()
        {
            string[] names = { "All", "Common", "Rare", "Epic", "Unique", "Legend." };
            float w = 390f / names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                Rarity? rar = i == 0 ? (Rarity?)null : (Rarity)(i - 1);
                var col = rar.HasValue ? Theme.RarityBase(rar.Value) : Theme.Gold;
                var chip = Ui.Box(root, "Chip " + names[i], col, Theme.Ink, 2.5f, 12);
                chip.Root.TL(i * w + 3, top + 50, w - 6, 34);
                Ui.Tappable(chip.Edge, () => { filter = rar; RefreshGrid(); RefreshChips(); });
                var t = Ui.Label(chip.Content, names[i], 12, rar == Rarity.Legendary || !rar.HasValue ? Theme.TextOnGold : Color.white, TextAnchor.MiddleCenter, false, FontStyle.Bold);
                chips.Add(chip.Edge);
            }
            RefreshChips();
        }

        void RefreshChips()
        {
            for (int i = 0; i < chips.Count; i++)
            {
                Rarity? rar = i == 0 ? (Rarity?)null : (Rarity)(i - 1);
                bool on = filter == rar;
                chips[i].color = on ? Color.white : Theme.Ink;
            }
        }

        void DeckPanel()
        {
            var panel = Ui.Box(root, "Deck Panel", Theme.Panel, Theme.Ink, 3f, 20);
            var rt = panel.Root;
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(1, 0); rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(6, bottom + 4); rt.offsetMax = new Vector2(-6, bottom + 4 + 186);
            deckHeader = Ui.Label(panel.Content, "", 20, Color.white, TextAnchor.MiddleLeft);
            deckHeader.rectTransform.TL(12, 4, 180, 30);
            deckStatus = Ui.Label(panel.Content, "", 12, Theme.TextSecondary, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            deckStatus.rectTransform.TL(12, 32, 220, 18);
            var auto = Ui.BtnGold(panel.Content, "Auto", () =>
            {
                app.Save.AutoDeck(); app.Save.Write(); RefreshGrid(); RefreshDeck(); app.Toast("Built your strongest legal deck");
            }, 70, 38, 16);
            ((RectTransform)auto.transform).TL(222, 8, 70, 38);
            var clear = Ui.BtnRed(panel.Content, "Clear", () =>
            {
                app.Save.deck.Clear(); app.Save.Write(); RefreshGrid(); RefreshDeck();
            }, 70, 38, 16);
            ((RectTransform)clear.transform).TL(298, 8, 70, 38);

            var scrollRt = Ui.Node(panel.Content, "DeckScroll");
            scrollRt.TL(6, 54, 358, 120);
            var scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.vertical = false;
            var vp = Ui.Img(scrollRt, "Viewport", new Color(0, 0, 0, 0.01f), null, false, true);
            vp.rectTransform.Fill(); vp.gameObject.AddComponent<RectMask2D>();
            deckContent = Ui.Node(vp.transform, "Content");
            deckContent.anchorMin = new Vector2(0, 0); deckContent.anchorMax = new Vector2(0, 1); deckContent.pivot = new Vector2(0, 0.5f);
            var hl = deckContent.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 4; hl.padding = new RectOffset(2, 2, 4, 4); hl.childControlWidth = false; hl.childControlHeight = false;
            hl.childAlignment = TextAnchor.MiddleLeft;
            deckContent.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = vp.rectTransform; scroll.content = deckContent; scroll.movementType = ScrollRect.MovementType.Elastic;
        }

        // ---------- data -> views ----------
        void RefreshGrid()
        {
            Ui.Clear(gridContent);
            var save = app.Save;
            var cards = Roster.All.Where(c => !filter.HasValue || c.Rarity == filter.Value)
                .OrderBy(c => c.Rarity).ThenBy(c => c.Cost).ThenBy(c => c.Name).ToList();
            foreach (var c in cards)
            {
                int owned = save.Count(c.Id);
                int inDeck = save.deck.Count(id => id == c.Id);
                var cell = Ui.Node(gridContent, "Cell");
                bool locked = owned == 0;
                bool maxed = !locked && inDeck >= System.Math.Min(2, owned);
                var view = CardView.Build(cell, c, 108f, locked ? -1 : owned, dim: maxed, locked: locked);
                view.TL(2, 0, CardView.W, CardView.H);
                var card = c;
                Ui.Tappable(view.GetComponent<Image>(), () => OnGridTap(card));
                if (inDeck > 0)
                {
                    var tag = Ui.Box(view, "InDeck", Theme.Green, Theme.Ink, 2f, 10);
                    tag.Root.TL(4, 150, 60, 22);
                    Ui.Label(tag.Content, "IN DECK x" + inDeck, 9, Color.white, TextAnchor.MiddleCenter, false, FontStyle.Bold);
                }
            }
        }

        void OnGridTap(Card c)
        {
            var save = app.Save;
            if (inspect) { if (save.Count(c.Id) == 0) app.Toast("Locked — win packs later to unlock"); else app.ShowCardDetail(c); return; }
            if (save.Count(c.Id) == 0) { app.Toast("You don't own " + c.Name + " yet"); return; }
            int inDeck = save.deck.Count(id => id == c.Id);
            if (save.deck.Count >= Game.DeckSize) { app.Toast("Deck is full (12). Tap a card below to remove it"); return; }
            if (inDeck >= 2 || inDeck >= save.Count(c.Id)) { app.Toast("Max 2 copies (or all you own)"); return; }
            if (save.deck.Count(id => Roster.Get(id).Rarity == c.Rarity) >= c.Rarity.DeckLimit())
            { app.Toast("Only " + c.Rarity.DeckLimit() + " " + c.Rarity + " allowed per deck"); return; }
            save.deck.Add(c.Id); save.Write(); RefreshGrid(); RefreshDeck();
        }

        void RefreshDeck()
        {
            var save = app.Save;
            Ui.Clear(deckContent);
            var cards = save.DeckCards().OrderBy(c => c.Cost).ThenBy(c => c.Rarity).ToList();
            foreach (var c in cards)
            {
                var cell = Ui.Node(deckContent, "Slot");
                cell.sizeDelta = new Vector2(70, 106);
                var v = CardView.Build(cell, c, 68f);
                v.TL(0, 0, CardView.W, CardView.H);
                var card = c;
                Ui.Tappable(v.GetComponent<Image>(), () =>
                {
                    if (inspect) { app.ShowCardDetail(card); return; }
                    int i = save.deck.IndexOf(card.Id); if (i >= 0) save.deck.RemoveAt(i);
                    save.Write(); RefreshGrid(); RefreshDeck();
                });
            }
            string err = Decks.Validate(cards, save.Owned());
            deckHeader.text = $"Deck {cards.Count}/{Game.DeckSize}";
            deckHeader.color = err == null ? Theme.Hp : Color.white;
            deckStatus.text = err == null ? "Ready for battle  ·  tap a card to remove" : err;
            deckStatus.color = err == null ? Theme.Hp : Theme.TextGold;
        }
    }
}
