using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// Story tab: a winding road map (chapter 1 at the bottom, the journey climbs upward) and a briefing sheet for each chapter.
    /// Cleared chapters are green, the next one is gold and pulsing, later ones are locked.
    /// </summary>
    public partial class StoryPage : Page
    {
        public static int PendingBrief;                       // set to open a chapter's briefing when the map appears
        ScrollContainer sc; Control content; float top, bottom;
        const float StepY = 150f, NodeTop = 70f;

        public override void Build(float t, float b)
        {
            top = t; bottom = b;
            var save = app.Save;
            BuildBackdrop();

            float navH = NavBar.Height(bottom);
            float listTop = top + Skin.TopBarH + 52f;
            content = Ui.ScrollArea(this, listTop, navH, out sc);
            int n = Story.Chapters.Count;
            float contentH = NodeTop * 2 + (n - 1) * StepY + 60f;
            content.CustomMinimumSize = new Vector2(Skin.W, contentH);

            Scenery(contentH);
            // road first, nodes on top
            var pts = Story.Chapters.Select((c, i) => NodePos(i, contentH)).ToList();
            for (int i = 0; i < n - 1; i++) Road(pts[i], pts[i + 1], save.StoryUnlocked(Story.Chapters[i + 1].Id));
            for (int i = 0; i < n; i++) Node(Story.Chapters[i], pts[i], save);

            Chrome.TopBar(this, top, "STORY", true, false);
            ProgressStrip(top + Skin.TopBarH + 4f, save);
            NavBar.Build(this, Tab.Story, bottom);

            // start the view on the current chapter
            int cur = Math.Max(0, Story.Chapters.FindIndex(c => c.Id == (save.StoryNextId == 0 ? n : save.StoryNextId)));
            CallDeferred(nameof(Focus), pts[Math.Min(cur, n - 1)].Y);
            if (PendingBrief > 0) { int id = PendingBrief; PendingBrief = 0; CallDeferred(nameof(OpenBrief), id); }
        }

        void OpenBrief(int id) { if (IsInstanceValid(this)) Briefing(Story.Get(id)); }

        void Focus(float y)
        {
            if (!IsInstanceValid(sc)) return;
            float viewH = sc.Size.Y;
            sc.ScrollVertical = (int)Mathf.Max(0, y - viewH * 0.55f);
        }

        void BuildBackdrop()
        {
            Ui.Gradient(this, Skin.Hex("#4B2F8E"), Skin.Hex("#14236B")).Fill();
            var rng = new Random(7);
            for (int i = 0; i < 26; i++)   // faint stars
            {
                var s = Ui.Rect(this, new Color(1, 1, 1, 0.12f + (float)rng.NextDouble() * 0.2f));
                float sz = 1.5f + (float)rng.NextDouble() * 2f; s.TL((float)rng.NextDouble() * 380, 30 + (float)rng.NextDouble() * 330, sz, sz);
            }
        }

        void ProgressStrip(float y, SaveData save)
        {
            int n = Story.Chapters.Count, done = save.storyDone.Count;
            var strip = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 16, 2.5f, true); strip.TL(14, y, 362, 36);
            var label = done >= n ? "Story complete!" : $"Chapter {Math.Min(n, done + 1)} of {n}";
            Ui.Label(strip, label, 15, done >= n ? Skin.TextGold : Colors.White, HorizontalAlignment.Left).TL(14, 0, 170, 34);
            var track = Ui.Panel(strip, Skin.Shade(Skin.Green, 0.35f), null, 7, 0, false); track.TL(176, 11, 168, 14);
            if (done > 0) Ui.Panel(track, Skin.Green, null, 7, 0, false).TL(0, 0, Mathf.Max(10, 168f * done / n), 14);
            Ui.Label(strip, done + "/" + n, 13, Colors.White, HorizontalAlignment.Center, true).TL(176, 9, 168, 18);
        }

        // ------------------------------------------------------------------ road + nodes
        static Vector2 NodePos(int i, float contentH)
        {
            float[] xs = { 112, 276, 130, 262, 112, 276, 130, 262 };
            return new Vector2(xs[i % xs.Length], contentH - NodeTop - 30 - i * StepY);
        }

        /// <summary>Soft terrain blobs, little Lagos skyline silhouettes and sparkles so the map isn't an empty field.</summary>
        void Scenery(float contentH)
        {
            var rng = new Random(11);
            for (int i = 0; i < 16; i++)
            {
                float w = 110 + (float)rng.NextDouble() * 130, h = 50 + (float)rng.NextDouble() * 50;
                float x = (float)rng.NextDouble() * (Skin.W - w * 0.6f) - w * 0.2f, y = 30 + (float)rng.NextDouble() * (contentH - 90);
                bool warm = i % 3 == 0;
                var blob = Ui.Panel(content, warm ? new Color(0.95f, 0.55f, 0.25f, 0.07f) : new Color(0.55f, 0.45f, 1f, 0.08f), null, (int)(h / 2), 0, false); blob.TL(x, y, w, h);
                blob.MouseFilter = Control.MouseFilterEnum.Ignore;
            }
            for (int i = 0; i < 9; i++)     // skyline strips
            {
                float baseY = 80 + i * (contentH - 160) / 8f + (float)rng.NextDouble() * 40, x0 = (i % 2 == 0 ? 6f : Skin.W - 96f);
                for (int k = 0; k < 6; k++)
                {
                    float bw = 10 + (float)rng.NextDouble() * 8, bh = 14 + (float)rng.NextDouble() * 34;
                    var b = Ui.Rect(content, new Color(0.08f, 0.05f, 0.30f, 0.38f)); b.TL(x0 + k * 14f, baseY - bh, bw, bh); b.MouseFilter = Control.MouseFilterEnum.Ignore;
                    if (rng.Next(3) == 0) { var win = Ui.Rect(content, new Color(1f, 0.85f, 0.4f, 0.55f)); win.TL(x0 + k * 14f + 3, baseY - bh + 4, 3, 3); win.MouseFilter = Control.MouseFilterEnum.Ignore; }
                }
            }
            for (int i = 0; i < 40; i++)
            {
                var s = Ui.Rect(content, new Color(1, 1, 1, 0.10f + (float)rng.NextDouble() * 0.2f)); float sz = 1.5f + (float)rng.NextDouble() * 2f;
                s.TL((float)rng.NextDouble() * (Skin.W - 4), (float)rng.NextDouble() * contentH, sz, sz); s.MouseFilter = Control.MouseFilterEnum.Ignore;
            }
        }

        void Road(Vector2 a, Vector2 b, bool open)
        {
            var pts = new List<Vector2>();
            float dy = (b.Y - a.Y) * 0.5f;
            Vector2 c1 = a + new Vector2(0, dy), c2 = b - new Vector2(0, dy);
            for (int i = 0; i <= 24; i++)
            {
                float t = i / 24f, u = 1 - t;
                pts.Add(u * u * u * a + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * b);
            }
            Line2D Make(float width, Color col)
            {
                var l = new Line2D { Width = width, DefaultColor = col, JointMode = Line2D.LineJointMode.Round, BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round, Antialiased = true };
                foreach (var p in pts) l.AddPoint(p);
                content.AddChild(l); return l;
            }
            Make(20, new Color(0, 0, 0, 0.35f));
            Make(15, open ? Skin.Hex("#8A5A2B") : Skin.Hex("#3A4A93"));
            Make(9, open ? Skin.Hex("#F2D49B") : Skin.Hex("#5668B8"));
            if (!open) Make(2.5f, new Color(1, 1, 1, 0.22f));
        }

        void Node(Chapter ch, Vector2 pos, SaveData save)
        {
            bool cleared = save.StoryCleared(ch.Id), unlocked = save.StoryUnlocked(ch.Id), current = unlocked && !cleared;
            float size = ch.Boss ? 86f : 70f;
            var holder = Ui.Node(content, "Chapter " + ch.Id); holder.TL(pos.X - size / 2f, pos.Y - size / 2f, size, size);

            Color face = cleared ? Skin.Green : current ? Skin.Gold : Skin.Hex("#4A3F8C");
            Color edge = cleared ? Skin.GreenEdge : current ? Skin.GoldEdge : Skin.Hex("#2B2360");
            if (current) { var halo = Ui.Panel(holder, Skin.A(Skin.Hex("#FFE27A"), 0.30f), null, (int)(size / 2 + 12), 0, false); halo.TL(-12, -12, size + 24, size + 24); Anim.Pulse(halo, 0.1f, 3f); }
            var lip = Ui.Panel(holder, edge, Skin.Ink, (int)(size / 2), 3.5f, true); lip.TL(0, 0, size, size);
            var disc = Ui.Panel(lip, face, null, (int)(size / 2) - 3, 0, false); disc.TL(3, 3, size - 6, size - 9);
            if (ch.Boss && unlocked) Ui.Panel(holder, new Color(0, 0, 0, 0), Skin.Red, (int)(size / 2), 4.5f, false).TL(-3, -3, size + 6, size + 6);

            if (!unlocked) Ui.Lock(holder, size * 0.46f, new Color(1, 1, 1, 0.75f)).TL(size * 0.27f, size * 0.22f, size * 0.46f, size * 0.46f);
            else Ui.Label(holder, ch.Id.ToString(), ch.Boss ? 40 : 34, cleared ? Colors.White : Skin.TextOnGold, HorizontalAlignment.Center, !current).TL(0, 0, size, size - 6);
            if (cleared)
            {
                var badge = Ui.Panel(holder, Skin.Gold, Skin.Ink, 13, 2.5f, true); badge.TL(size - 24, -4, 28, 28);
                Ui.Check(badge, 20, Skin.TextOnGold).TL(4, 4, 20, 20);
            }
            if (ch.Boss) Ui.Chip(holder, "BOSS", Skin.Red, Skin.RedEdge, size / 2 - 24, size - 12, 48, 20, 12);

            // label plate on the side with more room
            bool labelRight = pos.X < Skin.W / 2f;
            float lw = 138f, lh = 62f;
            float lx = labelRight ? pos.X + size / 2f + 10f : pos.X - size / 2f - 10f - lw;
            var plate = Ui.Panel(content, Skin.A(Skin.PanelDeep, unlocked ? 0.92f : 0.7f), Skin.Ink, 14, 2.5f, true); plate.TL(lx, pos.Y - lh / 2f - 4f, lw, lh);
            var title = Ui.Label(plate, ch.Title, 16, unlocked ? Colors.White : new Color(1, 1, 1, 0.55f), HorizontalAlignment.Left); title.TL(9, 3, lw - 14, 24); Ui.FitText(title, 10);
            Ui.Label(plate, ch.Place, 11, Skin.TextSecondary, HorizontalAlignment.Left, false, true).TL(9, 26, lw - 14, 16);
            var modeCol = ch.Mode == Mode.Duel ? Skin.Blue : ch.Mode == Mode.Teams ? Skin.Green : Skin.Purple;
            Ui.Chip(plate, ch.ModeLabel, Skin.Shade(modeCol, unlocked ? 0.85f : 0.5f), Skin.Ink, 9, 41, ch.Mode == Mode.FreeForAll ? 92 : 44, 16, 10);

            int id = ch.Id;
            Ui.Tappable(holder, () => OnNodeTap(id));
            Ui.Tappable(plate, () => OnNodeTap(id), false);
            if (current) Anim.PopIn(holder, 0.05f, 0.4f);
        }

        void OnNodeTap(int id)
        {
            var save = app.Save;
            if (!save.StoryUnlocked(id)) { app.Toast("Clear Chapter " + (id - 1) + " first"); return; }
            Briefing(Story.Get(id));
        }

        // ------------------------------------------------------------------ briefing sheet
        public void Briefing(Chapter ch)
        {
            var save = app.Save;
            bool cleared = save.StoryCleared(ch.Id);
            var scrim = Ui.Rect(app.Overlay, new Color(0.02f, 0.03f, 0.12f, 0.78f)); scrim.Fill(); scrim.MouseFilter = Control.MouseFilterEnum.Stop;
            Ui.Tappable(scrim, scrim.QueueFree, false);

            int foes = ch.Foes.Count + (ch.Ally != null ? 1 : 0);
            float w = 350f;
            float blurbH = 52f, ruleH = 50f;
            float h = 20 + 30 + 28 + 24 + blurbH + 10 + 88 + 10 + ruleH + 12 + 118 + 24 + 60 + 16;
            var box = Ui.Panel(scrim, Skin.Panel, ch.Boss ? Skin.Red : Skin.Gold, 24, 4f, true, Skin.A(ch.Boss ? Skin.Red : Skin.Gold, 0.35f));
            box.Center(w, h, 0, -8); box.MouseFilter = Control.MouseFilterEnum.Stop;
            Ui.Tappable(box, () => { }, false);

            float y = 12;
            Ui.Label(box, "CHAPTER " + ch.Id + (ch.Boss ? "  ·  BOSS" : ""), 13, ch.Boss ? Skin.Red : Skin.TextGold).TL(0, y, w, 20); y += 20;
            var title = Ui.Label(box, ch.Title, 30, Colors.White); title.TL(10, y, w - 20, 38); Ui.FitText(title, 18); y += 38;
            Ui.Label(box, ch.Place + "   ·   " + ch.ModeLabel, 13, Skin.TextSecondary, HorizontalAlignment.Center, false, true).TL(0, y, w, 20); y += 28;
            Ui.Paragraph(box, ch.Blurb, 14, Colors.White, HorizontalAlignment.Center).TL(18, y, w - 36, blurbH); y += blurbH + 6;

            // opponents row
            var all = new List<(Foe f, bool ally)>(ch.Foes.Select(f => (f, false)));
            if (ch.Ally != null) all.Add((ch.Ally, true));
            float cell = 76f, x0 = (w - cell * all.Count) / 2f;
            for (int i = 0; i < all.Count; i++)
            {
                var (f, ally) = all[i];
                var col = ally ? Skin.Ally : Skin.Enemy;
                var b = Ui.PortraitBadge(box, f.PortraitId, 52, col); b.TL(x0 + i * cell + (cell - 52) / 2f, y, 52, 52);
                var nm = Ui.Label(box, f.Name, 11, Colors.White); nm.TL(x0 + i * cell - 4, y + 54, cell + 8, 16); Ui.FitText(nm, 8);
                Ui.Label(box, ally ? "PARTNER" : "FOE", 9, col, HorizontalAlignment.Center, false).TL(x0 + i * cell, y + 70, cell, 14);
            }
            y += 92;

            var rule = Ui.Panel(box, Skin.PanelDeep, Skin.Ink, 12, 2.5f, false); rule.TL(14, y, w - 28, ruleH);
            Ui.Label(rule, "TIP", 10, Skin.TextGold, HorizontalAlignment.Left, false).TL(10, 3, 40, 14);
            Ui.Paragraph(rule, ch.Rule, 13, Skin.TextSecondary).TL(10, 16, w - 48, 32);
            y += ruleH + 12;

            // rewards
            Ui.Label(box, cleared ? "CLEARED  ·  replay pays 20" : "FIRST CLEAR REWARDS", 12, cleared ? Skin.Green : Skin.TextGold).TL(0, y, w, 16);
            y += 20;
            var rewards = Ui.Node(box, "Rewards"); rewards.TL(0, y, w, 90);
            float rx = 0; var items = new List<(Action<float> draw, float width)>();
            float total = 0;
            if (!cleared)
            {
                items.Add((x => RewardChip(rewards, "cur_naira", "+" + ch.RewardNaira, x, 20), 86)); total += 90;
                if (ch.RewardGems > 0) { items.Add((x => RewardChip(rewards, "cur_gem", "+" + ch.RewardGems, x, 20), 70)); total += 74; }
                foreach (var cid in ch.RewardCards)
                {
                    var card = Roster.Get(cid);
                    int have = save.Count(cid);
                    items.Add((x => { var m = CardView.Mini(rewards, card, 64, -1, false, false); m.TL(x, 0, 64, 64 * 1.28f); if (have == 0) Ui.Chip(rewards, "NEW", Skin.Red, Skin.Ink, x + 46, -6, 36, 16, 10); }, 64)); total += 68;
                }
            }
            else { items.Add((x => RewardChip(rewards, "cur_naira", "+20", x, 20), 80)); total += 84; }
            rx = (w - (total - 4)) / 2f;
            foreach (var (draw, iw) in items) { draw(rx); rx += iw + 4; }
            y += 100;

            // buttons
            string err = Decks.Validate(save.DeckCards(), save.Owned());
            if (err != null)
            {
                Ui.BtnDisabled(box, "Fix your deck first", 190, 52, 17).TL(14, y, 190, 52);
                Ui.BtnGold(box, "Cards", () => app.Go(new DeckPage()), 128, 52, 20).TL(w - 14 - 128, y, 128, 52);
            }
            else
            {
                Ui.BtnGold(box, cleared ? "REPLAY" : "START", () => Begin(ch), 206, 56, 28).TL(14, y - 2, 206, 56);
                Ui.BtnBlue(box, "My deck", () => app.Go(new DeckPage()), 112, 56, 18).TL(w - 14 - 112, y - 2, 112, 56);
            }
            Anim.PopIn(box, 0f, 0.26f);
        }

        static void RewardChip(Control parent, string icon, string text, float x, float y)
        {
            var p = Ui.Panel(parent, Skin.PanelDeep, Skin.Ink, 16, 2.5f, false); p.TL(x, y, text.Length > 3 ? 86 : 70, 38);
            Ui.Icon(p, icon, 34).TL(2, 1, 34, 34);
            Ui.Label(p, text, 18, Colors.White, HorizontalAlignment.Center).TL(36, 0, p.Size.X - 38, 36);
        }

        void Begin(Chapter ch)
        {
            Dialogue.Play(app, ch.Intro, ch.Place, () => app.Go(new BattlePage(ch)));
        }

        // ------------------------------------------------------------------ demo hooks
        public void DemoBrief(int id) => Briefing(Story.Get(id));
        public void DemoDialogue(int id, bool outro = false) { var ch = Story.Get(id); Dialogue.Play(app, outro ? ch.Outro : ch.Intro, ch.Place, () => { }); }
    }
}
