using System;
using Godot;

namespace Naija.Client
{
    /// <summary>
    /// Juice: particles, rings, slashes, lunges, banners, confetti and screen shake. Everything is built from plain
    /// controls and tweens (no particle nodes) so it behaves the same on every renderer and cleans itself up.
    /// All positions are in overlay (screen) coordinates.
    /// </summary>
    public static class Fx
    {
        static readonly Random R = new();
        static Control Layer => App.I.Overlay;
        static float F(float a, float b) => a + (float)R.NextDouble() * (b - a);

        static Panel Dot(Vector2 at, float size, Color c, int radius = 999, Color? border = null, float bw = 0)
        {
            var d = Ui.Panel(Layer, c, border, radius, bw, false); d.TL(at.X - size / 2, at.Y - size / 2, size, size);
            d.MouseFilter = Control.MouseFilterEnum.Ignore; d.PivotOffset = new Vector2(size / 2, size / 2); return d;
        }
        static void Done(Tween tw, Node n) => tw.Chain().TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(n)) n.QueueFree(); }));

        /// <summary>Sparks flying out from a point.</summary>
        public static void Burst(Vector2 at, Color col, int n = 14, float speed = 110f, float size = 9f, float life = 0.55f)
        {
            for (int i = 0; i < n; i++)
            {
                float a = F(0, Mathf.Tau), dist = speed * F(0.55f, 1.15f), s = size * F(0.6f, 1.2f);
                var d = Dot(at, s, i % 3 == 0 ? Colors.White : col);
                var tw = d.CreateTween().SetParallel();
                tw.TweenProperty(d, "position", d.Position + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * dist, life).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                tw.TweenProperty(d, "scale", Vector2.One * 0.2f, life); tw.TweenProperty(d, "modulate:a", 0f, life).SetDelay(life * 0.35f);
                Done(tw, d);
            }
        }

        /// <summary>Expanding shock ring.</summary>
        public static void Ring(Vector2 at, Color col, float from = 18f, float to = 120f, float life = 0.45f, float width = 5f)
        {
            var d = Dot(at, to, new Color(0, 0, 0, 0), 999, col, width); d.Scale = Vector2.One * (from / to);
            var tw = d.CreateTween().SetParallel();
            tw.TweenProperty(d, "scale", Vector2.One, life).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tw.TweenProperty(d, "modulate:a", 0f, life).SetDelay(life * 0.3f); Done(tw, d);
        }

        /// <summary>A bright diagonal slash across the target.</summary>
        public static void Slash(Vector2 at, Color col, float len = 120f)
        {
            var b = Ui.Rect(Layer, Colors.White); b.MouseFilter = Control.MouseFilterEnum.Ignore;
            b.Size = new Vector2(len, 7); b.Position = at - b.Size / 2; b.PivotOffset = b.Size / 2; b.RotationDegrees = F(-50, -25); b.Scale = new Vector2(0.1f, 1f);
            var g = Ui.Rect(Layer, new Color(col.R, col.G, col.B, 0.55f)); g.MouseFilter = Control.MouseFilterEnum.Ignore;
            g.Size = new Vector2(len * 1.15f, 16); g.Position = at - g.Size / 2; g.PivotOffset = g.Size / 2; g.RotationDegrees = b.RotationDegrees; g.Scale = new Vector2(0.1f, 1f);
            foreach (Control c in new[] { b, g })
            {
                var tw = c.CreateTween().SetParallel();
                tw.TweenProperty(c, "scale", new Vector2(1f, 1f), 0.1f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                tw.TweenProperty(c, "modulate:a", 0f, 0.22f).SetDelay(0.08f); Done(tw, c);
            }
        }

        /// <summary>Quick white (or coloured) flash over a rectangle.</summary>
        public static void Flash(Rect2 r, Color col, float life = 0.28f)
        {
            var f = Ui.Rect(Layer, col); f.MouseFilter = Control.MouseFilterEnum.Ignore; f.Position = r.Position; f.Size = r.Size;
            var tw = f.CreateTween(); tw.TweenProperty(f, "modulate:a", 0f, life); Done(tw, f);
        }
        public static void FlashScreen(Color col, float life = 0.35f) => Flash(new Rect2(0, -40, Skin.W, App.I.CanvasHeight + 80), col, life);

        /// <summary>Rising sparkles (heal / shield / buff).</summary>
        public static void Sparkles(Rect2 r, Color col, int n = 10)
        {
            for (int i = 0; i < n; i++)
            {
                var p = new Vector2(F(r.Position.X + 8, r.End.X - 8), F(r.Position.Y + r.Size.Y * 0.4f, r.End.Y - 8));
                var d = Dot(p, F(6, 11), i % 2 == 0 ? col : Colors.White, 3); d.RotationDegrees = 45; d.Modulate = new Color(1, 1, 1, 0);
                var tw = d.CreateTween().SetParallel(); float delay = F(0, 0.35f);
                tw.TweenProperty(d, "modulate:a", 1f, 0.12f).SetDelay(delay);
                tw.TweenProperty(d, "position:y", d.Position.Y - F(40, 90), 0.8f).SetDelay(delay).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                tw.TweenProperty(d, "modulate:a", 0f, 0.35f).SetDelay(delay + 0.5f); Done(tw, d);
            }
        }

        /// <summary>The attacker darts toward the target and snaps back.</summary>
        public static void Lunge(Control c, Vector2 toward, float reach = 0.42f, float max = 80f)
        {
            if (!GodotObject.IsInstanceValid(c)) return;
            var from = c.GetGlobalRect().GetCenter(); var delta = toward - from;
            var o = c.Position; var off = delta.Length() < 4f ? Vector2.Zero : delta.Normalized() * Mathf.Min(delta.Length() * reach, max);
            c.ZIndex = 30; c.PivotOffset = c.Size / 2;
            var tw = c.CreateTween();
            tw.TweenProperty(c, "position", o - off * 0.18f, 0.07f).SetTrans(Tween.TransitionType.Sine);          // wind-up
            tw.Parallel().TweenProperty(c, "scale", Vector2.One * 1.04f, 0.07f);
            tw.TweenProperty(c, "position", o + off, 0.09f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            tw.Parallel().TweenProperty(c, "scale", Vector2.One * 1.1f, 0.09f);
            tw.TweenProperty(c, "position", o, 0.2f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tw.Parallel().TweenProperty(c, "scale", Vector2.One, 0.2f);
            tw.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(c)) c.ZIndex = 0; }));
        }

        /// <summary>A fighter drops in with a bounce.</summary>
        public static void Drop(Control c)
        {
            if (!GodotObject.IsInstanceValid(c)) return;
            var o = c.Position; c.Position = o + new Vector2(0, -46); c.Modulate = new Color(1, 1, 1, 0); c.ZIndex = 20;
            var tw = c.CreateTween().SetParallel();
            tw.TweenProperty(c, "modulate:a", 1f, 0.12f);
            tw.TweenProperty(c, "position", o, 0.34f).SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
            tw.Chain().TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(c)) c.ZIndex = 0; }));
        }

        public static void ScreenShake(float amp, float life = 0.3f)
        {
            var app = App.I; if (app == null) return;
            var tw = app.CreateTween(); int steps = Mathf.Max(3, (int)(life / 0.04f));
            for (int i = 0; i < steps; i++) { float k = 1f - i / (float)steps; tw.TweenProperty(app, "position", new Vector2(F(-amp, amp) * k, F(-amp, amp) * k), 0.04f); }
            tw.TweenProperty(app, "position", Vector2.Zero, 0.04f);
        }

        /// <summary>Wide banner that sweeps across the screen (YOUR TURN, powerup names...).</summary>
        public static void Banner(string text, Color col, float y = -1f, int size = 40)
        {
            float H = App.I.CanvasHeight; if (y < 0) y = H * 0.42f;
            var strip = Ui.Panel(Layer, new Color(0.03f, 0.02f, 0.12f, 0.9f), col, 0, 3f, false); strip.TL(-Skin.W, y, Skin.W, 62); strip.MouseFilter = Control.MouseFilterEnum.Ignore;
            Ui.Label(strip, text, size, col).Fill();
            var tw = strip.CreateTween();
            tw.TweenProperty(strip, "position:x", 0f, 0.22f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tw.TweenInterval(0.5);
            tw.TweenProperty(strip, "position:x", Skin.W, 0.2f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            Done(tw, strip);
        }

        public static void Confetti(int n = 70)
        {
            Color[] pal = { Skin.Gold, Skin.Green, Skin.Red, Skin.Blue, Skin.Purple, Colors.White };
            for (int i = 0; i < n; i++)
            {
                var d = Ui.Rect(Layer, pal[R.Next(pal.Length)]); d.MouseFilter = Control.MouseFilterEnum.Ignore;
                d.Size = new Vector2(F(6, 11), F(10, 16)); d.PivotOffset = d.Size / 2; d.Position = new Vector2(F(0, Skin.W), F(-80, -10)); d.RotationDegrees = F(0, 360);
                float fall = F(1.6f, 3.0f), delay = F(0, 0.7f);
                var tw = d.CreateTween().SetParallel();
                tw.TweenProperty(d, "position:y", App.I.CanvasHeight + 30, fall).SetDelay(delay).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                tw.TweenProperty(d, "position:x", d.Position.X + F(-70, 70), fall).SetDelay(delay).SetTrans(Tween.TransitionType.Sine);
                tw.TweenProperty(d, "rotation_degrees", d.RotationDegrees + F(-540, 540), fall).SetDelay(delay);
                Done(tw, d);
            }
        }

        /// <summary>Combined hit effect centred on a rectangle. `power` 0..1 scales the size.</summary>
        public static void Impact(Rect2 target, Color col, float power)
        {
            var c = target.GetCenter(); float k = 0.7f + power * 0.9f;
            Slash(c, col, 110f * k); Burst(c, col, (int)(8 + 10 * power), 90f * k, 9f); Ring(c, Colors.White, 14, 90f * k, 0.32f, 4f);
            Flash(target, new Color(1, 1, 1, 0.55f), 0.24f);
        }
    }
}
