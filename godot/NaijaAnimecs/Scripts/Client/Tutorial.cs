using System;
using System.Collections.Generic;
using Godot;

namespace Naija.Client
{
    /// <summary>Spotlight tutorial: dims the screen around one on-screen element at a time and explains it. Tap anywhere to continue.</summary>
    public static class Tutorial
    {
        public static Action DemoAdvance;   // test hook
        public class Step { public string Title, Text; public Func<Rect2?> Target; }

        public static void Run(App app, List<Step> steps, Action done)
        {
            int i = 0; Control layer = null; bool finished = false;
            void Show()
            {
                layer?.QueueFree();
                if (i >= steps.Count) { if (!finished) { finished = true; done?.Invoke(); } return; }
                var st = steps[i]; Rect2? t = null;
                try { t = st.Target?.Invoke(); } catch { }
                layer = Build(app, st, t, i + 1, steps.Count, () => { i++; Show(); }, () => { i = steps.Count; Show(); });
            }
            Show();
        }

        static Control Build(App app, Step st, Rect2? target, int n, int total, Action next, Action skip)
        {
            var root = Ui.Node(app.Overlay, "Tutorial"); root.Fill(); root.MouseFilter = Control.MouseFilterEnum.Stop;
            float W = Skin.W, H = app.CanvasHeight;
            var dim = new Color(0.02f, 0.03f, 0.14f, 0.80f);
            Rect2 hole = target.HasValue ? target.Value.Grow(6) : new Rect2(W / 2, H / 2, 0, 0);
            hole = hole.Intersection(new Rect2(0, 0, W, H));
            hole = new Rect2(Mathf.Floor(hole.Position.X), Mathf.Floor(hole.Position.Y), 0, 0).Expand(new Vector2(Mathf.Ceil(hole.End.X), Mathf.Ceil(hole.End.Y)));  // whole pixels: no seams
            void Block(float x, float y, float w, float h)
            {
                if (w <= 0 || h <= 0) return;
                var r = Ui.Rect(root, dim); r.TL(x, y, w, h); r.MouseFilter = Control.MouseFilterEnum.Ignore;
            }
            Block(0, 0, W, hole.Position.Y);
            Block(0, hole.End.Y, W, H - hole.End.Y);
            Block(0, hole.Position.Y, hole.Position.X, hole.Size.Y);
            Block(hole.End.X, hole.Position.Y, W - hole.End.X, hole.Size.Y);
            if (target.HasValue)
            {
                var ring = Ui.Panel(root, new Color(0, 0, 0, 0), Skin.Gold, 14, 3.5f, false, Skin.A(Skin.Gold, 0.55f));
                ring.TL(hole.Position.X, hole.Position.Y, hole.Size.X, hole.Size.Y); ring.MouseFilter = Control.MouseFilterEnum.Ignore;
                Anim.Pulse(ring, 0.015f, 1.4f);
            }
            // bubble goes on whichever side of the highlight has more room
            const float bw = 340f, bh = 150f;
            float cy = target.HasValue ? hole.GetCenter().Y : H / 2;
            bool below = target.HasValue && cy < H * 0.5f;
            float by = !target.HasValue ? H / 2 - bh / 2
                     : below ? Mathf.Min(H - bh - 16, hole.End.Y + 14) : Mathf.Max(16, hole.Position.Y - bh - 14);
            var box = Ui.Panel(root, Skin.Panel, Skin.Gold, 20, 3.5f, true); box.TL((W - bw) / 2, by, bw, bh); box.MouseFilter = Control.MouseFilterEnum.Ignore;
            Ui.Label(box, st.Title, 24, Skin.TextGold).TL(0, 8, bw, 34);
            Ui.Paragraph(box, st.Text, 15, Colors.White, HorizontalAlignment.Center).TL(16, 44, bw - 32, 62);
            Ui.Label(box, n + " / " + total + "  ·  tap to continue", 12, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, bh - 30, bw, 20);
            var skipBtn = Ui.BtnBlue(box, "Skip", skip, 64, 30, 13); skipBtn.TR(8, bh - 38, 64, 30);
            Ui.Tappable(root, next, false); DemoAdvance = next;
            Anim.PopIn(box, 0f, 0.22f);
            return root;
        }
    }
}
