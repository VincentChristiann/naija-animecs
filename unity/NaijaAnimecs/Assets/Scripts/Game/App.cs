using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
    static class EnumExt
    {
        public static IEnumerator Then(this IEnumerator e, Action done) { while (e.MoveNext()) yield return e.Current; done(); }
    }

    /// <summary>A full-screen page. Built in code so the project needs no scene setup.</summary>
    public abstract class Page
    {
        protected App app => App.I;
        /// <param name="root">page rect (full canvas)</param>
        /// <param name="top">safe-area inset at the top, in canvas units</param>
        /// <param name="bottom">safe-area inset at the bottom, in canvas units</param>
        public abstract void Build(RectTransform root, float top, float bottom);
        public virtual void OnClose() { }
    }

    /// <summary>Bootstraps itself after the first scene loads: camera, canvas, event system, then the Home page.</summary>
    public class App : MonoBehaviour
    {
        public static App I;
        public SaveData Save;
        RectTransform pageRoot, overlayRoot;
        Image fade;
        Canvas canvas;
        Page current;
        float top, bottom;
        Coroutine toastRoutine;
        RectTransform toast;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I != null) return;
            var go = new GameObject("NaijaApp");
            DontDestroyOnLoad(go);
            I = go.AddComponent<App>();
        }

        void Awake()
        {
            I = this;
            Screen.orientation = ScreenOrientation.Portrait;
            Application.targetFrameRate = 60;
            Save = SaveData.Load();
            EnsureCamera();
            BuildCanvas();
            Go(new HomePage());
        }

        void OnApplicationPause(bool paused) { if (paused && Save != null) Save.Write(); }
        void OnApplicationQuit() { if (Save != null) Save.Write(); }

        static void EnsureCamera()
        {
            if (Camera.allCamerasCount > 0) return;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Theme.BgApp;
        }

        void BuildCanvas()
        {
            if (FindObjectOfType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var cgo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(Theme.RefW, Theme.RefH);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.35f;

            var bg = Ui.Img(cgo.transform, "Background", Theme.BgApp);
            bg.rectTransform.Fill();
            pageRoot = Ui.Node(cgo.transform, "Pages"); pageRoot.Fill();
            overlayRoot = Ui.Node(cgo.transform, "Overlay"); overlayRoot.Fill();
            fade = Ui.Img(cgo.transform, "Fade", new Color(Theme.Ink.r, Theme.Ink.g, Theme.Ink.b, 0f)); fade.rectTransform.Fill();
            Canvas.ForceUpdateCanvases();
            ComputeInsets();
        }

        void ComputeInsets()
        {
            float s = Mathf.Max(0.01f, canvas.scaleFactor);
            var sa = Screen.safeArea;
            top = Mathf.Max(14f, (Screen.height - sa.yMax) / s + 8f);
            bottom = Mathf.Max(8f, sa.yMin / s + 4f);
        }

        public void Go(Page page)
        {
            if (current != null) current.OnClose();
            StopAllPageCoroutines();
            Ui.Clear(pageRoot);
            Ui.Clear(overlayRoot);
            current = page;
            ComputeInsets();
            var rt = Ui.Node(pageRoot, page.GetType().Name); rt.Fill();
            page.Build(rt, top, bottom);
            if (fade != null) StartCoroutine(FadeIn());
        }

        // Quick dip-from-ink so page changes do not hard-cut (the old page is already gone, so only fade *in*).
        IEnumerator FadeIn()
        {
            fade.raycastTarget = true;
            return Anim.Tween(0.22f, k => Ui.SetAlpha(fade, 0.55f * (1f - k)), null).Then(() => fade.raycastTarget = false);
        }

        // Coroutines started via Run() are cancelled on page change.
        readonly System.Collections.Generic.List<Coroutine> pageCoroutines = new System.Collections.Generic.List<Coroutine>();
        public Coroutine Run(IEnumerator routine) { var c = StartCoroutine(routine); pageCoroutines.Add(c); return c; }
        void StopAllPageCoroutines()
        {
            foreach (var c in pageCoroutines) if (c != null) StopCoroutine(c);
            pageCoroutines.Clear();
            toastRoutine = null;
        }

        public RectTransform Overlay => overlayRoot;
        /// <summary>Usable canvas height in reference units (differs from 844 on other aspect ratios).</summary>
        public float CanvasHeight => Screen.height / Mathf.Max(0.01f, canvas.scaleFactor);

        // ---------- toast ----------
        public void Toast(string msg)
        {
            if (toast != null) Destroy(toast.gameObject);
            var box = Ui.Box(overlayRoot, "Toast", Theme.PanelDeep, Theme.Gold, 2.5f, 16);
            box.Root.BC(0, bottom + 110, 330, 46);
            var t = Ui.Label(box.Content, msg, 16, Color.white);
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            t.rectTransform.Fill(10, 2, 10, 2);
            toast = box.Root;
            if (toastRoutine != null) StopCoroutine(toastRoutine);
            toastRoutine = StartCoroutine(KillAfter(box.Root.gameObject, 1.8f));
        }

        IEnumerator KillAfter(GameObject go, float s)
        {
            yield return new WaitForSeconds(s);
            if (go != null) Destroy(go);
        }

        // ---------- card detail popup ----------
        /// <summary>
        /// Card sheet (not full screen: tap outside to close). Optional primary action, e.g. "USE" / "REMOVE" in the deck builder.
        /// </summary>
        public void ShowCardDetail(Card c, string actionLabel = null, Action action = null, bool destructive = false, string note = null)
        {
            var scrim = Ui.Img(overlayRoot, "Scrim", new Color(0.02f, 0.03f, 0.12f, 0.72f), null, false, true);
            scrim.rectTransform.Fill();
            Ui.Tappable(scrim, () => Destroy(scrim.gameObject), false);

            int rows = c.Moves.Length + (c.HasPassive ? 1 : 0);
            float sheetH = 56 + rows * 62 + (string.IsNullOrEmpty(note) ? 0 : 30) + 68 + 8;
            var sheet = Ui.Box(scrim.transform, "Sheet", Theme.Panel, Theme.Ink, 3.5f, 22);
            sheet.Root.Center(358, sheetH, 0, -103);   // card (230 tall) overlaps the sheet by 24: combined block is centred
            Ui.Tappable(sheet.Edge, () => { }, false);          // swallow taps so only the scrim closes

            // card pokes out of the top of the sheet
            var card = CardView.Build(sheet.Root, c, 168f);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 1); card.pivot = new Vector2(0.5f, 0);
            card.anchoredPosition = new Vector2(0, -24);
            var tag = Ui.Label(sheet.Content, c.Title + "  ·  " + c.Archetype, 14, Theme.TextSecondary, TextAnchor.UpperCenter, false);
            tag.rectTransform.TL(0, 28, 352, 22);

            float y = 56;
            if (c.HasPassive) { InfoRow(sheet.Content, y, "PASSIVE", c.PassiveName, c.PassiveDesc, Theme.RarityBase(c.Rarity)); y += 62; }
            foreach (var m in c.Moves)
            {
                InfoRow(sheet.Content, y, "COST " + m.Cost + "  ·  CD " + m.Cooldown, m.Name, m.Description, Theme.Vibes);
                y += 62;
            }
            if (!string.IsNullOrEmpty(note))
            {
                var n = Ui.Label(sheet.Content, note, 14, Theme.TextGold, TextAnchor.MiddleCenter, false);
                n.rectTransform.TL(0, y, 352, 26); y += 30;
            }
            var close = Ui.BtnBlue(sheet.Content, action == null ? "Close" : "Back", () => Destroy(scrim.gameObject), action == null ? 200 : 110, 48, 20);
            if (action == null) ((RectTransform)close.transform).TL(76, y + 8, 200, 48);
            else
            {
                ((RectTransform)close.transform).TL(14, y + 8, 110, 48);
                var go = destructive ? Ui.BtnRed(sheet.Content, actionLabel, () => { Destroy(scrim.gameObject); action(); }, 210, 48, 20)
                                     : Ui.BtnGold(sheet.Content, actionLabel, () => { Destroy(scrim.gameObject); action(); }, 210, 48, 20);
                ((RectTransform)go.transform).TL(132, y + 8, 210, 48);
            }
            Anim.PopIn(sheet.Root, 0f, 0.26f);
        }

        static void InfoRow(RectTransform parent, float y, string kicker, string title, string body, Color accent)
        {
            var row = Ui.Box(parent, "Row " + title, Theme.PanelDeep, accent, 2.5f, 12);
            row.Root.TL(10, y, 332, 56);
            Ui.Label(row.Content, title, 16, Color.white, TextAnchor.UpperLeft).rectTransform.TL(8, 2, 210, 22);
            Ui.Label(row.Content, kicker, 11, accent, TextAnchor.UpperRight, false).rectTransform.TL(150, 5, 170, 16);
            var p = Ui.Paragraph(row.Content, body, 13, Theme.TextSecondary);
            p.rectTransform.TL(8, 24, 314, 30);
        }
    }
}
