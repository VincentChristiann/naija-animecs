using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// Market: four things on screen (Clash Royale keeps its shop to ~6 items): the free timed pack, two paid packs with
    /// their odds and pity shown, and selling spare copies. Buying runs the tap-to-open pack ceremony.
    /// </summary>
    public class ShopPage : Page
    {
        readonly bool openFreeOnStart;
        RectTransform root, content;
        Chrome.Header head;
        Text timer, pity;
        Button openBtn;
        float top, bottom;

        public ShopPage(bool openFree = false) { openFreeOnStart = openFree; }

        public override void Build(RectTransform r, float t, float b)
        {
            root = r; top = t; bottom = b;
            app.Save.seenShop = true; app.Save.Write();           // clears the red pip once you have visited
            Ui.PageBackground(root);
            content = Ui.ScrollArea(root, top + 52, NavBar.Height(bottom) + 4, out var scroll);
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 12; vl.padding = new RectOffset(12, 12, 6, 16);
            vl.childControlWidth = true; vl.childControlHeight = true; vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            FreePackTile();
            PackRow();
            SellTile();
            pity = Ui.Label(content, "", 13, Theme.TextSecondary, TextAnchor.MiddleCenter, false);
            pity.gameObject.AddComponent<LayoutElement>().preferredHeight = 22;
            RefreshPity();

            head = Chrome.TopBar(root, top, "MARKET", true, true);
            NavBar.Build(root, Tab.Shop, bottom);
            app.Run(TimerLoop());
            if (openFreeOnStart && app.Save.FreePackReady) app.Run(DelayedOpenFree());
        }

        IEnumerator DelayedOpenFree() { yield return new WaitForSeconds(0.35f); OpenFree(); }

        void RefreshPity() =>
            pity.text = $"Street Pack: an Epic or better is guaranteed within {Math.Max(1, Packs.PityEvery - app.Save.pity)} pack(s)";

        // ------------------------------------------------------------------ tiles
        void FreePackTile()
        {
            var tile = Ui.Box(content, "Free Pack", Theme.PanelRaised, Theme.Ink, 3f, 18);
            tile.Root.gameObject.AddComponent<LayoutElement>().preferredHeight = 96;
            var art = PackArt(tile.Content, Theme.Green, 54, 74);
            art.TL(14, 8, 54, 74);
            Ui.Label(tile.Content, "FREE PACK", 24, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(82, 8, 170, 30);
            Ui.Label(tile.Content, "3 cards · every " + Packs.FreePackHours + " hours", 13, Theme.TextSecondary, TextAnchor.MiddleLeft, false)
                .rectTransform.TL(82, 40, 180, 20);
            timer = Ui.Label(tile.Content, "", 16, Theme.TextGold, TextAnchor.MiddleLeft);
            timer.rectTransform.TL(82, 60, 150, 24);
            openBtn = Ui.BtnGold(tile.Content, "OPEN", OpenFree, 104, 52, 24);
            ((RectTransform)openBtn.transform).TR(12, 22, 104, 52);
            Anim.Pulse(openBtn.transform, 0.045f, 3f);
            UpdateTimerUi();
        }

        void PackRow()
        {
            var row = Ui.Node(content, "Packs");
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 276;
            var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 10; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = true; hl.childForceExpandHeight = true;
            PackTile(row, Packs.Street, Theme.Blue, Theme.BlueEdge);
            PackTile(row, Packs.Legend, Theme.Hex("#B15CFF"), Theme.Hex("#6A2DB5"));
        }

        void PackTile(RectTransform parent, PackDef def, Color face, Color edge)
        {
            var tile = Ui.Box(parent, def.Name, face, Theme.Ink, 3f, 18);
            tile.Root.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            Ui.Label(tile.Content, def.Name.ToUpperInvariant(), 20, Color.white).rectTransform.TC(0, 8, 170, 28);
            var art = PackArt(tile.Content, face == Theme.Blue ? Theme.Gold : Theme.Hex("#FFC83D"), 88, 118);
            art.anchorMin = art.anchorMax = new Vector2(0.5f, 1); art.pivot = new Vector2(0.5f, 1);
            art.anchoredPosition = new Vector2(0, -40); art.sizeDelta = new Vector2(88, 118);
            Anim.Wobble(art, 2.5f, 3f);
            var blurb = Ui.Paragraph(tile.Content, def.Blurb, 13, Color.white, TextAnchor.UpperCenter);
            blurb.rectTransform.TC(0, 162, 160, 34);
            var odds = Ui.Paragraph(tile.Content, def.OddsLine(), 10, Theme.Lighten(face, 0.7f), TextAnchor.UpperCenter);
            odds.rectTransform.TC(0, 196, 162, 28);
            bool can = app.Save.naira >= def.Price;
            var buy = Ui.PriceBtn(tile.Content, def.Price, "cur_naira", can, () => Buy(def), 150, 42, 20);
            ((RectTransform)buy.transform).BC(0, 12, 150, 42);
        }

        void SellTile()
        {
            var save = app.Save;
            var extras = Packs.Extras(save.Owned());
            int copies = extras.Values.Sum(), value = Packs.ExtrasValue(extras);
            var tile = Ui.Box(content, "Sell", Theme.PanelRaised, Theme.Ink, 3f, 18);
            tile.Root.gameObject.AddComponent<LayoutElement>().preferredHeight = 88;
            var ic = Ui.Icon(tile.Content, "nav_cards", 56); ic.rectTransform.TL(12, 14, 56, 56);
            Ui.Label(tile.Content, "SPARE CARDS", 20, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(78, 10, 170, 28);
            Ui.Label(tile.Content, copies == 0 ? "No extras yet (you keep 2 of each)" : copies + " extra copies you can't use in a deck",
                     12, Theme.TextSecondary, TextAnchor.UpperLeft, false).rectTransform.TL(78, 40, 160, 34);
            var sell = Ui.PriceBtn(tile.Content, value, "cur_naira", copies > 0, Sell, 104, 40, 18);
            ((RectTransform)sell.transform).TR(12, 24, 104, 40);
        }

        // ------------------------------------------------------------------ actions
        void Sell()
        {
            int got = app.Save.SellExtras();
            if (got <= 0) return;
            app.Save.Write();
            app.Toast("Sold spare cards for " + got.ToString("N0") + " Naira");
            Rebuild();
        }

        void Rebuild() { app.Go(new ShopPage()); }

        void Buy(PackDef def)
        {
            var save = app.Save;
            if (save.naira < def.Price) { app.Toast("Not enough Naira. Win battles to earn more."); return; }
            save.naira -= def.Price;
            var res = Packs.Open(def, new System.Random(), save.pity);
            if (def.Pity) save.pity = res.Pity;
            Grant(def, res);
        }

        void OpenFree()
        {
            var save = app.Save;
            if (!save.FreePackReady) { app.Toast("Next free pack in " + Chrome.Clock(save.FreePackSecondsLeft())); return; }
            save.StartFreePackTimer();
            var res = Packs.Open(Packs.Free, new System.Random());
            Grant(Packs.Free, res);
        }

        void Grant(PackDef def, Packs.Result res)
        {
            var save = app.Save;
            var fresh = new HashSet<string>();
            foreach (var id in res.Cards) { if (save.Count(id) == 0) fresh.Add(id); save.AddCard(id); }
            save.packsOpened++; save.Write();
            Chrome.Sync(head);
            new PackCeremony(app, def, res.Cards, fresh, Rebuild).Start();
        }

        IEnumerator TimerLoop()
        {
            while (true) { UpdateTimerUi(); yield return new WaitForSeconds(0.5f); }
        }

        void UpdateTimerUi()
        {
            if (timer == null) return;
            var save = app.Save;
            bool ready = save.FreePackReady;
            timer.text = ready ? "Ready!" : "Next in " + Chrome.Clock(save.FreePackSecondsLeft());
            timer.color = ready ? Theme.Hp : Theme.TextGold;
            openBtn.gameObject.SetActive(ready);
        }

        // ------------------------------------------------------------------ art
        /// <summary>Foil booster pack drawn from shapes: crimped ends, a lighter band and a star.</summary>
        public static RectTransform PackArt(Transform parent, Color body, float w, float h)
        {
            var box = Ui.Box(parent, "Pack", body, Theme.Ink, 3.5f, Mathf.Max(6, (int)(w * 0.12f)));
            box.Root.sizeDelta = new Vector2(w, h);
            var topC = Ui.Img(box.Content, "CrimpTop", Theme.Shade(body, 0.62f));
            topC.rectTransform.anchorMin = new Vector2(0, 1); topC.rectTransform.anchorMax = new Vector2(1, 1);
            topC.rectTransform.pivot = new Vector2(0.5f, 1); topC.rectTransform.sizeDelta = new Vector2(0, h * 0.1f);
            var botC = Ui.Img(box.Content, "CrimpBottom", Theme.Shade(body, 0.62f));
            botC.rectTransform.anchorMin = new Vector2(0, 0); botC.rectTransform.anchorMax = new Vector2(1, 0);
            botC.rectTransform.pivot = new Vector2(0.5f, 0); botC.rectTransform.sizeDelta = new Vector2(0, h * 0.1f);
            var band = Ui.Img(box.Content, "Band", Theme.Lighten(body, 0.45f));
            band.rectTransform.Fill(0, h * 0.34f, 0, h * 0.34f);
            var star = Ui.Icon(box.Content, "cur_hype", w * 0.66f);
            star.rectTransform.Center(w * 0.66f, w * 0.66f, 0, 0);
            return box.Root;
        }
    }

    /// <summary>The pack-opening ritual: shake, tap, flash, then each card flips face-up with a rarity burst; summary at the end.</summary>
    sealed class PackCeremony
    {
        readonly App app; readonly PackDef def; readonly List<string> cards; readonly HashSet<string> fresh; readonly Action done;
        RectTransform layer, holder, packArt; Image scrim, flash;
        Text nameLabel, rarityLabel, counter, hint; RectTransform newTag; Button skip;
        int idx; bool busy, summary;
        static readonly System.Random rng = new System.Random();

        public PackCeremony(App app, PackDef def, List<string> cards, HashSet<string> fresh, Action done)
        { this.app = app; this.def = def; this.cards = cards; this.fresh = fresh; this.done = done; }

        public void Start()
        {
            layer = Ui.Node(app.Overlay, "PackCeremony"); layer.Fill();
            scrim = Ui.Img(layer, "Scrim", new Color(0.02f, 0.03f, 0.12f, 0.9f), null, false, true);
            scrim.rectTransform.Fill();
            Ui.Tappable(scrim, OnTap, false);

            var tint = def.Id == "legend" ? Theme.Hex("#B15CFF") : def.Id == "free" ? Theme.Green : Theme.Gold;
            packArt = ShopPage.PackArt(layer, tint, 190, 256);
            packArt.Center(190, 256, 0, 30);
            Anim.PopIn(packArt, 0f, 0.35f);
            Anim.Wobble(packArt, 5f, 12f);
            hint = Ui.Label(layer, "TAP TO OPEN", 28, Color.white);
            hint.rectTransform.Center(300, 40, 0, -150);
            Anim.Pulse(hint, 0.06f, 4f);

            flash = Ui.Img(layer, "Flash", new Color(1, 1, 1, 0), null, false, false);
            flash.rectTransform.Fill();
            flash.transform.SetAsLastSibling();
        }

        void OnTap()
        {
            if (busy) return;
            if (summary) return;
            if (packArt != null) { app.Run(OpenPack()); return; }
            if (idx < cards.Count) app.Run(Reveal());
            else ShowSummary();
        }

        IEnumerator OpenPack()
        {
            busy = true;
            yield return Anim.Tween(0.16f, k => Ui.SetAlpha(flash, k * 0.95f), null);
            UnityEngine.Object.Destroy(packArt.gameObject); packArt = null;
            UnityEngine.Object.Destroy(hint.gameObject);
            BuildRevealStage();
            yield return Anim.Tween(0.35f, k => Ui.SetAlpha(flash, 0.95f * (1f - k)), null);
            busy = false;
            yield return Reveal();
        }

        void BuildRevealStage()
        {
            holder = Ui.Node(layer, "Holder"); holder.Center(240, 330, 0, 40);
            nameLabel = Ui.Label(layer, "", 30, Color.white); nameLabel.rectTransform.Center(360, 40, 0, -150);
            rarityLabel = Ui.Label(layer, "", 20, Color.white); rarityLabel.rectTransform.Center(360, 30, 0, -186);
            counter = Ui.Label(layer, "", 18, Theme.TextSecondary); counter.rectTransform.Center(200, 28, 0, -222);
            var tag = Ui.Box(layer, "New", Theme.Red, Color.white, 2.5f, 12);
            tag.Root.Center(76, 30, 80, 190); newTag = tag.Root;
            Ui.Label(tag.Content, "NEW!", 17, Color.white);
            newTag.gameObject.SetActive(false);
            skip = Ui.BtnBlue(layer, "SKIP", ShowSummary, 90, 40, 18);
            ((RectTransform)skip.transform).TR(14, 54, 90, 40);
            flash.transform.SetAsLastSibling();
        }

        IEnumerator Reveal()
        {
            busy = true;
            var id = cards[idx]; var card = Roster.Get(id); idx++;
            // clear previous face, show a face-down card
            if (holder.childCount > 0) yield return Anim.Tween(0.1f, k => holder.localScale = Vector3.one * (1f - k), null);
            Ui.Clear(holder);
            newTag.gameObject.SetActive(false);
            nameLabel.text = ""; rarityLabel.text = "";
            counter.text = idx + " / " + cards.Count;
            var back = CardBack(holder, Theme.RarityBase(card.Rarity));
            holder.localScale = Vector3.zero;
            yield return Anim.Tween(0.16f, k => holder.localScale = Vector3.one * k, Anim.EaseOutBack);
            // flip
            yield return Anim.Tween(0.12f, k => holder.localScale = new Vector3(1f - k, 1f, 1f), null);
            Ui.Clear(holder);
            var face = CardView.Build(holder, card, 220f);
            face.Center(CardView.W, CardView.H, 0, 0);
            face.localScale = Vector3.one * (220f / CardView.W);
            yield return Anim.Tween(0.2f, k => holder.localScale = new Vector3(k, 1f, 1f), Anim.EaseOutBack);
            var col = Theme.RarityBase(card.Rarity);
            nameLabel.text = card.Name;
            rarityLabel.text = card.Rarity.ToString().ToUpperInvariant(); rarityLabel.color = col;
            newTag.gameObject.SetActive(fresh.Contains(id));
            if (fresh.Contains(id)) Anim.PopIn(newTag, 0f, 0.25f);
            yield return Burst(card.Rarity, col);
            busy = false;
        }

        RectTransform CardBack(Transform parent, Color accent)
        {
            var back = Ui.Box(parent, "Back", Theme.Hex("#2644A0"), Theme.Ink, 4f, 22);
            back.Root.Center(220, 300, 0, 0);
            var inner = Ui.Box(back.Content, "Inner", Theme.Shade(accent, 0.55f), accent, 3f, 14);
            inner.Root.Fill(10, 10, 10, 10);
            var star = Ui.Icon(inner.Content, "cur_hype", 110);
            star.rectTransform.Center(110, 110, 0, 0);
            return back.Root;
        }

        IEnumerator Burst(Rarity r, Color col)
        {
            int n = r == Rarity.Common ? 0 : r == Rarity.Rare ? 10 : r == Rarity.Epic ? 16 : r == Rarity.Unique ? 20 : 30;
            if (n == 0) yield break;
            var pieces = new List<RectTransform>(); var ang = new List<float>(); var spd = new List<float>();
            for (int i = 0; i < n; i++)
            {
                var p = Ui.Icon(layer, "cur_hype", 18 + rng.Next(18));
                p.color = Color.Lerp(col, Color.white, (float)rng.NextDouble() * 0.5f);
                p.rectTransform.Center(p.rectTransform.sizeDelta.x, p.rectTransform.sizeDelta.y, 0, 40);
                pieces.Add(p.rectTransform);
                ang.Add((float)(rng.NextDouble() * Math.PI * 2)); spd.Add(160f + (float)rng.NextDouble() * 220f);
            }
            if (r >= Rarity.Epic) flash.color = new Color(col.r, col.g, col.b, r == Rarity.Legendary ? 0.6f : 0.35f);
            yield return Anim.Tween(r == Rarity.Legendary ? 0.9f : 0.65f, k =>
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (pieces[i] == null) continue;
                    float d = spd[i] * k;
                    pieces[i].anchoredPosition = new Vector2(Mathf.Cos(ang[i]) * d, 40f + Mathf.Sin(ang[i]) * d);
                    pieces[i].localScale = Vector3.one * (1f - k * 0.6f);
                    var im = pieces[i].GetComponent<Image>(); if (im != null) Ui.SetAlpha(im, 1f - k);
                }
                if (r >= Rarity.Epic) Ui.SetAlpha(flash, (r == Rarity.Legendary ? 0.6f : 0.35f) * (1f - k));
            }, Anim.EaseOutCubic);
            foreach (var p in pieces) if (p != null) UnityEngine.Object.Destroy(p.gameObject);
        }

        void ShowSummary()
        {
            if (summary) return;
            summary = true; busy = false;
            Ui.Clear(layer);
            scrim = Ui.Img(layer, "Scrim", new Color(0.02f, 0.03f, 0.12f, 0.92f), null, false, true);
            scrim.rectTransform.Fill();
            var title = Ui.Label(layer, def.Name.ToUpperInvariant(), 34, Theme.TextGold);
            title.rectTransform.TC(0, 70, 380, 44);
            Anim.PopIn(title, 0f, 0.3f);
            for (int i = 0; i < cards.Count; i++)
            {
                var card = Roster.Get(cards[i]);
                int perRow = 3; int row = i / perRow, col = i % perRow;
                int inRow = Math.Min(perRow, cards.Count - row * perRow);
                float w = 108f, gap = 10f;
                float x0 = (390f - (inRow * w + (inRow - 1) * gap)) / 2f;
                var m = CardView.Mini(layer, card, w);
                m.TL(x0 + col * (w + gap), 150 + row * 160, 100, 128);
                Anim.PopIn(m, 0.08f * i + 0.1f, 0.3f);
                if (fresh.Contains(cards[i]))
                {
                    var tag = Ui.Box(layer, "New", Theme.Red, Color.white, 2f, 9);
                    tag.Root.TL(x0 + col * (w + gap) - 4, 142 + row * 160, 46, 22);
                    Ui.Label(tag.Content, "NEW", 12, Color.white);
                    Anim.PopIn(tag.Root, 0.08f * i + 0.35f, 0.25f);
                }
            }
            var ok = Ui.BtnGold(layer, "DONE", Finish, 220, 60, 30);
            ((RectTransform)ok.transform).BC(0, 110, 220, 60);
            Anim.Pulse(ok.transform, 0.04f, 3f);
        }

        void Finish() { UnityEngine.Object.Destroy(layer.gameObject); done?.Invoke(); }
    }
}
