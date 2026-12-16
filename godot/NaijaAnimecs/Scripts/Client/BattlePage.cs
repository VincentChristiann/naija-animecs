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
    /// Portrait battle vs bots: quick 1v1 or a story chapter (1v1, 2v2 with an AI partner, or free-for-all).
    /// 1v1 gives both boards big cards; with 3+ other players their boards become compact rows so everything fits.
    /// </summary>
    public partial class BattlePage : Page
    {
        enum Mode { Idle, PickTarget, PickPowerupTarget, BotTurn, Over }
        static readonly string[] FoeNames = { "Chief Agbero", "Mama Ngozi", "Oga Senator", "Zara.exe", "Baba Fuji", "Danfo Don" };

        readonly Chapter chapter;
        Game g; Player me, foe;
        List<Player> others = new();                       // everyone except you, in seat order
        readonly Dictionary<int, Control> boardHolders = new();
        Control handRow, powerRow, sheetHolder, actionBar;
        Label logText, roundText, vibesText, hypeValue, banner;
        Panel hypeFill; Ui.GameButton endTurnBtn;
        float top, bottom, trackW = 108f;
        Mode mode = Mode.Idle;
        Fighter pendingFighter; int pendingMove = -1, pendingPower = -1;
        HashSet<int> targetUids = new();
        int selectedHand = -1; bool rewarded, botRunning; int logShown;
        // layout
        bool multi; float bhMe = 150, bhOther = 150, rowH = 104;
        readonly Dictionary<int, Control> fighterRects = new();
        readonly Dictionary<int, Rect2> ghosts = new();        // where each fighter was before the last redraw (K.O.ed ones are gone)

        OnlineMatch online; JsonObject onlineOver; bool netHooked; double leaveArmed;
        public BattlePage(OnlineMatch m) { online = m; }
        public BattlePage() { }
        public BattlePage(Chapter ch) { chapter = ch; }
        public override Page Clone() => online != null ? new BattlePage(online) : new BattlePage(chapter);

        public override void Build(float t, float b)
        {
            top = t; bottom = b;
            var save = app.Save;
            if (online != null)
            {
                ApplyState(online.Latest ?? online.FirstState);
                app.Online.Message += OnNet; netHooked = true;
                multi = others.Count > 1;
                BuildLayout(); Refresh();
                var tick = new Godot.Timer { WaitTime = 0.5, Autostart = true }; AddChild(tick); tick.Timeout += () => { if (roundText != null && g != null) roundText.Text = RoundText(); };
                return;
            }
            var err = save.DeckProblem();
            if (err != null) { BuildBlocked(err); return; }

            if (chapter != null) g = Story.Build(chapter, save.playerName, save.DeckCards(), save.BattleSlots());
            else
            {
                var rng = new Random();
                string foeName = FoeNames[rng.Next(FoeNames.Length)];
                var foePower = Powerups.All.OrderBy(_ => rng.Next()).Take(2).Select(d => new PowerupSlot(d, 1 + rng.Next(2))).ToList();
                var mine = save.DeckCards();
                var top = mine.Max(c => c.Rarity);
                g = Game.NewDuel(save.playerName, foeName, mine, Decks.BuildRandom(rng, null, Decks.FoeSize(mine.Count), mine.Count >= Game.DeckSize ? null : (Rarity?)(top < Rarity.Rare ? Rarity.Rare : top)), save.BattleSlots(), foePower);
            }
            me = g.Players[0]; others = g.Players.Skip(1).ToList(); foe = others.First(p => p.Team != me.Team);
            multi = others.Count > 1;
            BuildLayout();
            Refresh();
            if (!save.seenTutorial && chapter == null) StartTutorial();
        }

        async void StartTutorial()
        {
            await app.Wait(0.5f); if (!IsInstanceValid(this)) return;
            Rect2? R(Control c) => c != null && IsInstanceValid(c) ? c.GetGlobalRect() : null;
            var steps = new List<Tutorial.Step>
            {
                new() { Title = "Welcome to battle!", Text = "Knock out every enemy fighter to win. Let's take a quick tour.", Target = () => null },
                new() { Title = "Your hand", Text = "Tap a card, then tap DEPLOY to put it on your board. Stronger cards cost more Vibes.", Target = () => R(handRow) },
                new() { Title = "Vibes", Text = "Vibes are your energy. They refill every turn and pay for deploying and using moves.", Target = () => R(vibesText?.GetParent<Control>()) },
                new() { Title = "Your fighters", Text = "Tap a fighter to see its moves. Each fighter can act once per turn. Moves can hit, heal, shield or stun.", Target = () => R(boardHolders[me.Pid]) },
                new() { Title = "Hype and powerups", Text = "Acting fills the Hype meter. Spend Hype on a powerup for a big swing. Each powerup works once per battle.", Target = () => { var a = R(powerRow); var b = R(hypeFill?.GetParent()?.GetParent<Control>()); return a.HasValue && b.HasValue ? a.Value.Merge(b.Value) : a; } },
                new() { Title = "End your turn", Text = "Done acting? Tap END TURN. After round 14 every fighter takes growing damage, so don't stall!", Target = () => R(endTurnBtn) },
            };
            Tutorial.Run(app, steps, () => { app.Save.seenTutorial = true; app.Save.Write(); });
        }

        public override void _ExitTree() { if (netHooked) app.Online.Message -= OnNet; }

        // ------------------------------------------------------------------ online
        void ApplyState(JsonObject m)
        {
            var ng = OnlineView.ToGame(m["view"].AsObject());
            ng.Log.AddRange(online.Log); ng.Events.AddRange(OnlineView.Events(m["events"]));
            g = ng; me = g.Players[online.Seat];
            var order = new List<Player>();
            for (int i = 1; i < g.Players.Count; i++) order.Add(g.Players[(online.Seat + i) % g.Players.Count]);
            others = order; foe = others.FirstOrDefault(p => p.Team != me.Team) ?? others[0];
        }

        void OnNet(JsonObject m)
        {
            if (!IsInstanceValid(this) || IsQueuedForDeletion()) return;
            switch ((string)m["t"])
            {
                case "state":
                    online.Note(m); ApplyState(m);
                    if (mode != Mode.Over) { mode = Mode.Idle; selectedHand = -1; targetUids.Clear(); pendingFighter = null; pendingMove = -1; pendingPower = -1; Ui.Clear(sheetHolder); }
                    Refresh(); break;
                case "over": onlineOver = m; break;
                case "left": app.Go(new OnlinePage()); break;
                case "_closed": app.Go(new OnlinePage()); break;
            }
        }

        string RoundText()
        {
            int round = (g.TurnNo - 1) / g.Players.Count + 1;
            return online == null ? "Round " + round : "R" + round + (g.Active == me && !g.Over ? "  ·  " + (int)Math.Ceiling(online.SecondsLeft) + "s" : "");
        }

        // one place that either applies an action locally or sends it to the server
        void DoPlay(int i)
        {
            if (online == null) { g.PlayCard(i); return; }
            if (!g.CanPlay(i)) throw new GameError("Not enough Vibes, or your board is full");
            online.Send(new GameAction { Kind = ActionKind.Play, Index = i });
        }
        void DoMove(int uid, int idx, int? tg)
        {
            if (online == null) { g.UseMove(uid, idx, tg); return; }
            var f = g.Find(uid); if (f == null || !g.CanUse(f, idx)) throw new GameError("That move isn't available right now");
            online.Send(new GameAction { Kind = ActionKind.Move, FighterUid = uid, MoveIdx = idx, TargetUid = tg });
        }
        void DoPower(int slot, int? tg)
        {
            if (online == null) { g.UsePowerup(slot, tg); return; }
            if (!g.CanUsePowerup(slot)) throw new GameError("Powerup isn't ready");
            online.Send(new GameAction { Kind = ActionKind.Powerup, Index = slot, TargetUid = tg });
        }
        void DoEnd() { if (online == null) g.EndTurn(); else online.Send(GameAction.End()); }

        void BuildBlocked(string err)
        {
            Ui.PageBackground(this);
            var box = Ui.Panel(this, Skin.Panel, Skin.Gold, 20, 3f, true); box.Center(330, 240, 0, 10);
            bool starter = !app.Save.starterClaimed && app.Save.collection.Count == 0;
            Ui.Label(box, starter ? "Welcome!" : "Deck not ready", 26, Skin.TextGold).TL(0, 14, 330, 34);
            Ui.Paragraph(box, starter ? "You start with no cards. Open your free Starter Pack to get your first 3." : err, 16, Colors.White, HorizontalAlignment.Center).TL(18, 58, 294, 60);
            if (starter) Ui.BtnGold(box, "Open Starter Pack", () => app.Go(new ShopPage(false, true)), 250, 52, 20).TL(40, 130, 250, 52);
            else Ui.BtnGold(box, "Open Cards", () => app.Go(new DeckPage()), 250, 52, 20).TL(40, 130, 250, 52);
            Ui.BtnBlue(box, "Home", () => app.Go(new HomePage()), 120, 40, 16).TL(105, 190, 120, 40);
        }

        // ------------------------------------------------------------------ layout
        // Top to bottom: header | opponents | log | hype + powerups | (partner) | your board | deploy bar | hand | vibes + end turn.
        // Heights adapt to the screen: on tall phones the cards get taller (more portrait visible); on short ones rows shrink.
        void BuildLayout()
        {
            Ui.PageBackground(this);
            float H = app.CanvasHeight;
            var foeGlow = Ui.Gradient(this, new Color(0.85f, 0.12f, 0.25f, 0.34f), new Color(0.85f, 0.12f, 0.25f, 0f)); foeGlow.TL(0, 0, 390, 300);
            var allyGlow = Ui.Gradient(this, new Color(0.05f, 0.6f, 0.45f, 0f), new Color(0.05f, 0.6f, 0.45f, 0.32f)); allyGlow.SetAnchorsPreset(Control.LayoutPreset.BottomWide); allyGlow.OffsetTop = -360; allyGlow.OffsetBottom = 0;

            const float headerH = 36, logH = 26, powerH = 54, handH = 100, barH = 76, actionH = 32;
            float handY = H - bottom - barH - handH;
            float actionY = handY - actionH - 6;
            float usable = actionY - (top + headerH);                 // space for everything between header and deploy bar
            int boards = others.Count + (me != null ? 1 : 0);

            int nOther = others.Count;
            if (!multi)
            {
                // duel: two big boards share what is left
                float fixedH = logH + powerH;
                float gap = 8f;
                float bh = Mathf.Clamp((usable - fixedH - gap * 4) / 2f, 150f, 206f);
                bhMe = bhOther = bh;
                float spare = usable - fixedH - 2 * bh;
                gapV = Mathf.Clamp(spare / 4f, 5f, 26f);
            }
            else
            {
                // 2v2 / FFA: three compact rows + your board; shrink rows then your board on short screens
                rowH = 104; bhMe = 150;
                float need() => nOther * rowH + logH + powerH + bhMe + 6 * 10;
                while (need() > usable && rowH > 88) rowH -= 2;
                while (need() > usable && bhMe > 128) bhMe -= 2;
                float spare = usable - (nOther * rowH + logH + powerH + bhMe);
                gapV = Mathf.Clamp(spare / 6f, 4f, 16f);
            }

            float y = top;
            var fb = Ui.Panel(this, Skin.PanelDeep, Skin.Enemy, 17, 2.5f, true); fb.TL(14, y, 200, headerH);
            string headline = chapter != null ? $"Ch.{chapter.Id} · {chapter.Title}" : foe.Name;
            var hl = Ui.Label(fb, headline, 17, Colors.White); hl.Fill(6, 0, 6, 0); Ui.FitText(hl, 10);
            var rb = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 17, 2.5f, true); rb.TL(266, y, 110, headerH);
            roundText = Ui.Label(rb, "Round 1", 16, Skin.TextGold); roundText.Fill();
            Ui.Btn(this, "X", Skin.PanelRaised, Skin.Hex("#24357A"), LeaveBattle, 36, 36, 16).TL(222, y, 36, 36);
            y += headerH + gapV;

            // opponents (foes first, then your partner)
            var order = others.Where(p => p.Team != me.Team).Concat(others.Where(p => p.Team == me.Team)).ToList();
            var foes = order.Where(p => p.Team != me.Team).ToList(); var partners = order.Where(p => p.Team == me.Team).ToList();
            foreach (var p in foes) { y = AddBoard(p, y); }

            Divider(y + logH / 2f);
            var logBox = Ui.Panel(this, new Color(0.06f, 0.08f, 0.2f, 0.9f), null, 12, 0, false); logBox.TL(14, y, 362, logH);
            logText = Ui.Label(logBox, "", 13, Skin.TextSecondary, HorizontalAlignment.Center, false, true); logText.TL(8, 0, 346, logH);
            y += logH + gapV;

            // hype meter and the three powerup orbs share one row
            var hm = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 17, 2.5f, true); hm.TL(14, y + 4, 196, 38);
            Ui.Icon(hm, "cur_hype", 28).TL(6, 4, 28, 28);
            var track = Ui.Panel(hm, Skin.Shade(Skin.Hype, 0.30f), null, 8, 0, false); track.TL(38, 11, trackW, 16);
            hypeFill = Ui.Panel(track, Skin.Hype, null, 8, 0, false); hypeFill.TL(0, 0, 0, 16);
            hypeValue = Ui.Label(hm, "0", 18, Colors.White, HorizontalAlignment.Right); hypeValue.TL(38 + trackW + 2, 0, 196 - 38 - trackW - 8, 34);
            powerRow = Ui.Node(this, "Powerups"); powerRow.TL(214, y, 162, powerH);
            y += powerH + gapV;

            foreach (var p in partners) { y = AddBoard(p, y); }
            Zone(y, bhMe, true);
            var mine = Ui.Node(this, "MyBoard"); mine.TL(14, y, 362, bhMe); boardHolders[me.Pid] = mine;
            y += bhMe;

            actionBar = Ui.Node(this, "HandActions"); actionBar.TL(14, actionY, 362, actionH);
            handRow = Ui.Node(this, "Hand"); handRow.TL(14, handY, 362, handH);

            var vb = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 20, 2.5f, true); vb.BC(-107, bottom + 12, 150, 44);
            Ui.Icon(vb, "cur_bolt", 34).TL(5, 4, 34, 34);
            vibesText = Ui.Label(vb, "1/1", 22, Colors.White, HorizontalAlignment.Left); vibesText.TL(46, 0, 98, 40);
            endTurnBtn = Ui.BtnGold(this, "End Turn", EndTurn, 190, 52, 22); endTurnBtn.BC(87, bottom + 8, 190, 52);

            banner = Ui.Label(this, "", 17, Skin.TextGold); banner.TL(14, actionY, 362, actionH);
            sheetHolder = Ui.Node(this, "SheetHolder"); sheetHolder.Fill();
        }

        float gapV = 8f;

        /// <summary>Tinted arena floor behind one side's board: red for foes, green for you and your partner.</summary>
        void Zone(float y, float h, bool friendly)
        {
            Color c = friendly ? new Color(0.10f, 0.75f, 0.50f) : new Color(0.92f, 0.20f, 0.34f);
            var z = Ui.Panel(this, new Color(c.R, c.G, c.B, 0.13f), new Color(c.R, c.G, c.B, 0.38f), 20, 2f, false); z.TL(6, y - 5, 378, h + 10); z.MouseFilter = MouseFilterEnum.Ignore;
            var sheen = Ui.Gradient(z, new Color(1, 1, 1, 0.10f), new Color(1, 1, 1, 0f)); sheen.TL(2, 2, 374, Mathf.Min(34f, h * 0.3f));
            sheen.MouseFilter = MouseFilterEnum.Ignore;
        }

        /// <summary>Glowing divider with a VS badge between the two sides.</summary>
        void Divider(float y)
        {
            var line = Ui.Gradient(this, new Color(1f, 0.85f, 0.35f, 0f), new Color(1f, 0.85f, 0.35f, 0.55f)); line.TL(14, y - 1, 181, 2); line.MouseFilter = MouseFilterEnum.Ignore;
            var line2 = Ui.Gradient(this, new Color(1f, 0.85f, 0.35f, 0.55f), new Color(1f, 0.85f, 0.35f, 0f)); line2.TL(195, y - 1, 181, 2); line2.MouseFilter = MouseFilterEnum.Ignore;
        }

        float AddBoard(Player p, float y)
        {
            float h = multi ? rowH : bhOther;
            Zone(y, h, p.Team == me.Team);
            var holder = Ui.Node(this, "Board " + p.Name); holder.TL(14, y, 362, h);
            boardHolders[p.Pid] = holder;
            return y + h + gapV + (multi ? 4f : 0f);
        }

        void LeaveBattle()
        {
            if (mode == Mode.Over) return;
            if (online != null)
            {
                double now = Time.GetTicksMsec() / 1000.0;
                if (now - leaveArmed > 3) { leaveArmed = now; app.Toast(online.Rated ? "Tap X again to forfeit (counts as a loss)" : "Tap X again to leave the match"); return; }
                online.Leave(); app.Go(new OnlinePage()); return;
            }
            if (chapter != null) app.Go(new StoryPage()); else app.Go(new HomePage());
        }

        // ------------------------------------------------------------------ refresh
        void Refresh()
        {
            if (g == null || !IsInstanceValid(this)) return;
            ghosts.Clear();
            foreach (var kv in fighterRects) if (IsInstanceValid(kv.Value)) ghosts[kv.Key] = kv.Value.GetGlobalRect();
            fighterRects.Clear();
            foreach (var p in others) RenderBoard(boardHolders[p.Pid], p);
            RenderBoard(boardHolders[me.Pid], me);
            RenderHand(); RenderPowerups(); RenderStatus();
            bool out_ = me.Eliminated && !g.Players.Any(p => p.Team == me.Team && !p.Eliminated);   // free-for-all: you are out
            if ((g.Over || out_) && mode != Mode.Over) { mode = Mode.Over; ShowResult(); }
            else if (online == null && !g.Over && g.Active.Pid != me.Pid && mode != Mode.Over && !botRunning) BotTurn();
            // events need on-screen rects, so wait one frame for layout
            CallDeferred(nameof(ProcessEvents));
        }

        bool wasMyTurn;
        bool Won => g.Over && g.WinnerTeam == me.Team;

        void RenderStatus()
        {
            int round = (g.TurnNo - 1) / g.Players.Count + 1;
            roundText.Text = RoundText();
            vibesText.Text = me.Vibes + "/" + me.MaxVibes;
            hypeValue.Text = me.Hype.ToString();
            var tw = hypeFill.CreateTween(); tw.TweenProperty(hypeFill, "size:x", trackW * me.Hype / Game.MaxHype, 0.25f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            if (g.Log.Count > logShown || logText.Text == "") { logText.Text = g.Log.Count > 0 ? g.Log[g.Log.Count - 1].Trim() : ""; logShown = g.Log.Count; }
            bool myTurn = g.Active == me && !g.Over && mode != Mode.BotTurn;
            if (myTurn && !wasMyTurn) { AudioHub.Play("turn"); Fx.Banner(g.TurnNo <= 1 ? "FIGHT!" : "YOUR TURN", g.TurnNo <= 1 ? Skin.Red : Skin.Gold); }
            wasMyTurn = myTurn;
            banner.Text = online != null && !g.Over && g.Active != me ? g.Active.Name + " is playing..."
                        : me.Eliminated && !g.Over ? "You are out - watching your partner"
                        : mode == Mode.BotTurn ? g.Active.Name + " is thinking..."
                        : mode == Mode.PickTarget ? "Pick a target (tap elsewhere to cancel)"
                        : mode == Mode.PickPowerupTarget ? "Pick a fighter that already acted" : "";
            endTurnBtn.Enabled = myTurn; endTurnBtn.Modulate = myTurn ? Colors.White : new Color(1, 1, 1, 0.55f);
        }

        /// <summary>Colour-coded name tag that straddles the top edge of a board; gold outline when it is that player's turn.</summary>
        void Tag(Control holder, Player p, string label, Color col)
        {
            if (!multi) return;
            bool active = !g.Over && g.Active == p;
            float w = Mathf.Clamp(14 + label.Length * 7.2f, 44, 150);
            var pill = Ui.Panel(holder, Skin.Shade(col, 0.55f), active ? Skin.Gold : Skin.Ink, 8, active ? 2.5f : 2f, true, active ? Skin.A(Skin.Gold, 0.7f) : null);
            pill.TL(6, -9, w, 17);
            var l = Ui.Label(pill, label, 11, active ? Skin.TextGold : Colors.White, HorizontalAlignment.Center, true); l.Fill(0, 0, 0, 1);
            pill.ZIndex = 5;
        }

        void RenderBoard(Control holder, Player p)
        {
            Ui.Clear(holder);
            bool mineBoard = p == me, partner = !mineBoard && p.Team == me.Team;
            bool ally = mineBoard;                                   // "ally" styling = fighters you control
            var team = partner ? Skin.Ally : mineBoard ? Skin.Ally : Skin.Enemy;
            bool compact = multi && !mineBoard;
            float h = holder.Size.Y;
            for (int i = 0; i < Game.BoardSize; i++)
            {
                float x = i * 125f;
                if (i < p.Board.Count)
                {
                    var f = p.Board[i];
                    var v = BuildFighter(holder, f, mineBoard, h, compact, partner); v.TL(x, 0, 112, h);
                    fighterRects[f.Uid] = v;
                }
                else
                {
                    var slot = Ui.Panel(holder, new Color(0.05f, 0.07f, 0.16f, 0.55f), Skin.A(team, 0.5f), 14, 2.5f, false); slot.TL(x, 0, 112, h);
                    float plus = compact ? 30 : 42;
                    Ui.Label(slot, "+", (int)plus, new Color(1, 1, 1, 0.3f)).TL(0, h * 0.5f - (compact ? 26 : 34), 112, plus + 8);
                    Ui.Label(slot, mineBoard ? "Deploy here" : partner ? "Partner slot" : "Empty", 12, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, h * 0.5f + (compact ? 8 : 20), 112, 18);
                }
            }
            Tag(holder, p, mineBoard ? "YOU" : p.Name, team);
        }

        Control BuildFighter(Node parent, Fighter f, bool mine, float h, bool compact, bool partner)
        {
            bool isTarget = targetUids.Contains(f.Uid);
            var team = mine || partner ? Skin.Ally : Skin.Enemy;
            bool ready = mine && g.Active == me && !f.Acted && f.StunTurns <= 0 && mode == Mode.Idle;
            var outline = isTarget ? Skin.Gold : (ready ? Colors.White : team);
            var box = Ui.Panel(parent, Skin.PanelRaised, outline, 16, isTarget ? 5f : 3.5f, true, isTarget ? Skin.A(Skin.Gold, 0.8f) : null);
            box.Size = new Vector2(112, h);
            if (isTarget) Anim.Pulse(box, 0.04f, 5f);

            // vertical rhythm: compact rows put the HP bar on the art so the portrait keeps its height
            float artH = compact ? h - 42 : h - 68;
            var artFrame = Ui.Panel(box, Skin.RarityDark(f.Card.Rarity), null, 10, 0, false); artFrame.TL(5, 5, 102, artH);
            artFrame.ClipChildren = CanvasItem.ClipChildrenMode.AndDraw;
            var art = Ui.PlaceArt(artFrame, f.Card.Id, 102, artH, compact ? 0.12f : 0.2f);
            if (f.Acted && mine) art.Modulate = new Color(0.65f, 0.65f, 0.65f);

            float ry = 5 + artH + 1;
            Ui.Panel(box, Skin.RarityBase(f.Card.Rarity), null, 2, 0, false).TL(5, ry, 102, 4);
            var nm = Ui.Label(box, f.Name, compact ? 12 : 14, Colors.White); nm.TL(2, ry + 4, 108, compact ? 15 : 18); Ui.FitText(nm, 8);

            float frac = Mathf.Clamp(f.Hp / (float)f.MaxHp, 0f, 1f);
            Node hpParent = compact ? artFrame : box;
            float hpX = compact ? 4 : 6, hpW = compact ? 94 : 100, hpH = compact ? 13 : 15, hpY = compact ? artH - 17 : h - 38;
            var hpBg = Ui.Panel(hpParent, compact ? new Color(0.04f, 0.06f, 0.18f, 0.88f) : Skin.PanelDeep, null, 6, 0, false); hpBg.TL(hpX, hpY, hpW, hpH);
            if (frac > 0) Ui.Panel(hpBg, Skin.Red.Lerp(Skin.Hp, frac), null, 6, 0, false).TL(0, 0, Mathf.Max(8, hpW * frac), hpH);
            Ui.Label(hpBg, f.Hp + "/" + f.MaxHp, compact ? 9 : 10, Colors.White, HorizontalAlignment.Center).TL(0, 0, hpW, hpH - 1);

            float stY = compact ? h - 18 : h - 20; int sfs = compact ? 10 : 11;
            Ui.Label(box, "ATK " + f.Atk, sfs, Skin.Atk, HorizontalAlignment.Left, false).TL(8, stY, 50, 16);
            Ui.Label(box, "DEF " + f.Def, sfs, Skin.Def, HorizontalAlignment.Right, false).TL(54, stY, 50, 16);

            float sx = 4;
            if (f.Shield > 0) sx = Chip(artFrame, sx, "SH " + f.Shield, Skin.Vibes);
            if (f.StunTurns > 0) sx = Chip(artFrame, sx, "STUN", Skin.Gold);
            if (f.BurnTurns > 0) sx = Chip(artFrame, sx, "BURN", Skin.Atk);
            if (f.Taunt > 0) sx = Chip(artFrame, sx, "TAUNT", Skin.Red);
            if (f.Buffs.Count > 0) sx = Chip(artFrame, sx, "+ATK", Skin.Hp);
            if (mine && f.Acted && f.StunTurns <= 0) Ui.Label(artFrame, "done", 11, new Color(1, 1, 1, 0.8f), HorizontalAlignment.Right, false).TL(40, artH - 16, 58, 14);

            int uid = f.Uid;
            Ui.Tappable(box, () => OnFighterTap(uid, mine), false);
            return box;
        }

        static float Chip(Control p, float x, string text, Color col)
        {
            float w = 10 + text.Length * 6.2f;
            var c = Ui.Panel(p, new Color(0.04f, 0.05f, 0.14f, 0.9f), null, 4, 0, false); c.TL(x, 4, w, 14);
            Ui.Label(c, text, 9, col, HorizontalAlignment.Center, false).TL(0, 0, w, 14);
            return x + w + 2;
        }

        void RenderHand()
        {
            Ui.Clear(handRow); Ui.Clear(actionBar);
            int n = me.Hand.Count;
            if (selectedHand >= n) selectedHand = -1;
            float cw = n <= 4 ? 78f : n == 5 ? 72f : 68f, ch = cw * 1.28f;
            float step = n <= 1 ? 0 : Mathf.Min(cw + 8, (362f - cw) / (n - 1));
            float total = n == 0 ? 0 : cw + step * (n - 1), x0 = (362f - total) / 2f;
            for (int i = 0; i < n; i++)
            {
                var c = me.Hand[i];
                bool affordable = c.Cost <= me.Vibes && me.Board.Count < Game.BoardSize && g.Active == me;
                var cell = Ui.Node(handRow, "HandSlot"); cell.TL(x0 + i * step, i == selectedHand ? 0 : 4, cw, ch);
                if (i == selectedHand) Ui.Panel(cell, new Color(0, 0, 0, 0), Skin.Gold, 16, 3.5f, false, Skin.A(Skin.Gold, 0.85f)).TL(-4, -4, cw + 8, ch + 8);
                var v = CardView.Mini(cell, c, cw, -1, false, !affordable); v.TL(0, 0, cw, ch);
                int idx = i; Ui.Tappable(v, () => OnHandTap(idx), false);
            }
            if (selectedHand >= 0 && selectedHand < n)
            {
                var c = me.Hand[selectedHand];
                var dep = g.CanPlay(selectedHand) ? Ui.BtnPrimary(actionBar, $"Deploy {c.Name} ({c.Cost})", DeploySelected, 250, 32, 15)
                                                  : Ui.BtnDisabled(actionBar, WhyCantPlay(selectedHand), 250, 32, 13);
                dep.TL(0, 0, 250, 32);
                Ui.BtnBlue(actionBar, "Info", () => app.ShowCardDetail(c), 106, 32, 15).TL(256, 0, 106, 32);
            }
        }

        string WhyCantPlay(int idx)
        {
            var c = me.Hand[idx];
            if (g.Active != me) return "Wait for your turn";
            if (me.Board.Count >= Game.BoardSize) return "Board is full";
            if (c.Cost > me.Vibes) return $"Need {c.Cost} Vibes";
            return "Can't deploy";
        }

        void RenderPowerups()
        {
            Ui.Clear(powerRow);
            int n = me.Powerups.Count;
            for (int i = 0; i < 3; i++)
            {
                float cx = 27f + i * 54f;
                if (i >= n)
                {
                    Ui.Panel(powerRow, new Color(1, 1, 1, 0.07f), null, 23, 0, false).TL(cx - 23, 4, 46, 46);
                    continue;
                }
                var s = me.Powerups[i];
                bool ready = !s.Used && me.Hype >= s.Def.HypeCost;
                if (ready) { var halo = Ui.Panel(powerRow, new Color(1f, 0.75f, 0.2f, 0.35f), null, 30, 0, false); halo.TL(cx - 30, -2, 60, 60); Anim.Pulse(halo, 0.08f, 4f); }
                var edge = Ui.Panel(powerRow, s.Used ? Skin.PanelDeep : ready ? Skin.Hype : Skin.Disabled, Skin.Ink, 24, 3f, true); edge.TL(cx - 24, 2, 48, 48);
                var pic = Ui.Icon(edge, "pu_" + s.Def.Id, 36); pic.TL(6, 6, 36, 36);
                if (s.Used) pic.Modulate = new Color(1, 1, 1, 0.25f); else if (!ready) pic.Modulate = new Color(1, 1, 1, 0.6f);
                var capBox = Ui.Panel(powerRow, Skin.PanelDeep, Skin.Ink, 7, 2f, false); capBox.TL(cx - 18, 40, 36, 15);
                Ui.Label(capBox, s.Used ? "USED" : s.Def.HypeCost.ToString(), 10, s.Used ? Skin.TextSecondary : Skin.Hype, HorizontalAlignment.Center, false).TL(0, 0, 36, 14);
                int slot = i; Ui.Tappable(edge, () => OnPowerupTap(slot));
            }
        }

        // ------------------------------------------------------------------ input
        bool MyInput(bool toast = true)
        {
            if (g.Over || mode == Mode.BotTurn || mode == Mode.Over || g.Active != me)
            {
                if (toast && mode != Mode.Over) app.Toast("Wait for your turn");
                return false;
            }
            return true;
        }

        void OnHandTap(int idx)
        {
            if (!MyInput(false)) { app.ShowCardDetail(me.Hand[idx]); return; }
            CancelPick(); selectedHand = selectedHand == idx ? -1 : idx; Refresh();
        }

        void DeploySelected()
        {
            if (!MyInput()) return;
            try { DoPlay(selectedHand); selectedHand = -1; } catch (GameError e) { app.Toast(e.Message); return; }
            Refresh();
        }

        void OnFighterTap(int uid, bool ally)
        {
            if (g.Over || mode == Mode.BotTurn || mode == Mode.Over) { var fd = g.Find(uid); if (fd != null) app.ShowCardDetail(fd.Card); return; }
            var f = g.Find(uid); if (f == null) return;
            if ((mode == Mode.PickTarget || mode == Mode.PickPowerupTarget) && targetUids.Contains(uid))
            {
                try { if (mode == Mode.PickTarget) DoMove(pendingFighter.Uid, pendingMove, uid); else DoPower(pendingPower, uid); }
                catch (GameError e) { app.Toast(e.Message); }
                CancelPick(); Refresh(); return;
            }
            if (mode != Mode.Idle) { CancelPick(); Refresh(); return; }
            if (ally && g.Active == me)
            {
                if (f.Acted) { app.Toast(f.StunTurns > 0 ? f.Name + " is stunned" : f.Name + " already acted"); return; }
                OpenMoveSheet(f);
            }
            else app.ShowCardDetail(f.Card);
        }

        void OnPowerupTap(int slot)
        {
            if (!MyInput()) return;
            var s = me.Powerups[slot];
            if (s.Used) { app.Toast(s.Def.Name + " already used this battle"); return; }
            if (me.Hype < s.Def.HypeCost) { app.Toast($"{s.Def.Name}: need {s.Def.HypeCost} Hype (you have {me.Hype})"); return; }
            CancelPick();
            if (s.Def.NeedsAllyTarget)
            {
                var ok = me.Board.Where(f => f.Acted && f.StunTurns <= 0).ToList();
                if (ok.Count == 0) { app.Toast("No fighter has acted yet"); return; }
                mode = Mode.PickPowerupTarget; pendingPower = slot; targetUids = new HashSet<int>(ok.Select(f => f.Uid)); Refresh(); return;
            }
            try { DoPower(slot, null); } catch (GameError e) { app.Toast(e.Message); }
            Refresh();
        }

        void CancelPick()
        {
            mode = g != null && g.Over ? Mode.Over : (mode == Mode.BotTurn ? Mode.BotTurn : Mode.Idle);
            targetUids.Clear(); pendingFighter = null; pendingMove = -1; pendingPower = -1;
            Ui.Clear(sheetHolder);
        }

        void OpenMoveSheet(Fighter f)
        {
            Ui.Clear(sheetHolder); selectedHand = -1;
            var scrim = Ui.Rect(sheetHolder, new Color(0, 0, 0, 0.55f)); scrim.Fill(); scrim.MouseFilter = Control.MouseFilterEnum.Stop;
            Ui.Tappable(scrim, () => { Ui.Clear(sheetHolder); Refresh(); }, false);

            float h = 70 + f.Card.Moves.Length * 66 + 8;
            var sheet = Ui.Panel(sheetHolder, Skin.Panel, Skin.Gold, 22, 3f, true); sheet.BC(0, bottom + 4, 374, h);
            sheet.MouseFilter = Control.MouseFilterEnum.Stop;
            Ui.Label(sheet, f.Name, 22, Colors.White, HorizontalAlignment.Left).TL(14, 6, 230, 34);
            Ui.BtnBlue(sheet, "Info", () => app.ShowCardDetail(f.Card), 70, 32, 14).TL(290, 8, 70, 32);
            Ui.Label(sheet, $"ATK {f.Atk}   DEF {f.Def}   Vibes {me.Vibes}", 13, Skin.TextSecondary, HorizontalAlignment.Left, false).TL(14, 38, 300, 20);
            if (f.Card.HasPassive) Ui.Label(sheet, "Passive: " + f.Card.PassiveName, 12, Skin.TextGold, HorizontalAlignment.Right, false).TL(150, 38, 210, 20);
            for (int i = 0; i < f.Card.Moves.Length; i++)
            {
                var m = f.Card.Moves[i];
                bool can = g.CanUse(f, i); int idx = i;
                var row = Ui.Panel(sheet, can ? Skin.Blue : Skin.Disabled, can ? Skin.BlueEdge : Skin.DisabledEdge, 14, 3f, false); row.TL(8, 62 + i * 66, 358, 60);
                Ui.Label(row, m.Name, 17, Colors.White, HorizontalAlignment.Left).TL(10, 3, 200, 24);
                string tag = m.Cost > 0 ? $"{m.Cost} Vibes" : "Free"; int cd = f.Cooldown(i);
                string right = cd > 0 ? $"CD {cd}" : (m.Cooldown > 0 ? $"{tag} · CD {m.Cooldown}" : tag);
                Ui.Label(row, right, 12, can ? Skin.TextGold : new Color(1, 1, 1, 0.55f), HorizontalAlignment.Right, false).TL(190, 4, 158, 20);
                Ui.Paragraph(row, m.Description, 12, new Color(1, 1, 1, can ? 0.92f : 0.5f)).TL(10, 28, 338, 28);
                if (can) Ui.Tappable(row, () => ChooseMove(f, idx));
                else { string why = cd > 0 ? m.Name + " is recharging" : me.Vibes < m.Cost ? $"Need {m.Cost} Vibes" : "Can't use that now"; Ui.Tappable(row, () => app.Toast(why), false); }
            }
            Anim.PopIn(sheet, 0f, 0.2f);
        }

        void ChooseMove(Fighter f, int idx)
        {
            Ui.Clear(sheetHolder);
            var m = f.Card.Moves[idx];
            if (!m.NeedsChoice) { try { DoMove(f.Uid, idx, null); } catch (GameError e) { app.Toast(e.Message); } Refresh(); return; }
            var legal = g.ValidTargets(me.Pid, m.ChoiceKind);
            if (legal.Count == 0) { app.Toast("No valid targets"); return; }
            if (legal.Count == 1) { try { DoMove(f.Uid, idx, legal[0].Uid); } catch (GameError e) { app.Toast(e.Message); } Refresh(); return; }
            mode = Mode.PickTarget; pendingFighter = f; pendingMove = idx; targetUids = new HashSet<int>(legal.Select(x => x.Uid)); Refresh();
        }

        void EndTurn()
        {
            if (!MyInput()) return;
            CancelPick(); selectedHand = -1;
            try { DoEnd(); } catch (GameError e) { app.Toast(e.Message); return; }
            Refresh();
            if (!g.Over && online == null) BotTurn();
        }

        async void BotTurn()
        {
            if (botRunning) return;
            botRunning = true; mode = Mode.BotTurn; Refresh();
            while (!g.Over && g.Active.Pid != me.Pid)
            {
                await app.Wait(0.6f); if (!IsInstanceValid(this)) return;
                foreach (var step in Ai.TurnSteps(g))
                {
                    Refresh();
                    await app.Wait(0.85f); if (!IsInstanceValid(this)) return;
                }
                Refresh();
                if (mode == Mode.Over) break;
            }
            botRunning = false;
            if (!g.Over && mode != Mode.Over) { mode = Mode.Idle; Refresh(); }
        }

        // ------------------------------------------------------------------ feedback
        async void ProcessEvents()
        {
            if (!IsInstanceValid(this) || g == null) return;
            var events = g.Events.ToList(); g.Events.Clear();
            if (events.Count == 0) return;
            var rects = new Dictionary<int, Control>(fighterRects); var old = new Dictionary<int, Rect2>(ghosts);
            Rect2? Where(int uid)
            {
                if (rects.TryGetValue(uid, out var c) && IsInstanceValid(c)) return c.GetGlobalRect();
                return old.TryGetValue(uid, out var r) ? r : null;
            }
            foreach (var e in events)
            {
                if (!IsInstanceValid(this)) return;
                switch (e.Kind)
                {
                    case EventKind.Powerup:
                        Fx.Banner(e.Label.ToUpperInvariant() + "!", Skin.Hype, size: 34); Fx.FlashScreen(new Color(1f, 0.6f, 0.15f, 0.30f), 0.5f);
                        Fx.Ring(new Vector2(Skin.W / 2, app.CanvasHeight * 0.5f), Skin.Hype, 30, 320, 0.6f, 7); Fx.ScreenShake(4, 0.25f);
                        AudioHub.Play("pack_burst"); await app.Wait(0.35f); break;
                    case EventKind.Move:
                        {
                            if (!rects.TryGetValue(e.Uid, out var atk) || !IsInstanceValid(atk)) break;
                            Vector2 to = e.Amount >= 0 && Where(e.Amount) is Rect2 tr ? tr.GetCenter() : EnemyZoneCenter(atk);
                            Fx.Lunge(atk, to);
                            var mv = e.Label; if (!string.IsNullOrEmpty(mv)) Float(atk, mv, Colors.White, 15, -52);
                            await app.Wait(0.16f); break;
                        }
                    case EventKind.Damage:
                        {
                            if (Where(e.Uid) is not Rect2 r) break;
                            if (e.Amount > 0)
                            {
                                float power = Mathf.Clamp(e.Amount / 16f, 0f, 1f);
                                Fx.Impact(r, power > 0.6f ? Skin.Hype : Skin.Red, power);
                                Float(rects.GetValueOrDefault(e.Uid), "-" + e.Amount, power > 0.6f ? Skin.Hype : Skin.Red, 30 + (int)(power * 14));
                                if (rects.TryGetValue(e.Uid, out var rt) && IsInstanceValid(rt)) Shake(rt);
                                if (power > 0.55f) Fx.ScreenShake(3 + power * 5, 0.28f);
                                AudioHub.Play(e.Amount >= 12 ? "hit_big" : "hit");
                            }
                            else { Float(rects.GetValueOrDefault(e.Uid), "BLOCKED", Skin.Def, 20); Fx.Ring(r.GetCenter(), Skin.Def, 20, 80, 0.3f); }
                            await app.Wait(0.06f); break;
                        }
                    case EventKind.Heal:
                        if (e.Amount > 0 && Where(e.Uid) is Rect2 hr)
                        { Fx.Sparkles(hr, Skin.Hp, 12); Fx.Ring(hr.GetCenter(), Skin.Hp, 20, 90, 0.5f); Float(rects.GetValueOrDefault(e.Uid), "+" + e.Amount, Skin.Hp, 30); AudioHub.Play("heal"); }
                        break;
                    case EventKind.Shield:
                        if (Where(e.Uid) is Rect2 sr)
                        { Fx.Ring(sr.GetCenter(), Skin.Vibes, 24, 110, 0.5f, 6); Fx.Sparkles(sr, Skin.Vibes, 8); Fx.Flash(sr, new Color(0.3f, 0.9f, 1f, 0.3f), 0.35f); Float(rects.GetValueOrDefault(e.Uid), "+" + e.Amount + " SH", Skin.Vibes, 26); AudioHub.Play("shield"); }
                        break;
                    case EventKind.Deploy:
                        if (rects.TryGetValue(e.Uid, out var dp) && IsInstanceValid(dp))
                        {
                            Fx.Drop(dp); var c = dp.GetGlobalRect().GetCenter() + new Vector2(0, dp.Size.Y * 0.3f);
                            Fx.Burst(c, new Color(1f, 0.9f, 0.6f), 10, 70, 8, 0.45f); Fx.Ring(c, Skin.Gold, 14, 100, 0.4f, 4);
                            AudioHub.Play("deploy");
                        }
                        break;
                    case EventKind.KnockOut:
                        if (Where(e.Uid) is Rect2 kr)
                        {
                            var c = kr.GetCenter();
                            Fx.Flash(kr, new Color(1, 0.3f, 0.2f, 0.5f), 0.4f); Fx.Burst(c, Skin.Red, 26, 160, 11, 0.8f); Fx.Burst(c, Skin.Gold, 12, 110, 8, 0.7f);
                            Fx.Ring(c, Skin.Red, 20, 160, 0.6f, 6); Fx.ScreenShake(7, 0.35f);
                            var k = Ui.Label(app.Overlay, "K.O.!", 40, Skin.Red); k.TL(c.X - 80, c.Y - 28, 160, 56); k.PivotOffset = new Vector2(80, 28); Rise(k);
                            AudioHub.Play("ko"); await app.Wait(0.12f);
                        }
                        break;
                }
            }
        }

        static void Shake(Control c)
        {
            var o = c.Position; var tw = c.CreateTween();
            for (int i = 0; i < 4; i++) tw.TweenProperty(c, "position:x", o.X + (i % 2 == 0 ? 6 : -6), 0.04f);
            tw.TweenProperty(c, "position:x", o.X, 0.04f);
        }

        void Float(Control target, string text, Color col, int size = 30, float dy = 0f)
        {
            if (target == null || !IsInstanceValid(target)) return;
            var center = target.GetGlobalRect().GetCenter();
            var l = Ui.Label(app.Overlay, text, size, col); l.TL(center.X - 70, center.Y - 22 + dy, 140, 44); l.PivotOffset = new Vector2(70, 22);
            Rise(l);
        }
        Vector2 EnemyZoneCenter(Control attacker)
        {
            bool mine = me.Board.Any(f => fighterRects.TryGetValue(f.Uid, out var r) && r == attacker);
            var rows = (mine ? others : new List<Player> { me }).Where(p => boardHolders.ContainsKey(p.Pid)).ToList();
            return rows.Count > 0 ? boardHolders[rows[0].Pid].GetGlobalRect().GetCenter() : attacker.GetGlobalRect().GetCenter();
        }
        void FloatCenter(string text, Color col, int size)
        {
            var l = Ui.Label(app.Overlay, text, size, col); l.Center(360, 60, 0, 40); Rise(l);
        }
        static void Rise(Label l)
        {
            var tw = l.CreateTween().SetParallel();
            tw.TweenProperty(l, "position:y", l.Position.Y - 60, 1.1f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tw.TweenProperty(l, "modulate:a", 0f, 1.1f).SetDelay(0.3);
            l.Scale = new Vector2(0.6f, 0.6f);
            tw.TweenProperty(l, "scale", Vector2.One * 1.15f, 0.25f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tw.Chain().TweenCallback(Callable.From(l.QueueFree));
        }

        // ------------------------------------------------------------------ result
        async void ShowResult()
        {
            await app.Wait(1.0f); if (!IsInstanceValid(this)) return;
            bool win = Won; AudioHub.Music(null); AudioHub.Play(win ? "victory" : "defeat"); if (win) Fx.Confetti(80);
            if (chapter != null && win) { Dialogue.Play(app, chapter.Outro, chapter.Place, () => { if (IsInstanceValid(this)) StoryResult(true); }); return; }
            if (chapter != null) { StoryResult(false); return; }

            int naira = win ? Jara.WinReward : Jara.LossReward, trophies = win ? 25 : -10;
            bool noPay = false;
            if (online != null) { naira = (int?)onlineOver?["naira"] ?? 0; trophies = (int?)onlineOver?["trophies"] ?? 0; rewarded = true; noPay = naira == 0 && trophies == 0; }
            else if (app.Online.LoggedIn) { naira = 0; trophies = 0; rewarded = true; noPay = true; }   // practice battles never touch a server profile
            if (!rewarded)
            {
                rewarded = true; var s = app.Save;
                s.naira += naira; s.trophies = Math.Max(0, s.trophies + trophies);
                if (win) s.wins++; else s.losses++;
                s.Write();
            }
            var scrim = Ui.Rect(app.Overlay, new Color(0, 0, 0, 0.8f)); scrim.Fill(); scrim.MouseFilter = Control.MouseFilterEnum.Stop;
            var box = Ui.Panel(scrim, Skin.Panel, win ? Skin.Gold : Skin.Red, 24, 4f, true, win ? Skin.A(Skin.Gold, 0.5f) : null); box.Center(330, 350, 0, 10);
            Ui.Label(box, win ? "VICTORY!" : "DEFEAT", 48, win ? Skin.TextGold : Skin.Red).TL(0, 18, 330, 64);
            Ui.Label(box, win ? "You beat " + foe.Name : foe.Name + " wins this one", 17, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, 84, 330, 24);
            if (noPay) Ui.Paragraph(box, "Practice match: no rewards. Rated matches against real players pay Jara and trophies.", 14, Skin.TextSecondary, HorizontalAlignment.Center).TL(24, 118, 282, 70);
            else
            {
                var nb = Ui.Panel(box, Skin.PanelDeep, Skin.Ink, 16, 2.5f, false); nb.TL(75, 118, 180, 40);
                Ui.Icon(nb, "cur_jara", 36).TL(4, 2, 36, 36);
                Ui.Label(nb, "+" + naira, 24, Skin.Naira).TL(40, 0, 136, 38);
                Ui.Label(box, (trophies >= 0 ? "+" : "") + trophies + " trophies", 20, Colors.White).TL(0, 164, 330, 28);
            }
            Ui.BtnPrimary(box, online != null ? "Play again" : "Rematch", () => { if (online != null) app.Go(new OnlinePage()); else app.Go(new BattlePage()); }, 280, 54, 24).TL(25, 208, 280, 54);
            Ui.BtnBlue(box, "Home", () => app.Go(new HomePage()), 135, 44, 18).TL(25, 276, 135, 44);
            Ui.BtnGold(box, "Lab", () => app.Go(new PowerupPage()), 135, 44, 18).TL(170, 276, 135, 44);
            Anim.PopIn(box, 0f, 0.3f);
        }

        /// <summary>Story result: first clears pay out cards, Jara and gems; defeat offers a retry.</summary>
        void StoryResult(bool win)
        {
            var save = app.Save; SaveData.StoryReward rw = null;
            int trophies = win ? 25 : -10;
            if (!rewarded)
            {
                rewarded = true;
                save.trophies = Math.Max(0, save.trophies + trophies);
                if (win) { save.wins++; rw = save.ClaimStory(chapter); } else save.losses++;
                save.Write();
            }
            else if (win) rw = new SaveData.StoryReward { first = false, naira = Jara.ReplayReward };
            var next = Story.Chapters.FirstOrDefault(c => c.Id == chapter.Id + 1);
            bool finale = win && next == null;

            var scrim = Ui.Rect(app.Overlay, new Color(0, 0, 0, 0.82f)); scrim.Fill(); scrim.MouseFilter = Control.MouseFilterEnum.Stop;
            var accent = win ? Skin.Gold : Skin.Red;
            int cardCount = rw?.cards.Count ?? 0;
            float w = 340f, h = win ? 330 + (cardCount > 0 ? 112 : 0) : 300;
            var box = Ui.Panel(scrim, Skin.Panel, accent, 24, 4f, true, Skin.A(accent, 0.45f)); box.Center(w, h, 0, 0);
            Ui.Label(box, win ? (finale ? "STORY COMPLETE!" : "CHAPTER CLEARED!") : "DEFEAT", win ? 34 : 48, win ? Skin.TextGold : Skin.Red).TL(0, 14, w, 52);
            Ui.Label(box, win ? chapter.Title : chapter.Title + " is not over yet", 16, Skin.TextSecondary, HorizontalAlignment.Center, false, true).TL(0, 66, w, 22);

            float y = 96;
            if (win && rw != null)
            {
                var chips = new List<(string icon, string text)> { ("cur_jara", "+" + rw.naira) };
                if (rw.gems > 0) chips.Add(("cur_gem", "+" + rw.gems));
                float cw = 96f, x0 = (w - chips.Count * cw - (chips.Count - 1) * 8) / 2f;
                for (int i = 0; i < chips.Count; i++)
                {
                    var p = Ui.Panel(box, Skin.PanelDeep, Skin.Ink, 18, 2.5f, false); p.TL(x0 + i * (cw + 8), y, cw, 40);
                    Ui.Icon(p, chips[i].icon, 36).TL(3, 2, 36, 36);
                    Ui.Label(p, chips[i].text, 22, Skin.TextGold).TL(40, 0, cw - 42, 38);
                }
                y += 50;
                if (cardCount > 0)
                {
                    Ui.Label(box, rw.cards.Count > 1 ? "NEW CARDS UNLOCKED" : "NEW CARD UNLOCKED", 13, Skin.Green).TL(0, y, w, 18); y += 20;
                    float mw = 66f, gap = 10f, cx = (w - cardCount * mw - (cardCount - 1) * gap) / 2f;
                    for (int i = 0; i < cardCount; i++)
                    {
                        var m = CardView.Mini(box, Roster.Get(rw.cards[i]), mw, -1, false, false); m.TL(cx + i * (mw + gap), y, mw, mw * 1.28f);
                        Anim.PopIn(m, 0.25f + i * 0.2f, 0.35f);
                    }
                    y += mw * 1.28f + 8;
                }
                else if (!rw.first) { Ui.Label(box, "Replay reward", 13, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, y, w, 18); y += 22; }
                Ui.Label(box, "+" + trophies + " trophies", 17, Colors.White).TL(0, y, w, 24); y += 34;
            }
            else
            {
                Ui.Paragraph(box, "Try a different deck, upgrade your powerups in the Lab, or save your Hype for the right moment.", 14, Colors.White, HorizontalAlignment.Center).TL(24, y, w - 48, 68);
                Ui.Label(box, trophies + " trophies", 17, Colors.White).TL(0, y + 74, w, 24); y += 108;
            }

            if (win)
            {
                if (next != null) Ui.BtnGold(box, "NEXT CHAPTER", () => { StoryPage.PendingBrief = next.Id; app.Go(new StoryPage()); }, w - 40, 54, 24).TL(20, y, w - 40, 54);
                else Ui.BtnGold(box, "Story map", () => app.Go(new StoryPage()), w - 40, 54, 24).TL(20, y, w - 40, 54);
                Ui.BtnBlue(box, "Cards", () => app.Go(new DeckPage()), 150, 42, 17).TL(20, y + 62, 150, 42);
                if (next != null) Ui.BtnBlue(box, "Map", () => app.Go(new StoryPage()), 150, 42, 17).TL(w - 20 - 150, y + 62, 150, 42);
                else Ui.BtnBlue(box, "Home", () => app.Go(new HomePage()), 150, 42, 17).TL(w - 20 - 150, y + 62, 150, 42);
            }
            else
            {
                Ui.BtnPrimary(box, "RETRY", () => app.Go(new BattlePage(chapter)), w - 40, 54, 26).TL(20, y, w - 40, 54);
                Ui.BtnBlue(box, "Cards", () => app.Go(new DeckPage()), 150, 42, 17).TL(20, y + 62, 150, 42);
                Ui.BtnBlue(box, "Map", () => app.Go(new StoryPage()), 150, 42, 17).TL(w - 20 - 150, y + 62, 150, 42);
            }
            box.Center(w, y + 62 + 42 + 20, 0, 0);   // fit the panel to its content
            Anim.PopIn(box, 0f, 0.3f);
        }

        // ------------------------------------------------------------------ demo helpers (visual tests)
        public async void DemoPlay()
        {
            await app.Wait(0.4f); if (!IsInstanceValid(this)) return;
            // deploy up to two cards (demo cheat: plenty of Vibes), then show the board
            me.Vibes = 8;
            for (int k = 0; k < 2; k++)
                for (int i = 0; i < me.Hand.Count; i++)
                    if (g.CanPlay(i)) { g.PlayCard(i); break; }
            Refresh();
            await app.Wait(0.3f); if (!IsInstanceValid(this)) return;
        }
        /// <summary>Test hook: force the game to end (win or lose) by eliminating a side, to preview the result screens.</summary>
        public void DemoFinish(bool win)
        {
            var losers = g.Players.Where(p => (p.Team == me.Team) != win).ToList();
            foreach (var p in losers) { p.Board.Clear(); p.Hand.Clear(); p.Deck.Clear(); }
            try { g.EndTurn(); } catch (GameError) { }
            Refresh();
        }
        /// <summary>Test hook: plays this seat with the built-in bot logic (online or offline) so a whole game can run unattended.</summary>
        public async void DemoAuto()
        {
            while (IsInstanceValid(this))
            {
                await app.Wait(0.7f);
                if (g == null || g.Over || mode == Mode.Over || g.Active != me) continue;
                var a = Ai.Next(g);
                try
                {
                    switch (a.Kind)
                    {
                        case ActionKind.Play: DoPlay(a.Index); break;
                        case ActionKind.Move: DoMove(a.FighterUid, a.MoveIdx, a.TargetUid); break;
                        case ActionKind.Powerup: DoPower(a.Index, a.TargetUid); break;
                        default: DoEnd(); break;
                    }
                }
                catch (GameError) { try { DoEnd(); } catch (GameError) { } }
                if (online == null) Refresh();
            }
        }
        public void DemoOpenSheet() { if (me.Board.Count > 0) OpenMoveSheet(me.Board[0]); }
        public void DemoSelectHand() { selectedHand = 0; Refresh(); }
        public async void DemoBotRound()
        {
            await app.Wait(0.3f); DemoPlay(); await app.Wait(0.5f); EndTurn();
        }
    }
}
