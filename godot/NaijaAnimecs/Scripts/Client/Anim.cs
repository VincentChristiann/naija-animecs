using System;
using Godot;

namespace Naija.Client
{
    public static class Anim
    {
        public static void PopIn(Control c, float delay = 0f, float dur = 0.32f)
        {
            c.PivotOffset = c.Size / 2; c.Scale = Vector2.Zero;
            var tw = c.CreateTween(); if (delay > 0) tw.TweenInterval(delay);
            tw.TweenProperty(c, "scale", Vector2.One, dur).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        public static void Pulse(Control c, float amount = 0.035f, float speed = 2.4f)
        {
            c.PivotOffset = c.Size / 2;
            var tw = c.CreateTween().SetLoops();
            float half = Mathf.Pi / speed;
            tw.TweenProperty(c, "scale", Vector2.One * (1f + amount), half).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            tw.TweenProperty(c, "scale", Vector2.One, half).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }
        public static void Wobble(Control c, float degrees = 6f, float speed = 14f)
        {
            c.PivotOffset = c.Size / 2;
            var tw = c.CreateTween().SetLoops(); float half = Mathf.Pi / Mathf.Max(0.5f, speed) * 0.5f;
            tw.TweenProperty(c, "rotation_degrees", degrees, half).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            tw.TweenProperty(c, "rotation_degrees", -degrees, half * 2).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            tw.TweenProperty(c, "rotation_degrees", 0f, half).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }
        public static void CountTo(Label l, int from, int to, float dur = 0.6f)
        {
            var tw = l.CreateTween();
            tw.TweenMethod(Callable.From<float>(v => { if (GodotObject.IsInstanceValid(l)) l.Text = Mathf.RoundToInt(v).ToString("N0"); }), (float)from, (float)to, dur);
        }
        public static Tween Tw(Node n) => n.CreateTween();
    }
}
