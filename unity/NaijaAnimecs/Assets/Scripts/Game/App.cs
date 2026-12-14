using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Naija.Core;

namespace Naija.Client
{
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
        public void ShowCardDetail(Card c)
        {
            var scrim = Ui.Img(overlayRoot, "Scrim", new Color(0, 0, 0, 0.78f), null, false, true);
            scrim.rectTransform.Fill();
            var close = Ui.Tappable(scrim, () => Destroy(scrim.gameObject), false);
            var card = CardView.Build(scrim.transform, c, 210f);
            card.TL(0, 0, CardView.W, CardView.H);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 1); card.pivot = new Vector2(0.5f, 1);
            card.anchoredPosition = new Vector2(0, -(top + 24));
            var box = Ui.Box(scrim.transform, "Details", Theme.Panel, Theme.Ink, 3f, 16);
            box.Root.TC(0, top + 24 + 290, 350, 280);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(c.Title + " · " + c.Archetype + " · Cost " + c.Cost);
            sb.AppendLine();
            if (c.HasPassive) sb.AppendLine("PASSIVE  " + c.PassiveName + ": " + c.PassiveDesc + "\n");
            foreach (var m in c.Moves) sb.AppendLine(m.Name + "  (cost " + m.Cost + ", cooldown " + m.Cooldown + ")\n   " + m.Description + "\n");
            if (!string.IsNullOrEmpty(c.Lore)) sb.AppendLine("\"" + c.Lore + "\"");
            var p = Ui.Paragraph(box.Content, sb.ToString(), 15, Color.white);
            p.rectTransform.Fill(12, 10, 12, 10);
            var hint = Ui.Label(scrim.transform, "tap anywhere to close", 14, Theme.TextSecondary);
            hint.rectTransform.BC(0, bottom + 16, 300, 24);
        }
    }
}
