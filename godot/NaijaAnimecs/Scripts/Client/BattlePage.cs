using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>Portrait 1v1 battle vs a bot: boards, hand, Hype meter, powerups, move sheet, result screen.</summary>
    public partial class BattlePage : Page
    {
        enum Mode { Idle, PickTarget, PickPowerupTarget, BotTurn, Over }
        static readonly string[] FoeNames = { "Chief Agbero", "Mama Ngozi", "Oga Senator", "Zara.exe", "Baba Fuji", "Danfo Don" };

        Game g; Player me, foe;
        Control enemyBoard, allyBoard, handRow, powerRow, sheetHolder, actionBar;
        Label logText, roundText, vibesText, hypeValue, banner;
        Panel hypeFill; Ui.GameButton endTurnBtn;
        float top, bottom;
        Mode mode = Mode.Idle;
        Fighter pendingFighter; int pendingMove = -1, pendingPower = -1;
        HashSet<int> targetUids = new();
        int selectedHand = -1; bool rewarded; int logShown;
        readonly Dictionary<int, Control> fighterRects = new();
        const float HypeTrack = 240f;

        public override void Build(float t, float b)
        {
            top = t; bottom = b;
            var save = app.Save;
            var err = Decks.Validate(save.DeckCards(), save.Owned());
            if (err != null) { BuildBlocked(err); return; }

            var rng = new Random();
            string foeName = FoeNames[rng.Next(FoeNames.Length)];
            var foePower = Powerups.All.OrderBy(_ => rng.Next()).Take(2).Select(d => new PowerupSlot(d, 1 + rng.Next(2))).ToList();
            g = Game.NewDuel(save.playerName, foeName, save.DeckCards(), Decks.BuildRandom(rng), save.BattleSlots(), foePower);
            me = g.Players[0]; foe = g.Players[1];
            BuildLayout();
            Refresh();
        }

        void BuildBlocked(string err)
        {
            Ui.PageBackground(this);
            var box = Ui.Panel(this, Skin.Panel, Skin.Gold, 20, 3f, true); box.Center(330, 240, 0, 10);
            Ui.Label(box, "Deck not ready", 26, Skin.TextGold).TL(0, 14, 330, 34);
            Ui.Paragraph(box, err, 16, Colors.White, HorizontalAlignment.Center).TL(18, 58, 294, 60);
            Ui.BtnGold(box, "Open Cards", () => app.Go(new DeckPage()), 250, 52, 20).TL(40, 130, 250, 52);
            Ui.BtnBlue(box, "Home", () => app.Go(new HomePage()), 120, 40, 16).TL(105, 190, 120, 40);
        }

        // ------------------------------------------------------------------ layout
        void BuildLayout()
        {
            Ui.PageBackground(this);
            var foeGlow = Ui.Gradient(this, new Color(0.85f, 0.12f, 0.25f, 0.34f), new Color(0.85f, 0.12f, 0.25f, 0f)); foeGlow.TL(0, 0, 390, 300);
            var allyGlow = Ui.Gradient(this, new Color(0.05f, 0.6f, 0.45f, 0f), new Color(0.05f, 0.6f, 0.45f, 0.32f)); allyGlow.SetAnchorsPreset(Control.LayoutPreset.BottomWide); allyGlow.OffsetTop = -360; allyGlow.OffsetBottom = 0;

            float H = app.CanvasHeight;
            // fixed blocks: top 36 | foe board 150 | log 26 | hype 34 | powerups 78 | ally board 150 | hand 112 | bottom bar 60
            float fixedH = 36 + 150 + 26 + 34 + 78 + 150 + 36 + 90 + 76;
            float spare = Mathf.Max(0, H - top - bottom - fixedH - 8);
            float gap = Mathf.Clamp(spare / 7f, 4f, 30f);

            float y = top;
            var fb = Ui.Panel(this, Skin.PanelDeep, Skin.Enemy, 17, 2.5f, true); fb.TL(14, y, 200, 36);
            Ui.Label(fb, foe.Name, 17, Colors.White).Fill();
            var rb = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 17, 2.5f, true); rb.TL(266, y, 110, 36);
            roundText = Ui.Label(rb, "Round 1", 16, Skin.TextGold); roundText.Fill();
            Ui.Btn(this, "X", Skin.PanelRaised, Skin.Hex("#24357A"), () => app.Go(new HomePage()), 36, 36, 16).TL(222, y, 36, 36);

            y += 36 + gap;
            enemyBoard = Ui.Node(this, "EnemyBoard"); enemyBoard.TL(14, y, 362, 150); y += 150 + gap;
            var logBox = Ui.Panel(this, new Color(0.06f, 0.08f, 0.2f, 0.9f), null, 12, 0, false); logBox.TL(14, y, 362, 26);
            logText = Ui.Label(logBox, "", 13, Skin.TextSecondary, HorizontalAlignment.Center, false, true); logText.TL(8, 0, 346, 26);
            y += 26 + gap;

            var hm = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 17, 2.5f, true); hm.TL(14, y, 362, 34);
            Ui.Icon(hm, "cur_hype", 26).TL(6, 4, 26, 26);
            Ui.Label(hm, "HYPE", 15, Skin.Hype, HorizontalAlignment.Left).TL(36, 0, 50, 32);
            var track = Ui.Panel(hm, Skin.Shade(Skin.Hype, 0.30f), null, 8, 0, false); track.TL(86, 9, HypeTrack - 30, 16);
            hypeFill = Ui.Panel(track, Skin.Hype, null, 8, 0, false); hypeFill.TL(0, 0, 0, 16);
            hypeValue = Ui.Label(hm, "0", 18, Colors.White, HorizontalAlignment.Right); hypeValue.TL(300, 0, 52, 32);
            y += 34 + gap;

            powerRow = Ui.Node(this, "Powerups"); powerRow.TL(14, y, 362, 78); y += 78 + gap;
            allyBoard = Ui.Node(this, "AllyBoard"); allyBoard.TL(14, y, 362, 150); y += 150 + gap;
            const float handH = 90f;
            float handY = H - bottom - 76f - handH;
            actionBar = Ui.Node(this, "HandActions"); actionBar.TL(14, handY - 38, 362, 32);
            handRow = Ui.Node(this, "Hand"); handRow.TL(14, handY, 362, handH);

            var vb = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 20, 2.5f, true); vb.BC(-107, bottom + 12, 150, 44);
            Ui.Icon(vb, "cur_bolt", 34).TL(5, 4, 34, 34);
            vibesText = Ui.Label(vb, "1/1", 22, Colors.White, HorizontalAlignment.Left); vibesText.TL(46, 0, 98, 40);
            endTurnBtn = Ui.BtnGold(this, "End Turn", EndTurn, 190, 52, 22); endTurnBtn.BC(87, bottom + 8, 190, 52);

            banner = Ui.Label(this, "", 18, Skin.TextGold); banner.BC(0, bottom + 66, 360, 28);
            sheetHolder = Ui.Node(this, "SheetHolder"); sheetHolder.Fill();
        }

        // ------------------------------------------------------------------ refresh
        void Refresh()
        {
            if (g == null || !IsInstanceValid(this)) return;
            fighterRects.Clear();
            RenderBoard(enemyBoard, foe, false);
            RenderBoard(allyBoard, me, true);
            RenderHand(); RenderPowerups(); RenderStatus();
            if (g.Over && mode != Mode.Over) { mode = Mode.Over; ShowResult(); }
            // events need on-screen rects, so wait one frame for layout
            CallDeferred(nameof(ProcessEvents));
        }

        void RenderStatus()
        {
            int round = (g.TurnNo - 1) / g.Players.Count + 1;
            roundText.Text = "Round " + round;
            vibesText.Text = me.Vibes + "/" + me.MaxVibes;
            hypeValue.Text = me.Hype.ToString();
            float w = HypeTrack - 30;
            var tw = hypeFill.CreateTween(); tw.TweenProperty(hypeFill, "size:x", w * me.Hype / Game.MaxHype, 0.25f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            if (g.Log.Count > logShown || logText.Text == "") { logText.Text = g.Log.Count > 0 ? g.Log[g.Log.Count - 1].Trim() : ""; logShown = g.Log.Count; }
            bool myTurn = g.Active == me && !g.Over && mode != Mode.BotTurn;
            banner.Text = mode == Mode.BotTurn ? foe.Name + " is thinking..."
                        : mode == Mode.PickTarget ? "Pick a target (tap elsewhere to cancel)"
                        : mode == Mode.PickPowerupTarget ? "Pick a fighter that already acted" : "";
            endTurnBtn.Enabled = myTurn; endTurnBtn.Modulate = myTurn ? Colors.White : new Color(1, 1, 1, 0.55f);
        }

        void RenderBoard(Control holder, Player p, bool ally)
        {
            Ui.Clear(holder);
            var team = ally ? Skin.Ally : Skin.Enemy;
            for (int i = 0; i < Game.BoardSize; i++)
            {
                float x = i * 125f;
                if (i < p.Board.Count)
                {
                    var f = p.Board[i];
                    var v = BuildFighter(holder, f, ally); v.TL(x, 0, 112, 150);
                    fighterRects[f.Uid] = v;
                }
                else
                {
                    var slot = Ui.Panel(holder, new Color(0.05f, 0.07f, 0.16f, 0.55f), Skin.A(team, 0.5f), 14, 2.5f, false); slot.TL(x, 0, 112, 150);
                    Ui.Label(slot, "+", 42, new Color(1, 1, 1, 0.3f)).TL(0, 38, 112, 50);
                    Ui.Label(slot, ally ? "Deploy here" : "Empty", 12, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, 92, 112, 18);
                }
            }
        }

        Control BuildFighter(Node parent, Fighter f, bool ally)
        {
            bool isTarget = targetUids.Contains(f.Uid);
            var team = ally ? Skin.Ally : Skin.Enemy;
            bool ready = ally && g.Active == me && !f.Acted && f.StunTurns <= 0 && mode == Mode.Idle;
            var outline = isTarget ? Skin.Gold : (ready ? Colors.White : team);
            var box = Ui.Panel(parent, Skin.PanelRaised, outline, 16, isTarget ? 5f : 3.5f, true, isTarget ? Skin.A(Skin.Gold, 0.8f) : null);
            box.Size = new Vector2(112, 150);
            if (isTarget) Anim.Pulse(box, 0.04f, 5f);

            var artFrame = Ui.Panel(box, Skin.RarityDark(f.Card.Rarity), null, 10, 0, false); artFrame.TL(5, 5, 102, 82);
            artFrame.ClipChildren = CanvasItem.ClipChildrenMode.AndDraw;
            var art = new TextureRect
            {
                Texture = Ui.Portrait(f.Card.Id), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
            };
            artFrame.AddChild(art); art.Fill();
            if (f.Acted && ally) art.Modulate = new Color(0.65f, 0.65f, 0.65f);

            Ui.Panel(box, Skin.RarityBase(f.Card.Rarity), null, 2, 0, false).TL(5, 88, 102, 4);
            var nm = Ui.Label(box, f.Name, 14, Colors.White); nm.TL(2, 92, 108, 18); Ui.FitText(nm, 9);

            var hpBg = Ui.Panel(box, Skin.PanelDeep, null, 6, 0, false); hpBg.TL(6, 112, 100, 15);
            float frac = Mathf.Clamp(f.Hp / (float)f.MaxHp, 0f, 1f);
            if (frac > 0) Ui.Panel(hpBg, Skin.Red.Lerp(Skin.Hp, frac), null, 6, 0, false).TL(0, 0, Mathf.Max(8, 100 * frac), 15);
            Ui.Label(hpBg, f.Hp + "/" + f.MaxHp, 10, Colors.White, HorizontalAlignment.Center).TL(0, 0, 100, 14);

            Ui.Label(box, "ATK " + f.Atk, 11, Skin.Atk, HorizontalAlignment.Left, false).TL(8, 130, 50, 16);
            Ui.Label(box, "DEF " + f.Def, 11, Skin.Def, HorizontalAlignment.Right, false).TL(54, 130, 50, 16);

            float sx = 4;
            if (f.Shield > 0) sx = Chip(artFrame, sx, "SH " + f.Shield, Skin.Vibes);
            if (f.StunTurns > 0) sx = Chip(artFrame, sx, "STUN", Skin.Gold);
            if (f.BurnTurns > 0) sx = Chip(artFrame, sx, "BURN", Skin.Atk);
            if (f.Taunt > 0) sx = Chip(artFrame, sx, "TAUNT", Skin.Red);
            if (f.Buffs.Count > 0) sx = Chip(artFrame, sx, "+ATK", Skin.Hp);
            if (ally && f.Acted && f.StunTurns <= 0) Ui.Label(artFrame, "done", 11, new Color(1, 1, 1, 0.8f), HorizontalAlignment.Right, false).TL(40, 66, 58, 14);

            int uid = f.Uid;
            Ui.Tappable(box, () => OnFighterTap(uid, ally), false);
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
            float cw = 68f, step = n <= 1 ? 0 : Mathf.Min(cw + 8, (362f - cw) / (n - 1));
            float total = n == 0 ? 0 : cw + step * (n - 1), x0 = (362f - total) / 2f;
            for (int i = 0; i < n; i++)
            {
                var c = me.Hand[i];
                bool affordable = c.Cost <= me.Vibes && me.Board.Count < Game.BoardSize && g.Active == me;
                var cell = Ui.Node(handRow, "HandSlot"); cell.TL(x0 + i * step, i == selectedHand ? 0 : 3, cw, 87);
                if (i == selectedHand) Ui.Panel(cell, new Color(0, 0, 0, 0), Skin.Gold, 16, 3.5f, false, Skin.A(Skin.Gold, 0.85f)).TL(-4, -4, cw + 8, 95);
                var v = CardView.Mini(cell, c, cw, -1, false, !affordable); v.TL(0, 0, cw, cw * 1.28f);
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
                float cx = 362f / 2f + (i - 1) * 100f;
                if (i >= n)
                {
                    Ui.Panel(powerRow, new Color(1, 1, 1, 0.07f), null, 28, 0, false).TL(cx - 28, 0, 56, 56);
                    continue;
                }
                var s = me.Powerups[i];
                bool ready = !s.Used && me.Hype >= s.Def.HypeCost;
                if (ready) { var halo = Ui.Panel(powerRow, new Color(1f, 0.75f, 0.2f, 0.35f), null, 36, 0, false); halo.TL(cx - 36, -7, 72, 72); Anim.Pulse(halo, 0.08f, 4f); }
                var edge = Ui.Panel(powerRow, s.Used ? Skin.PanelDeep : ready ? Skin.Hype : Skin.Disabled, Skin.Ink, 29, 3f, true); edge.TL(cx - 29, 0, 58, 58);
                var pic = Ui.Icon(edge, "pu_" + s.Def.Id, 44); pic.TL(7, 7, 44, 44);
                if (s.Used) pic.Modulate = new Color(1, 1, 1, 0.25f); else if (!ready) pic.Modulate = new Color(1, 1, 1, 0.6f);
                var capBox = Ui.Panel(powerRow, Skin.PanelDeep, Skin.Ink, 8, 2f, false); capBox.TL(cx - 28, 60, 56, 18);
                Ui.Label(capBox, s.Used ? "USED" : s.Def.HypeCost.ToString(), 11, s.Used ? Skin.TextSecondary : Skin.Hype, HorizontalAlignment.Center, false).TL(0, 0, 56, 16);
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
            try { g.PlayCard(selectedHand); selectedHand = -1; } catch (GameError e) { app.Toast(e.Message); return; }
            Refresh();
        }

        void OnFighterTap(int uid, bool ally)
        {
            if (g.Over || mode == Mode.BotTurn || mode == Mode.Over) { var fd = g.Find(uid); if (fd != null) app.ShowCardDetail(fd.Card); return; }
            var f = g.Find(uid); if (f == null) return;
            if ((mode == Mode.PickTarget || mode == Mode.PickPowerupTarget) && targetUids.Contains(uid))
            {
                try { if (mode == Mode.PickTarget) g.UseMove(pendingFighter.Uid, pendingMove, uid); else g.UsePowerup(pendingPower, uid); }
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
            try { g.UsePowerup(slot); } catch (GameError e) { app.Toast(e.Message); }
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
            if (!m.NeedsChoice) { try { g.UseMove(f.Uid, idx, null); } catch (GameError e) { app.Toast(e.Message); } Refresh(); return; }
            var legal = g.ValidTargets(me.Pid, m.ChoiceKind);
            if (legal.Count == 0) { app.Toast("No valid targets"); return; }
            if (legal.Count == 1) { try { g.UseMove(f.Uid, idx, legal[0].Uid); } catch (GameError e) { app.Toast(e.Message); } Refresh(); return; }
            mode = Mode.PickTarget; pendingFighter = f; pendingMove = idx; targetUids = new HashSet<int>(legal.Select(x => x.Uid)); Refresh();
        }

        void EndTurn()
        {
            if (!MyInput()) return;
            CancelPick(); selectedHand = -1;
            try { g.EndTurn(); } catch (GameError e) { app.Toast(e.Message); return; }
            Refresh();
            if (!g.Over) BotTurn();
        }

        async void BotTurn()
        {
            mode = Mode.BotTurn; Refresh();
            while (!g.Over && g.Active.Pid != me.Pid)
            {
                await app.Wait(0.6f); if (!IsInstanceValid(this)) return;
                foreach (var step in Ai.TurnSteps(g))
                {
                    Refresh();
                    await app.Wait(0.85f); if (!IsInstanceValid(this)) return;
                }
                Refresh();
            }
            if (!g.Over) { mode = Mode.Idle; Refresh(); }
        }

        // ------------------------------------------------------------------ feedback
        void ProcessEvents()
        {
            if (!IsInstanceValid(this)) return;
            foreach (var e in g.Events)
            {
                if (e.Kind == EventKind.Powerup) { FloatCenter(e.Label + "!", Skin.Hype, 28); continue; }
                if (!fighterRects.TryGetValue(e.Uid, out var rt) || !IsInstanceValid(rt)) continue;
                switch (e.Kind)
                {
                    case EventKind.Damage: if (e.Amount > 0) { Float(rt, "-" + e.Amount, Skin.Red); Shake(rt); } else Float(rt, "0", Colors.White); break;
                    case EventKind.Heal: if (e.Amount > 0) Float(rt, "+" + e.Amount, Skin.Hp); break;
                    case EventKind.Shield: Float(rt, "+" + e.Amount + " SH", Skin.Vibes); break;
                    case EventKind.Deploy: Float(rt, "GO!", Skin.TextGold); Anim.PopIn(rt, 0f, 0.3f); break;
                }
            }
            g.Events.Clear();
        }

        static void Shake(Control c)
        {
            var o = c.Position; var tw = c.CreateTween();
            for (int i = 0; i < 4; i++) tw.TweenProperty(c, "position:x", o.X + (i % 2 == 0 ? 6 : -6), 0.04f);
            tw.TweenProperty(c, "position:x", o.X, 0.04f);
        }

        void Float(Control target, string text, Color col)
        {
            var center = target.GetGlobalRect().GetCenter();
            var l = Ui.Label(app.Overlay, text, 30, col); l.TL(center.X - 60, center.Y - 22, 120, 44);
            Rise(l);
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
            bool win = g.WinnerTeam == me.Team;
            int naira = win ? 60 : 15, trophies = win ? 25 : -10;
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
            var nb = Ui.Panel(box, Skin.PanelDeep, Skin.Ink, 16, 2.5f, false); nb.TL(75, 118, 180, 40);
            Ui.Icon(nb, "cur_naira", 36).TL(4, 2, 36, 36);
            Ui.Label(nb, "+" + naira, 24, Skin.Naira).TL(40, 0, 136, 38);
            Ui.Label(box, (trophies >= 0 ? "+" : "") + trophies + " trophies", 20, Colors.White).TL(0, 164, 330, 28);
            Ui.BtnPrimary(box, "Rematch", () => app.Go(new BattlePage()), 280, 54, 24).TL(25, 208, 280, 54);
            Ui.BtnBlue(box, "Home", () => app.Go(new HomePage()), 135, 44, 18).TL(25, 276, 135, 44);
            Ui.BtnGold(box, "Lab", () => app.Go(new PowerupPage()), 135, 44, 18).TL(170, 276, 135, 44);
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
            if (me.Board.Count > 0 && foe.Board.Count == 0) { }
        }
        public void DemoOpenSheet() { if (me.Board.Count > 0) OpenMoveSheet(me.Board[0]); }
        public void DemoSelectHand() { selectedHand = 0; Refresh(); }
        public async void DemoBotRound()
        {
            await app.Wait(0.3f); DemoPlay(); await app.Wait(0.5f); EndTurn();
        }
    }
}
