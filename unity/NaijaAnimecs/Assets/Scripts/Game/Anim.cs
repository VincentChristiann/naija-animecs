using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Naija.Client
{
    /// <summary>Small UI motion helpers. Components tick themselves with unscaled time so they work while paused.</summary>
    public static class Anim
    {
        public static float EaseOutBack(float t) { const float c1 = 1.70158f, c3 = c1 + 1f; t -= 1f; return 1f + c3 * t * t * t + c1 * t * t; }
        public static float EaseOutCubic(float t) { t = 1f - t; return 1f - t * t * t; }

        /// <summary>Scale-in with overshoot (panels, popups, rewards). `delay` staggers siblings.</summary>
        public static void PopIn(Component c, float delay = 0f, float dur = 0.32f) =>
            c.gameObject.AddComponent<PopInFx>().Begin(delay, dur);

        /// <summary>Idle breathing scale for the one key call-to-action on a screen.</summary>
        public static void Pulse(Component c, float amount = 0.035f, float speed = 2.4f) =>
            c.gameObject.AddComponent<PulseFx>().Setup(amount, speed);

        /// <summary>Side-to-side shake, used on the pack before it opens.</summary>
        public static PulseFx Wobble(Component c, float degrees = 6f, float speed = 14f)
        {
            var w = c.gameObject.AddComponent<PulseFx>(); w.SetupWobble(degrees, speed); return w;
        }

        /// <summary>Counts a number label up/down (currencies feel earned instead of snapping).</summary>
        public static void CountTo(Text label, int from, int to, string format = "N0", float dur = 0.6f) =>
            label.gameObject.AddComponent<CountFx>().Begin(label, from, to, format, dur);

        public static IEnumerator Tween(float dur, Action<float> step, Func<float, float> ease = null)
        {
            float t = 0;
            while (t < dur) { t += Time.unscaledDeltaTime; float k = Mathf.Clamp01(t / dur); step(ease != null ? ease(k) : k); yield return null; }
            step(1f);
        }
    }

    public class PopInFx : MonoBehaviour
    {
        float delay, dur, t; Vector3 target; bool started;
        public void Begin(float d, float du)
        {
            delay = d; dur = Mathf.Max(0.05f, du); target = transform.localScale; started = true;
            transform.localScale = Vector3.zero;
        }
        void Update()
        {
            if (!started) return;
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01((t - delay) / dur);
            transform.localScale = t < delay ? Vector3.zero : target * Mathf.Max(0f, Anim.EaseOutBack(k));
            if (k >= 1f) { transform.localScale = target; Destroy(this); }
        }
    }

    public class PulseFx : MonoBehaviour
    {
        float amount, speed, deg, t; bool wobble; Vector3 baseScale = Vector3.one; bool captured; public bool Enabled = true;
        public void Setup(float a, float s) { amount = a; speed = s; }
        public void SetupWobble(float d, float s) { wobble = true; deg = d; speed = s; }
        void Update()
        {
            if (!captured) { baseScale = transform.localScale; captured = true; }
            if (!Enabled) { transform.localScale = baseScale; transform.localRotation = Quaternion.identity; return; }
            t += Time.unscaledDeltaTime * speed;
            if (wobble) transform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t) * deg);
            else transform.localScale = baseScale * (1f + Mathf.Sin(t) * amount);
        }
    }

    public class CountFx : MonoBehaviour
    {
        Text label; int from, to; string format; float dur, t;
        public void Begin(Text l, int f, int tt, string fmt, float d)
        {
            label = l; from = f; to = tt; format = fmt; dur = Mathf.Max(0.05f, d); t = 0; label.text = from.ToString(format);
        }
        void Update()
        {
            if (label == null) { Destroy(this); return; }
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);
            label.text = Mathf.RoundToInt(Mathf.Lerp(from, to, Anim.EaseOutCubic(k))).ToString(format);
            if (k >= 1f) Destroy(this);
        }
    }
}
