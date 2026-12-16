using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Naija.Core;

namespace Naija.Client
{
    /// <summary>
    /// Visual-novel style dialogue scene: speaker portraits (the hero on the left, everyone else on the right), a text box with
    /// a typewriter effect, tap to advance, SKIP to jump to the end. Lives in the overlay layer.
    /// </summary>
    public partial class Dialogue : Control
    {
        List<StoryLine> lines; string place; Action done;
        int index = -1; bool finished, typing;
        Label text, nameLabel; Panel namePlate; Control hint;
        Control left, right; string leftId, rightId; string leftName = "", rightName = "";
        Tween typeTween;

        public static void Play(App app, List<StoryLine> lines, string place, Action done)
        {
            if (lines == null || lines.Count == 0) { done?.Invoke(); return; }
            var d = new Dialogue { lines = lines, place = place, done = done };
            app.Overlay.AddChild(d); d.Fill();
            d.Setup(app);
        }

        void Setup(App app)
        {
            MouseFilter = MouseFilterEnum.Stop;
            float H = app.CanvasHeight, bottom = app.Bottom, top = app.Top;

            var scrim = Ui.Gradient(this, new Color(0.03f, 0.04f, 0.16f, 0.92f), new Color(0.02f, 0.03f, 0.1f, 0.97f)); scrim.Fill();
            scrim.MouseFilter = MouseFilterEnum.Ignore;

            var placePill = Ui.Panel(this, Skin.PanelDeep, Skin.Gold, 16, 2.5f, true); placePill.TC(0, top + 6, 230, 34);
            Ui.Label(placePill, place, 16, Skin.TextGold).Fill();

            float boxH = 150f, boxY = H - bottom - boxH - 22f;
            float artH = Mathf.Min(300f, boxY - top - 70f), artW = artH * 0.8f;
            artW = Mathf.Min(artW, 200f); artH = artW / 0.8f;
            float artY = boxY - artH + 22f;
            left = Ui.Node(this, "Left"); left.TL(8, artY, artW, artH);
            right = Ui.Node(this, "Right"); right.TL(Skin.W - 8 - artW, artY, artW, artH);

            // text box
            var box = Ui.Panel(this, Skin.Panel, Skin.Ink, 22, 3.5f, true); box.TL(12, boxY, 366, boxH);
            var rim = Ui.Panel(box, new Color(0, 0, 0, 0), Skin.A(Colors.White, 0.18f), 18, 2f, false); rim.Fill(5, 5, 5, 5);
            namePlate = Ui.Panel(this, Skin.Blue, Skin.Ink, 14, 3f, true); namePlate.TL(26, boxY - 18, 170, 34);
            nameLabel = Ui.Label(namePlate, "", 18, Colors.White); nameLabel.Fill(4, 0, 4, 2);
            text = Ui.Paragraph(box, "", 18, Colors.White); text.TL(18, 24, 330, 90);
            hint = Ui.Label(box, "tap to continue", 12, Skin.TextSecondary, HorizontalAlignment.Right, false, true).TL(150, 122, 200, 20);
            Anim.Pulse(hint, 0.04f, 3f);

            var skip = Ui.BtnBlue(this, "SKIP", Finish, 78, 34, 14); skip.TL(Skin.W - 90, top + 6, 78, 34);

            // whole scene is one big tap target
            var tap = Ui.Rect(this, new Color(0, 0, 0, 0)); tap.Fill(0, 90, 0, 0); tap.MouseFilter = MouseFilterEnum.Stop;
            Ui.Tappable(tap, Advance, false);
            skip.MoveToFront();
            Next();
        }

        public void DemoTap() { if (typing) Advance(); Advance(); }

        void Advance()
        {
            if (finished) return;
            if (typing) { typeTween?.Kill(); text.VisibleRatio = 1f; typing = false; hint.Visible = true; return; }
            Next();
        }

        void Next()
        {
            index++;
            if (index >= lines.Count) { Finish(); return; }
            var l = lines[index];
            bool hero = l.Speaker == "Tunde";
            string id = Story.PortraitFor(l.Speaker);
            if (hero) { leftId = id; leftName = l.Speaker; } else { rightId = id; rightName = l.Speaker; }
            DrawSide(left, leftId, leftName, hero, true);
            DrawSide(right, rightId, rightName, !hero, false);

            Ui.Recolor(namePlate, hero ? Skin.Green : Skin.Hex("#E2503B"), Skin.Ink, 14, 3f, true);
            nameLabel.Text = l.Speaker; Ui.FitText(nameLabel, 11);
            text.Text = l.Text; text.VisibleRatio = 0f; hint.Visible = false; typing = true;
            typeTween?.Kill();
            typeTween = text.CreateTween();
            typeTween.TweenProperty(text, "visible_ratio", 1f, Mathf.Clamp(l.Text.Length * 0.022f, 0.4f, 3.2f));
            typeTween.TweenCallback(Callable.From(() => { typing = false; hint.Visible = true; }));
        }

        static void DrawSide(Control holder, string cardId, string who, bool active, bool isLeft)
        {
            Ui.Clear(holder);
            if (cardId == null) return;
            float w = holder.Size.X, h = holder.Size.Y;
            var ring = Skin.RarityBase(Roster.Get(cardId).Rarity);
            var frame = Ui.Panel(holder, ring, Skin.Ink, 24, 4f, true, active ? Skin.A(ring, 0.6f) : null); frame.TL(0, 0, w, h);
            var inner = Ui.Panel(frame, Skin.PanelDeep, null, 19, 0, false); inner.Fill(5, 5, 5, 5);
            inner.ClipChildren = CanvasItem.ClipChildrenMode.AndDraw;
            Ui.PlaceArt(inner, cardId, w - 10, h - 10, 0.1f);
            holder.PivotOffset = new Vector2(isLeft ? 0 : w, h);
            holder.Scale = active ? Vector2.One : new Vector2(0.88f, 0.88f);
            holder.Modulate = active ? Colors.White : new Color(0.45f, 0.45f, 0.55f, 0.9f);
            holder.ZIndex = active ? 2 : 0;
            if (active)
            {
                var tw = holder.CreateTween();
                holder.Position += new Vector2(isLeft ? -20 : 20, 0);
                tw.TweenProperty(holder, "position:x", holder.Position.X + (isLeft ? 20 : -20), 0.22f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            }
        }

        void Finish()
        {
            if (finished) return;
            finished = true; typeTween?.Kill();
            var cb = done; done = null;
            QueueFree();
            cb?.Invoke();
        }
    }
}
