using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Naija.Core;
using Naija.Net;
using System.Text.Json.Nodes;

namespace Naija.Client
{
    /// <summary>
    /// Market: four things on screen (Clash Royale keeps its shop to ~6 items): the free timed pack, two paid packs with
    /// their odds and pity shown, and selling spare copies. Buying runs the tap-to-open pack ceremony.
    /// </summary>
    public partial class ShopPage : Page
    {
        readonly bool openFreeOnStart, openStarterOnStart;
        Chrome.Header head;
        Label timer, pity; Ui.GameButton openBtn;
        public ShopPage() { }
        public ShopPage(bool openFree) { openFreeOnStart = openFree; }
        public ShopPage(bool openFree, bool openStarter) { openFreeOnStart = openFree; openStarterOnStart = openStarter; }
        internal PackCeremony Ceremony;
        public void DemoOpenFree() => OpenFree();
        public bool DemoStarter; public void DemoOpenStarter() => OpenStarter();
        bool netHooked, waiting; Dictionary<string, int> beforeOwned; PackDef pendingDef;
        public override void _ExitTree() { if (netHooked) app.Online.Message -= OnNet; }

        // While logged in, the server rolls packs and holds the collection; this page only asks and then shows what came back.
        void OnNet(JsonObject m)
        {
            if (!IsInstanceValid(this) || IsQueuedForDeletion()) return;
            switch ((string)m["t"])
            {
                case "pack":
                    {
                        waiting = false;
                        var cards = m["cards"].AsArray().Select(x => (string)x).ToList();
                        var fresh = new HashSet<string>(cards.Where(id => !beforeOwned.ContainsKey(id)));
                        Chrome.Sync(head);
                        Ceremony = new PackCeremony(app, pendingDef, cards, fresh, () => app.Go(pendingDef.Id == "starter" ? new HomePage() : new ShopPage())); Ceremony.Start(); break;
                    }
                case "sold": app.Toast("Sold spare cards for " + ((int)m["naira"]).ToString("N0") + " Jara"); app.Go(new ShopPage()); break;
                case "error": waiting = false; break;
            }
        }
        void ServerBuy(PackDef def)
        {
            if (waiting) return;
            if (def.Price > app.Save.naira) { app.Toast("Not enough Jara. Win battles to earn more."); return; }
            waiting = true; beforeOwned = app.Save.Owned(); pendingDef = def; app.Online.BuyPack(def.Id);
        }

        public override void Build(float top, float bottom)
        {
            app.Save.seenShop = true; app.Save.Write();
            if (app.Online.LoggedIn) { app.Online.Message += OnNet; netHooked = true; }
            Ui.PageBackground(this);
            var content = Ui.ScrollArea(this, top + 52, NavBar.Height(bottom) + 4, out var sc);

            float y = 6;
            y = FreePackTile(content, y) + 12;
            y = PackRow(content, y) + 12;
            y = SellTile(content, y) + 10;
            pity = Ui.Label(content, "", 13, Skin.TextSecondary, HorizontalAlignment.Center, false); pity.TL(12, y, 366, 40); y += 48;
            content.CustomMinimumSize = new Vector2(Theme_W, y);
            RefreshPity();

            head = Chrome.TopBar(this, top, "MARKET", true, true);
            NavBar.Build(this, Tab.Shop, bottom);
            var t = new Godot.Timer { WaitTime = 0.5, Autostart = true }; AddChild(t); t.Timeout += UpdateTimerUi;
            if (openStarterOnStart && !app.Save.starterClaimed) DelayedOpenStarter();
            else if (openFreeOnStart && app.Save.starterClaimed && app.Save.FreePackReady) DelayedOpenFree();
        }
        const float Theme_W = 390f;

        async void DelayedOpenStarter() { await app.Wait(0.35f); if (IsInstanceValid(this)) OpenStarter(); }
        async void DelayedOpenFree() { await app.Wait(0.35f); if (IsInstanceValid(this)) OpenFree(); }

        void RefreshPity() =>
            pity.Text = $"Street Pack: Epic+ guaranteed within {Math.Max(1, Packs.PityEvery - app.Save.pity)} pack(s)\nWant one specific card? Open CARDS and tap it to buy it.";

        // ------------------------------------------------------------------ tiles
        float FreePackTile(Control parent, float y)
        {
            bool starter = !app.Save.starterClaimed;
            var tile = Ui.Panel(parent, starter ? Skin.Hex("#5B4A12") : Skin.PanelRaised, starter ? Skin.Gold : Skin.Ink, 18, 3f, true); tile.TL(12, y, 366, 96);
            PackArt(tile, starter ? Skin.Gold : Skin.Green, 54, 74).TL(14, 11, 54, 74);
            Ui.Label(tile, starter ? "STARTER PACK" : "FREE PACK", 24, starter ? Skin.TextGold : Colors.White, HorizontalAlignment.Left).TL(82, 8, 200, 30);
            Ui.Label(tile, starter ? "Common & Rare · one time" : "3 cards · every " + Packs.FreePackHours + " hours", 13, Skin.TextSecondary, HorizontalAlignment.Left, false).TL(82, 40, 200, 20);
            timer = Ui.Label(tile, "", 16, Skin.TextGold, HorizontalAlignment.Left); timer.TL(82, 60, 150, 24);
            openBtn = Ui.BtnGold(tile, "OPEN", starter ? OpenStarter : OpenFree, 104, 52, 24); openBtn.TR(12, 22, 104, 52);
            Anim.Pulse(openBtn, 0.045f, 3f);
            UpdateTimerUi();
            return y + 96;
        }

        float PackRow(Control parent, float y)
        {
            PackTile(parent, Packs.Street, Skin.Blue, 12, y);
            PackTile(parent, Packs.Legend, Skin.Purple, 12 + 178 + 10, y);
            return y + 304;
        }

        void PackTile(Control parent, PackDef def, Color face, float x, float y)
        {
            var tile = Ui.Panel(parent, face, Skin.Ink, 18, 3f, true); tile.TL(x, y, 178, 304);
            
            Ui.Label(tile, def.Name.ToUpperInvariant(), 20, Colors.White).TL(0, 8, 178, 28);
            var art = PackArt(tile, Skin.Gold, 80, 108); art.TL(49, 40, 80, 108);
            Anim.Wobble(art, 2.5f, 3f);
            Ui.Paragraph(tile, def.Blurb, 13, Colors.White, HorizontalAlignment.Center).TL(10, 156, 158, 36);
            Ui.Paragraph(tile, def.OddsLine(), 10, Skin.Lighten(face, 0.8f), HorizontalAlignment.Center).TL(8, 196, 162, 40);
            bool can = app.Save.naira >= def.Price;
            Ui.PriceBtn(tile, def.Price, "cur_jara", can, () => Buy(def), 150, 42, 20).TL(14, 248, 150, 42);
        }

        float SellTile(Control parent, float y)
        {
            var extras = Packs.Extras(app.Save.Owned());
            int copies = extras.Values.Sum(), value = Packs.ExtrasValue(extras);
            var tile = Ui.Panel(parent, Skin.PanelRaised, Skin.Ink, 18, 3f, true); tile.TL(12, y, 366, 88);
            Ui.Icon(tile, "nav_cards", 56).TL(12, 16, 56, 56);
            Ui.Label(tile, "SPARE CARDS", 20, Colors.White, HorizontalAlignment.Left).TL(78, 10, 170, 28);
            Ui.Paragraph(tile, copies == 0 ? "No extras yet (you keep 2 of each)" : copies + " extra copies you can't use in a deck", 12, Skin.TextSecondary).TL(78, 40, 160, 34);
            if (copies > 0) Ui.PriceBtn(tile, value, "cur_jara", true, Sell, 104, 40, 18).TR(12, 24, 104, 40);
            else Ui.BtnDisabled(tile, "SELL", 104, 40, 18).TR(12, 24, 104, 40);
            return y + 88;
        }

        // ------------------------------------------------------------------ actions
        void Sell()
        {
            if (app.Online.LoggedIn) { app.Online.SellExtras(); return; }
            int got = app.Save.SellExtras();
            if (got <= 0) return;
            app.Save.Write(); app.Toast("Sold spare cards for " + got.ToString("N0") + " Jara"); app.Go(new ShopPage());
        }

        void Buy(PackDef def)
        {
            if (app.Online.LoggedIn) { ServerBuy(def); return; }
            var save = app.Save;
            if (save.naira < def.Price) { app.Toast("Not enough Jara. Win battles to earn more."); return; }
            save.naira -= def.Price;
            var res = Packs.Open(def, new Random(), save.pity);
            if (def.Pity) save.pity = res.Pity;
            Grant(def, res);
        }

        void OpenStarter()
        {
            var save = app.Save;
            if (save.starterClaimed) return;
            if (app.Online.LoggedIn) { ServerBuy(Packs.Starter); return; }
            save.starterClaimed = true; save.StartFreePackTimer();
            Grant(Packs.Starter, Packs.OpenStarter(new Random()), true);
        }

        void OpenFree()
        {
            var save = app.Save;
            if (!save.FreePackReady) { app.Toast("Next free pack in " + Chrome.Clock(save.FreePackSecondsLeft())); return; }
            if (app.Online.LoggedIn) { ServerBuy(Packs.Free); return; }
            save.StartFreePackTimer();
            Grant(Packs.Free, Packs.Open(Packs.Free, new Random()));
        }

        void Grant(PackDef def, Packs.Result res, bool toHome = false)
        {
            var save = app.Save;
            var fresh = new HashSet<string>();
            foreach (var id in res.Cards) { if (save.Count(id) == 0) fresh.Add(id); save.AddCard(id); }
            save.packsOpened++; save.TopUpDeck(); save.Write();
            Chrome.Sync(head);
            Ceremony = new PackCeremony(app, def, res.Cards, fresh, () => app.Go(toHome ? new HomePage() : new ShopPage())); Ceremony.Start();
        }

        void UpdateTimerUi()
        {
            if (timer == null) return;
            if (!app.Save.starterClaimed) { timer.Text = "Free · tap OPEN"; Ui.SetColor(timer, Skin.Hp); openBtn.Visible = true; return; }
            bool ready = app.Save.FreePackReady;
            timer.Text = ready ? "Ready!" : "Next in " + Chrome.Clock(app.Save.FreePackSecondsLeft());
            Ui.SetColor(timer, ready ? Skin.Hp : Skin.TextGold);
            openBtn.Visible = ready;
        }

        // ------------------------------------------------------------------ art
        /// <summary>Foil booster pack drawn from shapes: crimped ends, a lighter band and a star.</summary>
        public static Control PackArt(Node parent, Color body, float w, float h)
        {
            var box = Ui.Panel(parent, body, Skin.Ink, Mathf.Max(6, (int)(w * 0.12f)), 3.5f, true);
            box.TL(0, 0, w, h);
            box.ClipContents = true;
            var ct = Ui.Panel(box, Skin.Shade(body, 0.62f), null, 3, 0, false); ct.TL(w * 0.08f, 3, w * 0.84f, h * 0.10f);
            var cb = Ui.Panel(box, Skin.Shade(body, 0.62f), null, 3, 0, false); cb.TL(w * 0.08f, h * 0.90f - 3, w * 0.84f, h * 0.10f);
            Ui.Rect(box, Skin.Lighten(body, 0.45f)).TL(3, h * 0.34f, w - 6, h * 0.32f);
            Ui.Icon(box, "cur_hype", w * 0.66f).TL(w * 0.17f, h * 0.5f - w * 0.33f, w * 0.66f, w * 0.66f);
            return box;
        }
    }

    /// <summary>The pack-opening ritual: shake, tap, flash, then each card flips face-up with a rarity burst; summary at the end.</summary>
    internal sealed class PackCeremony
    {
        readonly App app; readonly PackDef def; readonly List<string> cards; readonly HashSet<string> fresh; readonly Action done;
        Control layer, holder, packArt, newTag; ColorRect flash;
        Label nameLabel, rarityLabel, counter, hint;
        int idx; bool busy, summary;
        static readonly Random rng = new Random();

        public PackCeremony(App app, PackDef def, List<string> cards, HashSet<string> fresh, Action done)
        { this.app = app; this.def = def; this.cards = cards; this.fresh = fresh; this.done = done; }

        bool Alive => GodotObject.IsInstanceValid(layer);

        public void Start()
        {
            layer = Ui.Node(app.Overlay, "PackCeremony"); layer.Fill();
            var scrim = Ui.Rect(layer, new Color(0.02f, 0.03f, 0.12f, 0.92f)); scrim.Fill(); scrim.MouseFilter = Control.MouseFilterEnum.Stop;
            Ui.Tappable(scrim, OnTap, false);
            var tint = def.Id == "legend" ? Skin.Purple : def.Id == "free" || def.Id == "starter" ? Skin.Green : Skin.Gold;
            packArt = ShopPage.PackArt(layer, tint, 190, 256); packArt.Center(190, 256, 0, 20);
            Anim.PopIn(packArt, 0f, 0.35f);
            var wob = layer.CreateTween();
            wob.TweenInterval(0.4); wob.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(packArt)) Anim.Wobble(packArt, 5f, 12f); }));
            hint = Ui.Label(layer, "TAP TO OPEN", 28, Colors.White); hint.Center(300, 40, 0, 190);
            Anim.Pulse(hint, 0.06f, 4f);
            flash = Ui.Rect(layer, new Color(1, 1, 1, 0)); flash.Fill();
        }

        public void OnTap()
        {
            if (busy || summary) return;
            if (packArt != null) { OpenPack(); return; }
            if (idx < cards.Count) Reveal(); else ShowSummary();
        }

        async void OpenPack()
        {
            busy = true; AudioHub.Play("pack_burst");
            var tw = flash.CreateTween(); tw.TweenProperty(flash, "color:a", 0.95f, 0.16f);
            await app.Wait(0.18f); if (!Alive) return;
            packArt.QueueFree(); packArt = null; hint.QueueFree();
            BuildRevealStage();
            var tw2 = flash.CreateTween(); tw2.TweenProperty(flash, "color:a", 0f, 0.35f);
            busy = false;
            Reveal();
        }

        void BuildRevealStage()
        {
            holder = Ui.Node(layer, "Holder"); holder.Center(240, 330, 0, -20);
            nameLabel = Ui.Label(layer, "", 30, Colors.White); nameLabel.Center(360, 40, 0, 170);
            rarityLabel = Ui.Label(layer, "", 20, Colors.White); rarityLabel.Center(360, 30, 0, 206);
            counter = Ui.Label(layer, "", 18, Skin.TextSecondary); counter.Center(200, 28, 0, 242);
            var tag = Ui.Panel(layer, Skin.Red, Colors.White, 12, 2.5f, true); tag.Center(76, 30, 80, -190); newTag = tag;
            Ui.Label(tag, "NEW!", 17, Colors.White).Fill();
            newTag.Visible = false;
            Ui.BtnBlue(layer, "SKIP", ShowSummary, 90, 40, 18).TR(14, 54, 90, 40);
            hintTap = Ui.Label(layer, "tap for next", 14, Skin.TextSecondary, HorizontalAlignment.Center, false); hintTap.Center(200, 24, 0, 300);
            flash.MoveToFront();
        }
        Label hintTap;

        async void Reveal()
        {
            busy = true;
            var id = cards[idx]; var card = Roster.Get(id); idx++;
            if (holder.GetChildCount() > 0)
            {
                var o = holder.CreateTween(); o.TweenProperty(holder, "scale", Vector2.Zero, 0.1f);
                await app.Wait(0.11f); if (!Alive) return;
            }
            Ui.Clear(holder);
            newTag.Visible = false; nameLabel.Text = ""; rarityLabel.Text = "";
            counter.Text = idx + " / " + cards.Count;
            var col = Skin.RarityBase(card.Rarity);
            CardBack(holder, col);
            holder.PivotOffset = new Vector2(120, 165); holder.Scale = Vector2.Zero;
            var t1 = holder.CreateTween(); t1.TweenProperty(holder, "scale", Vector2.One, 0.16f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            await app.Wait(0.2f); if (!Alive) return;
            var t2 = holder.CreateTween(); t2.TweenProperty(holder, "scale", new Vector2(0f, 1f), 0.12f);
            await app.Wait(0.13f); if (!Alive) return;
            Ui.Clear(holder);
            AudioHub.Play(card.Rarity switch { Rarity.Common => "flip", Rarity.Rare => "flip_rare", Rarity.Epic => "flip_epic", _ => "flip_legend" });
            var face = CardView.Build(holder, card, 220f); face.TL(10, 0, 220, 220f * CardView.H / CardView.W);
            var t3 = holder.CreateTween(); t3.TweenProperty(holder, "scale", Vector2.One, 0.2f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            await app.Wait(0.22f); if (!Alive) return;
            nameLabel.Text = card.Name; rarityLabel.Text = card.Rarity.ToString().ToUpperInvariant(); Ui.SetColor(rarityLabel, col);
            bool isNew = fresh.Contains(id);
            newTag.Visible = isNew; if (isNew) Anim.PopIn(newTag, 0f, 0.25f);
            hintTap.Text = idx < cards.Count ? "tap for next" : "tap to see all";
            Burst(card.Rarity, col);
            busy = false;
        }

        void CardBack(Control parent, Color accent)
        {
            var back = Ui.Panel(parent, Skin.Hex("#2644A0"), Skin.Ink, 22, 4f, true); back.TL(10, 0, 220, 300);
            var inner = Ui.Panel(back, Skin.Shade(accent, 0.55f), accent, 14, 3f, false); inner.Fill(10, 10, 10, 10);
            Ui.Icon(inner, "cur_hype", 110).Center(110, 110);
        }

        async void Burst(Rarity r, Color col)
        {
            int n = r == Rarity.Common ? 0 : r == Rarity.Rare ? 10 : r == Rarity.Epic ? 16 : r == Rarity.Unique ? 20 : 30;
            if (r >= Rarity.Epic)
            {
                flash.Color = new Color(col.R, col.G, col.B, r == Rarity.Legendary ? 0.6f : 0.35f);
                var f = flash.CreateTween(); f.TweenProperty(flash, "color:a", 0f, r == Rarity.Legendary ? 0.9f : 0.65f);
            }
            float dur = r == Rarity.Legendary ? 0.9f : 0.65f;
            for (int i = 0; i < n; i++)
            {
                var p = Ui.Icon(layer, "cur_hype", 18 + rng.Next(18));
                p.Modulate = Skin.Lighten(col, (float)rng.NextDouble() * 0.5f);
                float sz = p.Size.X; p.Center(sz, sz, 0, -20);
                float ang = (float)(rng.NextDouble() * Math.PI * 2), d = 160f + (float)rng.NextDouble() * 220f;
                var tw = p.CreateTween().SetParallel();
                tw.TweenProperty(p, "position", p.Position + new Vector2(Mathf.Cos(ang) * d, Mathf.Sin(ang) * d), dur).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                tw.TweenProperty(p, "modulate:a", 0f, dur);
                tw.TweenProperty(p, "scale", Vector2.One * 0.4f, dur);
                tw.Chain().TweenCallback(Callable.From(p.QueueFree));
            }
            await System.Threading.Tasks.Task.CompletedTask;
        }

        void ShowSummary()
        {
            if (summary) return;
            summary = true; busy = false;
            Ui.Clear(layer);
            var scrim = Ui.Rect(layer, new Color(0.02f, 0.03f, 0.12f, 0.94f)); scrim.Fill(); scrim.MouseFilter = Control.MouseFilterEnum.Stop;
            var title = Ui.Label(layer, def.Name.ToUpperInvariant(), 34, Skin.TextGold); title.TC(0, 60, 380, 44);
            Anim.PopIn(title, 0f, 0.3f);
            const int perRow = 3; float w = 108f, gap = 10f, h = w * CardView.MH / CardView.MW;
            float baseY = 130f;
            for (int i = 0; i < cards.Count; i++)
            {
                var card = Roster.Get(cards[i]);
                int row = i / perRow, col = i % perRow;
                int inRow = Math.Min(perRow, cards.Count - row * perRow);
                float x0 = (Theme_W - (inRow * w + (inRow - 1) * gap)) / 2f;
                var m = CardView.Mini(layer, card, w); m.TL(x0 + col * (w + gap), baseY + row * (h + 12), w, h);
                Anim.PopIn(m, 0.08f * i + 0.1f, 0.3f);
                if (fresh.Contains(cards[i]))
                {
                    var tag = Ui.Panel(layer, Skin.Red, Colors.White, 9, 2f, true); tag.TL(x0 + col * (w + gap) - 4, baseY + row * (h + 12) - 8, 46, 22);
                    Ui.Label(tag, "NEW", 12, Colors.White).Fill();
                    Anim.PopIn(tag, 0.08f * i + 0.35f, 0.25f);
                }
            }
            var ok = Ui.BtnGold(layer, "DONE", Finish, 220, 60, 30); ok.BC(0, 100, 220, 60);
            Anim.Pulse(ok, 0.04f, 3f);
        }
        const float Theme_W = 390f;

        void Finish() { if (Alive) layer.QueueFree(); done?.Invoke(); }
    }
}
