using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>Portrait 1v1 battle vs a bot: boards, hand, Hype meter, powerups, move sheet, result screen.</summary>
    public class BattlePage : Page
    {
        enum Mode { Idle, PickTarget, PickPowerupTarget, BotTurn, Over }

        static readonly string[] FoeNames = { "Chief Agbero", "Mama Ngozi", "Oga Senator", "Zara.exe", "Baba Fuji", "Danfo Don" };

        Game g; Player me, foe;
        RectTransform root, enemyBoard, allyBoard, handRow, powerRow, sheetHolder, actionBar;
        Text logText, roundText, vibesText, hypeValue, banner, foeLabel;
        RectTransform hypeFill;
        Button endTurnBtn;
        float top, bottom;
        Mode mode = Mode.Idle;
        Fighter pendingFighter; int pendingMove = -1, pendingPower = -1;
        HashSet<int> targetUids = new HashSet<int>();
        int selectedHand = -1;
        bool rewarded;
        readonly Dictionary<int, RectTransform> fighterRects = new Dictionary<int, RectTransform>();
        int logShown;

        public override void Build(RectTransform r, float t, float b)
        {
            root = r; top = t; bottom = b;
            var save = app.Save;
            var err = Decks.Validate(save.DeckCards(), save.Owned());
            if (err != null) { BuildBlocked(err); return; }

            var rng = new System.Random();
            string foeName = FoeNames[rng.Next(FoeNames.Length)];
            var foePower = Powerups.All.OrderBy(_ => rng.Next()).Take(2)
                .Select(d => new PowerupSlot(d, 1 + rng.Next(2))).ToList();
            g = Game.NewDuel(save.playerName, foeName, save.DeckCards(), Decks.BuildRandom(rng), save.BattleSlots(), foePower);
            me = g.Players[0]; foe = g.Players[1];

            BuildLayout();
            Refresh();
        }

        void BuildBlocked(string err)
        {
            var bg = Ui.Img(root, "Bg", Theme.BgApp); bg.rectTransform.Fill();
            var box = Ui.Box(root, "Blocked", Theme.Panel, Theme.Gold, 3f, 20);
            box.Root.Center(330, 230, 0, 20);
            Ui.Label(box.Content, "Deck not ready", 26, Theme.TextGold).rectTransform.TL(0, 14, 324, 34);
            var p = Ui.Paragraph(box.Content, err, 17, Color.white, TextAnchor.MiddleCenter);
            p.rectTransform.TL(16, 56, 292, 60);
            var fix = Ui.BtnGold(box.Content, "Open Card Vault", () => app.Go(new DeckPage()), 250, 52, 20);
            ((RectTransform)fix.transform).TL(37, 124, 250, 52);
            var home = Ui.BtnBlue(box.Content, "Home", () => app.Go(new HomePage()), 120, 40, 16);
            ((RectTransform)home.transform).TL(102, 182, 120, 40);
        }

        // ------------------------------------------------------------------ layout
        void BuildLayout()
        {
            var bg = Ui.Img(root, "Arena", new Color(0.09f, 0.10f, 0.26f)); bg.rectTransform.Fill();
            var warm = Ui.Img(root, "FoeGlow", new Color(0.55f, 0.1f, 0.2f, 0.45f), Sprites.Rounded(60), true);
            warm.rectTransform.TC(0, top - 20, 470, 260);
            var cool = Ui.Img(root, "AllyGlow", new Color(0.05f, 0.45f, 0.4f, 0.35f), Sprites.Rounded(60), true);
            cool.rectTransform.BC(0, 0, 470, 330);

            float y = top;
            var fb = Ui.Box(root, "Foe", Theme.PanelDeep, Theme.Enemy, 2.5f, 17);
            fb.Root.TL(14, y, 200, 36);
            foeLabel = Ui.Label(fb.Content, foe.Name, 17, Color.white); foeLabel.rectTransform.Fill();
            var rb = Ui.Box(root, "Round", Theme.PanelDeep, Theme.Ink, 2.5f, 17);
            rb.Root.TL(266, y, 110, 36);
            roundText = Ui.Label(rb.Content, "Round 1", 16, Theme.TextGold); roundText.rectTransform.Fill();
            var quit = Ui.Btn(root, "X", Theme.PanelRaised, Theme.Ink, () => app.Go(new HomePage()), 36, 36, 16);
            ((RectTransform)quit.transform).TL(222, y, 36, 36);

            y += 44;
            enemyBoard = Ui.Node(root, "EnemyBoard"); enemyBoard.TL(14, y, 362, 150);
            y += 156;
            var logBox = Ui.Img(root, "Log", new Color(0.06f, 0.08f, 0.2f, 0.85f), Sprites.Rounded(12), true);
            logBox.rectTransform.TL(14, y, 362, 26);
            logText = Ui.Label(logBox.transform, "", 13, Theme.TextSecondary, TextAnchor.MiddleCenter, false);
            logText.rectTransform.Fill(8, 0, 8, 0);
            logText.horizontalOverflow = HorizontalWrapMode.Wrap; logText.verticalOverflow = VerticalWrapMode.Truncate;

            y += 32;
            // hype meter
            var hm = Ui.Box(root, "Hype", Theme.PanelDeep, Theme.Ink, 2.5f, 17);
            hm.Root.TL(14, y, 362, 34);
            Ui.Label(hm.Content, "HYPE", 15, Theme.Hype, TextAnchor.MiddleLeft).rectTransform.TL(10, 0, 50, 28);
            var track = Ui.Img(hm.Content, "Track", Theme.HypeDark, Sprites.Rounded(8), true);
            track.rectTransform.TL(60, 6, 240, 16);
            var fill = Ui.Img(track.transform, "Fill", Theme.Hype, Sprites.Rounded(8), true);
            hypeFill = fill.rectTransform;
            hypeFill.anchorMin = new Vector2(0, 0); hypeFill.anchorMax = new Vector2(0, 1); hypeFill.pivot = new Vector2(0, 0.5f);
            hypeFill.offsetMin = Vector2.zero; hypeFill.offsetMax = Vector2.zero; hypeFill.sizeDelta = new Vector2(0, 0);
            hypeValue = Ui.Label(hm.Content, "0", 18, Color.white, TextAnchor.MiddleRight);
            hypeValue.rectTransform.TL(300, 0, 52, 28);

            y += 40;
            powerRow = Ui.Node(root, "Powerups"); powerRow.TL(14, y, 362, 78);
            y += 82;
            allyBoard = Ui.Node(root, "AllyBoard"); allyBoard.TL(14, y, 362, 150);
            y += 156;
            handRow = Ui.Node(root, "Hand"); handRow.TL(14, y, 362, 112);
            actionBar = Ui.Node(root, "HandActions"); actionBar.TL(14, y - 34, 362, 32);

            // bottom bar
            var vb = Ui.Box(root, "Vibes", Theme.PanelDeep, Theme.Ink, 2.5f, 20);
            vb.Root.BC(-107, bottom + 12, 150, 44);
            var bolt = Ui.Img(vb.Content, "Bolt", Theme.Vibes, Sprites.Circle()); bolt.rectTransform.TL(6, 6, 28, 28);
            Ui.Label(bolt.transform, "V", 15, Theme.TextOnGold, TextAnchor.MiddleCenter, false);
            vibesText = Ui.Label(vb.Content, "1/1", 22, Color.white, TextAnchor.MiddleLeft);
            vibesText.rectTransform.Fill(42, 0, 6, 0);
            endTurnBtn = Ui.BtnGold(root, "End Turn", EndTurn, 190, 52, 22);
            ((RectTransform)endTurnBtn.transform).BC(87, bottom + 8, 190, 52);

            banner = Ui.Label(root, "", 18, Theme.TextGold);
            banner.rectTransform.BC(0, bottom + 66, 360, 28);

            sheetHolder = Ui.Node(root, "SheetHolder"); sheetHolder.Fill();
        }

        // ------------------------------------------------------------------ refresh
        void Refresh()
        {
            if (g == null) return;
            fighterRects.Clear();
            RenderBoard(enemyBoard, foe, false);
            RenderBoard(allyBoard, me, true);
            RenderHand();
            RenderPowerups();
            RenderStatus();
            ProcessEvents();
            if (g.Over && mode != Mode.Over) { mode = Mode.Over; app.Run(ShowResult()); }
        }

        void RenderStatus()
        {
            int round = (g.TurnNo - 1) / g.Players.Count + 1;
            roundText.text = "Round " + round;
            vibesText.text = me.Vibes + "/" + me.MaxVibes;
            hypeValue.text = me.Hype.ToString();
            hypeFill.sizeDelta = new Vector2(240f * me.Hype / Game.MaxHype, 0);
            if (g.Log.Count > logShown || logText.text == "")
            {
                logText.text = g.Log.Count > 0 ? g.Log[g.Log.Count - 1].Trim() : "";
                logShown = g.Log.Count;
            }
            bool myTurn = g.Active == me && !g.Over && mode != Mode.BotTurn;
            banner.text = mode == Mode.BotTurn ? foe.Name + " is thinking..."
                        : mode == Mode.PickTarget ? "Pick a target (tap again elsewhere to cancel)"
                        : mode == Mode.PickPowerupTarget ? "Pick a fighter that already acted"
                        : "";
            endTurnBtn.interactable = myTurn;
        }

        void RenderBoard(RectTransform holder, Player p, bool ally)
        {
            Ui.Clear(holder);
            for (int i = 0; i < Game.BoardSize; i++)
            {
                float x = i * 125f;
                if (i < p.Board.Count)
                {
                    var f = p.Board[i];
                    var v = BuildFighter(holder, f, ally);
                    v.TL(x, 0, 112, 150);
                    fighterRects[f.Uid] = v;
                }
                else
                {
                    var slot = Ui.Box(holder, "Empty", new Color(0.05f, 0.07f, 0.16f, 0.6f), ally ? Theme.Ally : Theme.Enemy, 2.5f, 14);
                    slot.Root.TL(x, 0, 112, 150);
                    slot.Edge.color = new Color((ally ? Theme.Ally : Theme.Enemy).r, (ally ? Theme.Ally : Theme.Enemy).g, (ally ? Theme.Ally : Theme.Enemy).b, 0.55f);
                    Ui.Label(slot.Content, "+", 42, new Color(1, 1, 1, 0.35f)).rectTransform.Fill(0, 0, 0, 20);
                    Ui.Label(slot.Content, ally ? "Deploy here" : "Empty", 12, Theme.TextSecondary, TextAnchor.MiddleCenter, false)
                        .rectTransform.Fill(0, 90, 0, 0);
                }
            }
        }

        RectTransform BuildFighter(Transform parent, Fighter f, bool ally)
        {
            bool isTarget = targetUids.Contains(f.Uid);
            Color team = ally ? Theme.Ally : Theme.Enemy;
            bool ready = ally && g.Active == me && !f.Acted && f.StunTurns <= 0 && mode == Mode.Idle;
            var outline = isTarget ? Theme.Gold : (ready ? Color.white : team);
            var box = Ui.Box(parent, "Fighter: " + f.Name, Theme.PanelRaised, outline, isTarget ? 5f : 3.5f, 16);
            var v = box.Root;
            box.Edge.raycastTarget = true;

            var artFrame = Ui.Img(box.Content, "Art", Theme.RarityDark(f.Card.Rarity), Sprites.Rounded(10), true);
            artFrame.rectTransform.TL(3, 3, 98, 82);
            artFrame.gameObject.AddComponent<RectMask2D>();
            var art = Ui.Img(artFrame.transform, "Portrait", f.Acted && ally ? new Color(0.7f, 0.7f, 0.7f) : Color.white, Portraits.Get(f.Card));
            var sp = art.sprite; float aspect = sp.rect.height / sp.rect.width;
            var prt = art.rectTransform;
            prt.anchorMin = new Vector2(0, 1); prt.anchorMax = new Vector2(1, 1); prt.pivot = new Vector2(0.5f, 1);
            prt.anchoredPosition = Vector2.zero; prt.sizeDelta = new Vector2(0, 98 * aspect);
            if (Portraits.IsPlaceholder(f.Card))
                Ui.Label(artFrame.transform, f.Card.Name.Substring(0, 1), 36, new Color(1, 1, 1, 0.85f)).rectTransform.Fill(0, 10, 0, 0);

            // rarity pip strip
            var rar = Ui.Img(box.Content, "Rarity", Theme.RarityBase(f.Card.Rarity), Sprites.Rounded(3), true);
            rar.rectTransform.TL(3, 85, 98, 4);

            var nm = Ui.Label(box.Content, f.Name, 14, Color.white); nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 9; nm.resizeTextMaxSize = 14;
            nm.rectTransform.TL(2, 90, 100, 18);
            nm.horizontalOverflow = HorizontalWrapMode.Wrap; nm.verticalOverflow = VerticalWrapMode.Truncate;

            // HP bar
            var hpBg = Ui.Img(box.Content, "HpBg", Theme.PanelDeep, Sprites.Rounded(6), true);
            hpBg.rectTransform.TL(4, 110, 96, 14);
            float frac = Mathf.Clamp01(f.Hp / (float)f.MaxHp);
            var hpFill = Ui.Img(hpBg.transform, "HpFill", Color.Lerp(Theme.Red, Theme.Hp, frac), Sprites.Rounded(6), true);
            var hf = hpFill.rectTransform;
            hf.anchorMin = new Vector2(0, 0); hf.anchorMax = new Vector2(frac, 1); hf.offsetMin = hf.offsetMax = Vector2.zero;
            Ui.Label(hpBg.transform, f.Hp + "/" + f.MaxHp, 10, Color.white, TextAnchor.MiddleCenter, false, FontStyle.Bold);

            var atk = Ui.Label(box.Content, "ATK " + f.Atk, 11, Theme.Atk, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            atk.rectTransform.TL(6, 126, 46, 16);
            var def = Ui.Label(box.Content, "DEF " + f.Def, 11, Theme.Def, TextAnchor.MiddleRight, false, FontStyle.Bold);
            def.rectTransform.TL(52, 126, 46, 16);

            // status chips (top-left over art)
            float sx = 6;
            if (f.Shield > 0) sx = Chip(artFrame.transform, sx, "SH " + f.Shield, Theme.Vibes);
            if (f.StunTurns > 0) sx = Chip(artFrame.transform, sx, "STUN", Theme.Gold);
            if (f.BurnTurns > 0) sx = Chip(artFrame.transform, sx, "BURN", Theme.Atk);
            if (f.Taunt > 0) sx = Chip(artFrame.transform, sx, "TAUNT", Theme.Red);
            if (f.Buffs.Count > 0) sx = Chip(artFrame.transform, sx, "+ATK", Theme.Hp);
            if (ally && f.Acted && f.StunTurns <= 0)
            {
                var z = Ui.Label(artFrame.transform, "done", 11, new Color(1, 1, 1, 0.7f), TextAnchor.MiddleRight, false, FontStyle.Bold);
                z.rectTransform.TL(40, 66, 56, 14);
            }

            int uid = f.Uid;
            Ui.Tappable(box.Edge, () => OnFighterTap(uid, ally), false);
            return v;
        }

        static float Chip(Transform p, float x, string text, Color col)
        {
            float w = 8 + text.Length * 6.2f;
            var c = Ui.Img(p, "Chip", new Color(0.04f, 0.05f, 0.14f, 0.9f), Sprites.Rounded(4), true);
            c.rectTransform.TL(x, 4, w, 14);
            Ui.Label(c.transform, text, 9, col, TextAnchor.MiddleCenter, false, FontStyle.Bold);
            return x + w + 2;
        }

        void RenderHand()
        {
            Ui.Clear(handRow); Ui.Clear(actionBar);
            int n = me.Hand.Count;
            if (selectedHand >= n) selectedHand = -1;
            float cw = 78f, step = n <= 1 ? 0 : Mathf.Min(cw + 6, (362f - cw) / (n - 1));
            float total = n == 0 ? 0 : cw + step * (n - 1);
            float x0 = (362f - total) / 2f;
            for (int i = 0; i < n; i++)
            {
                var c = me.Hand[i];
                bool affordable = c.Cost <= me.Vibes && me.Board.Count < Game.BoardSize && g.Active == me;
                var cell = Ui.Node(handRow, "HandSlot");
                var v = CardView.Build(cell, c, cw, -1, dim: !affordable);
                v.TL(0, 0, CardView.W, CardView.H);
                cell.TL(x0 + i * step, i == selectedHand ? -4 : 10, cw, 107);
                int idx = i;
                Ui.Tappable(v.GetComponent<Image>(), () => OnHandTap(idx), false);
            }
            if (selectedHand >= 0 && selectedHand < n)
            {
                var c = me.Hand[selectedHand];
                var dep = g.CanPlay(selectedHand)
                    ? Ui.BtnPrimary(actionBar, $"Deploy {c.Name} ({c.Cost})", DeploySelected, 250, 32, 15)
                    : Ui.BtnDisabled(actionBar, WhyCantPlay(selectedHand), 250, 32, 13);
                ((RectTransform)dep.transform).TL(0, 0, 250, 32);
                var info = Ui.BtnBlue(actionBar, "Info", () => app.ShowCardDetail(c), 106, 32, 15);
                ((RectTransform)info.transform).TL(256, 0, 106, 32);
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
                    var empty = Ui.Img(powerRow, "EmptyPowerup", new Color(1, 1, 1, 0.07f), Sprites.Circle());
                    empty.rectTransform.TL(cx - 28, 0, 56, 56);
                    continue;
                }
                var s = me.Powerups[i];
                bool ready = !s.Used && me.Hype >= s.Def.HypeCost;
                var edge = Ui.Img(powerRow, "Powerup " + s.Def.Name, Theme.Ink, Sprites.Circle(), false, true);
                edge.rectTransform.TL(cx - 29, 0, 58, 58);
                Color face = s.Used ? Theme.PanelDeep : ready ? Theme.Hype : Theme.Disabled;
                var f = Ui.Img(edge.transform, "Face", face, Sprites.Circle());
                f.rectTransform.Fill(3, 3, 3, 3);
                if (ready)
                {
                    var halo = Ui.Img(powerRow, "Halo", new Color(1f, 0.75f, 0.2f, 0.35f), Sprites.Circle());
                    halo.rectTransform.TL(cx - 36, -7, 72, 72);
                    halo.transform.SetAsFirstSibling();
                }
                // charge ring approximated by a fill bar under the orb
                Ui.Label(f.transform, s.Def.Icon, 26, s.Used ? new Color(1, 1, 1, 0.25f) : Theme.TextOnGold, TextAnchor.MiddleCenter, false);
                string cap = s.Used ? "USED" : $"{s.Def.HypeCost}";
                var capBox = Ui.Box(powerRow, "Cost", Theme.PanelDeep, Theme.Ink, 2f, 8);
                capBox.Root.TL(cx - 28, 60, 56, 18);
                Ui.Label(capBox.Content, cap, 11, s.Used ? Theme.TextSecondary : Theme.Hype, TextAnchor.MiddleCenter, false, FontStyle.Bold);
                int slot = i;
                Ui.Tappable(edge, () => OnPowerupTap(slot));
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
            CancelPick();
            selectedHand = selectedHand == idx ? -1 : idx;
            Refresh();
        }

        void DeploySelected()
        {
            if (!MyInput()) return;
            try { g.PlayCard(selectedHand); selectedHand = -1; }
            catch (GameError e) { app.Toast(e.Message); return; }
            Refresh();
        }

        void OnFighterTap(int uid, bool ally)
        {
            if (g.Over || mode == Mode.BotTurn || mode == Mode.Over) { var fd = g.Find(uid); if (fd != null) app.ShowCardDetail(fd.Card); return; }
            var f = g.Find(uid); if (f == null) return;

            if ((mode == Mode.PickTarget || mode == Mode.PickPowerupTarget) && targetUids.Contains(uid))
            {
                try
                {
                    if (mode == Mode.PickTarget) g.UseMove(pendingFighter.Uid, pendingMove, uid);
                    else g.UsePowerup(pendingPower, uid);
                }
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
                mode = Mode.PickPowerupTarget; pendingPower = slot;
                targetUids = new HashSet<int>(ok.Select(f => f.Uid));
                Refresh(); return;
            }
            try { g.UsePowerup(slot); }
            catch (GameError e) { app.Toast(e.Message); }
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
            Ui.Clear(sheetHolder);
            selectedHand = -1;
            var scrim = Ui.Img(sheetHolder, "Scrim", new Color(0, 0, 0, 0.55f), null, false, true);
            scrim.rectTransform.Fill();
            Ui.Tappable(scrim, () => { Ui.Clear(sheetHolder); Refresh(); }, false);

            float h = 70 + f.Card.Moves.Length * 66 + 8;
            var sheet = Ui.Box(sheetHolder, "MoveSheet", Theme.Panel, Theme.Gold, 3f, 22);
            sheet.Root.BC(0, bottom + 4, 374, h);
            Ui.Label(sheet.Content, f.Name, 22, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(14, 6, 230, 34);
            var info = Ui.BtnBlue(sheet.Content, "Info", () => app.ShowCardDetail(f.Card), 70, 32, 14);
            ((RectTransform)info.transform).TL(288, 8, 70, 32);
            var sub = Ui.Label(sheet.Content, $"ATK {f.Atk}   DEF {f.Def}   Vibes {me.Vibes}", 13, Theme.TextSecondary, TextAnchor.MiddleLeft, false);
            sub.rectTransform.TL(14, 38, 300, 20);
            if (f.Card.HasPassive)
            {
                var ps = Ui.Label(sheet.Content, "Passive: " + f.Card.PassiveName, 12, Theme.TextGold, TextAnchor.MiddleRight, false, FontStyle.Bold);
                ps.rectTransform.TL(150, 38, 208, 20);
            }
            for (int i = 0; i < f.Card.Moves.Length; i++)
            {
                var m = f.Card.Moves[i];
                bool can = g.CanUse(f, i);
                int idx = i;
                var row = Ui.Box(sheet.Content, "Move " + m.Name, can ? Theme.Blue : Theme.Disabled, can ? Theme.BlueEdge : Theme.DisabledEdge, 3f, 14);
                row.Root.TL(8, 62 + i * 66, 350, 60);
                Ui.Label(row.Content, m.Name, 17, Color.white, TextAnchor.MiddleLeft).rectTransform.TL(10, 3, 200, 24);
                string tag = m.Cost > 0 ? $"{m.Cost} Vibes" : "Free";
                int cd = f.Cooldown(i);
                string right = cd > 0 ? $"CD {cd}" : (m.Cooldown > 0 ? $"{tag} · CD {m.Cooldown}" : tag);
                Ui.Label(row.Content, right, 12, can ? Theme.TextGold : new Color(1, 1, 1, 0.55f), TextAnchor.MiddleRight, false, FontStyle.Bold)
                    .rectTransform.TL(190, 4, 148, 20);
                var d = Ui.Paragraph(row.Content, m.Description, 12, new Color(1, 1, 1, can ? 0.9f : 0.5f));
                d.rectTransform.TL(10, 28, 328, 28);
                if (can) Ui.Tappable(row.Edge, () => ChooseMove(f, idx), false);
                else
                {
                    string why = cd > 0 ? m.Name + " is recharging" : me.Vibes < m.Cost ? $"Need {m.Cost} Vibes" : "Can't use that now";
                    Ui.Tappable(row.Edge, () => app.Toast(why), false);
                }
            }
        }

        void ChooseMove(Fighter f, int idx)
        {
            Ui.Clear(sheetHolder);
            var m = f.Card.Moves[idx];
            if (!m.NeedsChoice)
            {
                try { g.UseMove(f.Uid, idx, null); } catch (GameError e) { app.Toast(e.Message); }
                Refresh(); return;
            }
            var legal = g.ValidTargets(me.Pid, m.ChoiceKind);
            if (legal.Count == 0) { app.Toast("No valid targets"); return; }
            if (legal.Count == 1)
            {
                try { g.UseMove(f.Uid, idx, legal[0].Uid); } catch (GameError e) { app.Toast(e.Message); }
                Refresh(); return;
            }
            mode = Mode.PickTarget; pendingFighter = f; pendingMove = idx;
            targetUids = new HashSet<int>(legal.Select(x => x.Uid));
            Refresh();
        }

        void EndTurn()
        {
            if (!MyInput()) return;
            CancelPick(); selectedHand = -1;
            try { g.EndTurn(); } catch (GameError e) { app.Toast(e.Message); return; }
            Refresh();
            if (!g.Over) app.Run(BotTurn());
        }

        IEnumerator BotTurn()
        {
            mode = Mode.BotTurn; Refresh();
            while (!g.Over && g.Active.Pid != me.Pid)
            {
                yield return new WaitForSeconds(0.6f);
                foreach (var step in Ai.TurnSteps(g))
                {
                    Refresh();
                    yield return new WaitForSeconds(0.85f);
                }
                Refresh();
            }
            if (!g.Over) { mode = Mode.Idle; Refresh(); }
        }

        // ------------------------------------------------------------------ feedback
        void ProcessEvents()
        {
            foreach (var e in g.Events)
            {
                if (e.Kind == EventKind.Powerup)
                {
                    FloatCenter(e.Label + "!", Theme.Hype, 28);
                    continue;
                }
                if (!fighterRects.TryGetValue(e.Uid, out var rt)) continue;
                switch (e.Kind)
                {
                    case EventKind.Damage: if (e.Amount > 0) Float(rt, "-" + e.Amount, Theme.Red); else Float(rt, "0", Color.white); break;
                    case EventKind.Heal: if (e.Amount > 0) Float(rt, "+" + e.Amount, Theme.Hp); break;
                    case EventKind.Shield: Float(rt, "+" + e.Amount + " SH", Theme.Vibes); break;
                    case EventKind.Deploy: Float(rt, "GO!", Theme.TextGold); break;
                }
            }
            g.Events.Clear();
        }

        void Float(RectTransform target, string text, Color col)
        {
            var lp = app.Overlay.InverseTransformPoint(target.TransformPoint(target.rect.center));
            var t = Ui.Label(app.Overlay, text, 30, col);
            t.rectTransform.Center(120, 44);
            t.rectTransform.localPosition = lp;
            app.Run(Rise(t));
        }

        void FloatCenter(string text, Color col, int size)
        {
            var t = Ui.Label(app.Overlay, text, size, col);
            t.rectTransform.Center(360, 60, 0, 40);
            app.Run(Rise(t));
        }

        IEnumerator Rise(Text t)
        {
            float time = 0, dur = 1.1f;
            var rt = t.rectTransform; var start = rt.localPosition;
            while (time < dur && t != null)
            {
                time += Time.deltaTime;
                float k = time / dur;
                rt.localPosition = start + new Vector3(0, 60f * k, 0);
                var c = t.color; c.a = 1f - k * k; t.color = c;
                float s = 1f + 0.25f * Mathf.Sin(Mathf.Min(1f, k * 3f) * Mathf.PI);
                rt.localScale = new Vector3(s, s, 1);
                yield return null;
            }
            if (t != null) UnityEngine.Object.Destroy(t.gameObject);
        }

        // ------------------------------------------------------------------ result
        IEnumerator ShowResult()
        {
            yield return new WaitForSeconds(1.0f);
            bool win = g.WinnerTeam == me.Team;
            int naira = win ? 60 : 15, trophies = win ? 25 : -10;
            if (!rewarded)
            {
                rewarded = true;
                var s = app.Save;
                s.naira += naira; s.trophies = Mathf.Max(0, s.trophies + trophies);
                if (win) s.wins++; else s.losses++;
                s.Write();
            }
            var scrim = Ui.Img(app.Overlay, "ResultScrim", new Color(0, 0, 0, 0.8f), null, false, true);
            scrim.rectTransform.Fill();
            var box = Ui.Box(scrim.transform, "Result", Theme.Panel, win ? Theme.Gold : Theme.Red, 4f, 24);
            box.Root.Center(330, 330, 0, 10);
            Ui.Label(box.Content, win ? "VICTORY!" : "DEFEAT", 48, win ? Theme.TextGold : Theme.Red).rectTransform.TL(0, 18, 322, 64);
            Ui.Label(box.Content, win ? "You beat " + foe.Name : foe.Name + " wins this one", 17, Theme.TextSecondary, TextAnchor.MiddleCenter, false)
                .rectTransform.TL(0, 82, 322, 24);
            Ui.Label(box.Content, $"+{naira} Naira", 26, Theme.Naira).rectTransform.TL(0, 116, 322, 36);
            Ui.Label(box.Content, (trophies >= 0 ? "+" : "") + trophies + " trophies", 20, Color.white).rectTransform.TL(0, 152, 322, 28);
            var again = Ui.BtnPrimary(box.Content, "Rematch", () => app.Go(new BattlePage()), 280, 54, 24);
            ((RectTransform)again.transform).TL(21, 196, 280, 54);
            var home = Ui.BtnBlue(box.Content, "Home", () => app.Go(new HomePage()), 135, 44, 18);
            ((RectTransform)home.transform).TL(21, 262, 135, 44);
            var power = Ui.BtnGold(box.Content, "Power Lab", () => app.Go(new PowerupPage()), 135, 44, 16);
            ((RectTransform)power.transform).TL(166, 262, 135, 44);
        }
    }
}
