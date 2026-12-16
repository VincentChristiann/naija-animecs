using Godot;

namespace Naija.Client
{
    /// <summary>Settings sheet: music/sound volume, mute, replay the tutorial.</summary>
    public static partial class SettingsOverlay
    {
        sealed partial class Slider : Control
        {
            public float Value; public System.Action<float> Changed; Panel fill, knob; float w;
            public void Setup(float width, float value)
            {
                w = width; Value = value; MouseFilter = MouseFilterEnum.Stop;
                var track = Ui.Panel(this, Skin.PanelDeep, Skin.Ink, 10, 2.5f, false); track.TL(0, 10, w, 20);
                fill = Ui.Panel(this, Skin.Green, null, 8, 0, false); knob = Ui.Panel(this, Colors.White, Skin.Ink, 14, 2.5f, true);
                knob.CustomMinimumSize = new Vector2(28, 28); knob.Size = new Vector2(28, 28);
                Layout();
            }
            void Layout() { fill.TL(3, 13, Mathf.Max(6, (w - 6) * Value), 14); knob.Position = new Vector2(Mathf.Clamp((w - 28) * Value, 0, w - 28), 6); }
            void Set(float px) { Value = Mathf.Clamp((px - 14) / (w - 28), 0f, 1f); Layout(); Changed?.Invoke(Value); }
            bool drag;
            public override void _GuiInput(InputEvent ev)
            {
                if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left) { drag = mb.Pressed; if (mb.Pressed) Set(mb.Position.X); else AudioHub.Play("click"); }
                else if (ev is InputEventMouseMotion mm && drag) Set(mm.Position.X);
            }
        }

        public static void Show(App app)
        {
            var save = app.Save;
            var scrim = Ui.Rect(app.Overlay, new Color(0.02f, 0.03f, 0.12f, 0.78f)); scrim.Fill(); scrim.MouseFilter = Control.MouseFilterEnum.Stop;
            Ui.Tappable(scrim, () => { save.Write(); scrim.QueueFree(); }, false);
            var box = Ui.Panel(scrim, Skin.Panel, Skin.Ink, 24, 3.5f, true); box.Center(340, 440, 0, 0);
            Ui.Tappable(box, () => { }, false); box.MouseFilter = Control.MouseFilterEnum.Stop;
            Ui.Label(box, "Settings", 32, Colors.White).TL(0, 14, 340, 40);

            Ui.Label(box, "Music", 18, Colors.White, HorizontalAlignment.Left).TL(24, 66, 120, 26);
            var ms = new Slider(); box.AddChild(ms); ms.TL(24, 94, 292, 40); ms.Setup(292, save.musicVol);
            ms.Changed = v => { save.musicVol = v; AudioHub.I?.ApplyVolume(); };

            Ui.Label(box, "Sound effects", 18, Colors.White, HorizontalAlignment.Left).TL(24, 142, 200, 26);
            var ss = new Slider(); box.AddChild(ss); ss.TL(24, 170, 292, 40); ss.Setup(292, save.sfxVol);
            ss.Changed = v => save.sfxVol = v;

            Ui.GameButton mute = null;
            mute = Ui.BtnBlue(box, save.muted ? "Sound: OFF" : "Sound: ON", () =>
            {
                save.muted = !save.muted; mute.Text.Text = save.muted ? "Sound: OFF" : "Sound: ON"; AudioHub.I?.ApplyVolume();
            }, 292, 48, 20);
            mute.TL(24, 222, 292, 48);

            Ui.BtnGold(box, "How to play", () => { save.seenTutorial = false; save.Write(); scrim.QueueFree(); app.Go(new BattlePage()); }, 292, 52, 20).TL(24, 282, 292, 52);
            Ui.Label(box, "Name: " + save.playerName, 14, Skin.TextSecondary, HorizontalAlignment.Center, false).TL(0, 346, 340, 20);
            Ui.BtnBlue(box, "Done", () => { save.Write(); scrim.QueueFree(); }, 160, 44, 18).TL(90, 378, 160, 44);
            Anim.PopIn(box, 0f, 0.22f);
        }
    }
}
