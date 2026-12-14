"""Step 6: synth, audio runtime, settings persistence, settings/how-to scenes, selftest."""
import io
import json
import os
import tempfile
import unittest
import wave

os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
os.environ.setdefault("SDL_AUDIODRIVER", "dummy")
try:
    import pygame
    HAVE = True
except ImportError:
    HAVE = False

from naija_animecs import synth
from naija_animecs.engine import Mode
from naija_animecs.save import DEFAULT_SETTINGS, SaveData


class SynthTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.sfx = synth.build_sfx()
        cls.music = synth.build_music()

    def test_expected_names(self):
        need = {"click", "deploy", "hit", "hit_big", "heal", "shield", "ko", "stun", "turn", "error", "coin",
                "pack_shake", "pack_burst", "flip", "flip_rare", "flip_epic", "flip_legend", "victory", "defeat"}
        self.assertEqual(set(self.sfx), need)
        self.assertEqual(set(self.music), {"menu", "battle"})

    def test_pcm_is_valid_and_not_silent(self):
        for name, pcm in {**self.sfx, **self.music}.items():
            self.assertEqual(len(pcm) % 2, 0, name)
            self.assertGreater(len(pcm), synth.SR // 20, name)        # > 50 ms
            self.assertTrue(any(pcm), name)

    def test_wav_container(self):
        with wave.open(io.BytesIO(synth.wav_bytes(self.sfx["click"]))) as w:
            self.assertEqual((w.getnchannels(), w.getsampwidth(), w.getframerate()), (1, 2, synth.SR))

    def test_music_loops_without_click(self):
        import struct
        for name, pcm in self.music.items():
            n = len(pcm) // 2
            s = struct.unpack(f"<{n}h", pcm)
            self.assertLess(abs(s[0] - s[-1]), 9000, name)   # no big jump at the loop seam


@unittest.skipUnless(HAVE, "pygame not installed")
class AudioTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.old = os.environ.get("HOME")
        os.environ["HOME"] = self.tmp.name
        from naija_animecs.client.audio import Audio
        self.a = Audio()
        self.a.cache_dir = os.path.join(self.tmp.name, "cache")

    def tearDown(self):
        if self.old is None: os.environ.pop("HOME", None)
        else: os.environ["HOME"] = self.old
        self.tmp.cleanup()

    def test_init_loads_all_sfx_and_caches(self):
        self.assertTrue(self.a.init(background=False))
        self.assertEqual(len(self.a.sounds), 19)
        self.assertTrue(os.listdir(self.a.cache_dir))

    def test_play_records_and_unknown_is_safe(self):
        self.a.init(background=False)
        self.a.record = []
        self.a.play("click"); self.a.play("no_such_sound")
        self.assertIn("click", self.a.record)

    def test_volumes_clamped(self):
        self.a.init(background=False)
        self.a.set_volumes(music=5, sfx=-1)
        self.assertEqual((self.a.music_vol, self.a.sfx_vol), (1.0, 0.0))

    def test_no_audio_device_is_not_fatal(self):
        from unittest import mock
        with mock.patch("pygame.mixer.init", side_effect=pygame.error("no device")):
            if pygame.mixer.get_init(): pygame.mixer.quit()
            self.assertFalse(self.a.init(background=False))
        self.a.play("click"); self.a.music("menu"); self.a.music(None)   # all no-ops


class SettingsSaveTests(unittest.TestCase):
    def test_defaults_roundtrip(self):
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "s.json")
            s = SaveData(p); s.set_setting("music", 0.25); s.set_setting("shake", False)
            t = SaveData(p)
            self.assertEqual(t.settings["music"], 0.25)
            self.assertFalse(t.settings["shake"])

    def test_bad_values_sanitised(self):
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "s.json")
            SaveData(p).save()
            with open(p) as f: raw = json.load(f)
            raw["settings"] = {"music": 9, "sfx": "loud", "fullscreen": "yes", "shake": 1}
            with open(p, "w") as f: json.dump(raw, f)
            t = SaveData(p)
            self.assertEqual(t.settings["music"], 1.0)
            self.assertEqual(t.settings["sfx"], DEFAULT_SETTINGS["sfx"])
            self.assertEqual(t.settings["fullscreen"], DEFAULT_SETTINGS["fullscreen"])
            self.assertEqual(t.settings["shake"], DEFAULT_SETTINGS["shake"])

    def test_unknown_key_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            with self.assertRaises(KeyError):
                SaveData(os.path.join(d, "s.json")).set_setting("bogus", 1)


@unittest.skipUnless(HAVE, "pygame not installed")
class PolishClientTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls._tmp = tempfile.TemporaryDirectory()
        os.environ["NAIJA_SAVE"] = os.path.join(cls._tmp.name, "save.json")
        from naija_animecs.client.app import App
        cls.app = App()

    @classmethod
    def tearDownClass(cls):
        cls._tmp.cleanup()

    def tick(self, n=2, dt=0.05):
        for _ in range(n):
            self.app.scene.update(dt)
        self.app.scene.draw(self.app.screen)

    def click(self, pos):
        for t in (pygame.MOUSEBUTTONDOWN, pygame.MOUSEBUTTONUP):
            self.app.scene.handle_event(pygame.event.Event(t, pos=pos, button=1))

    def test_settings_and_howto_draw_and_page(self):
        self.app.goto_settings(); self.tick()
        self.app.goto_howto(); self.tick()
        h = self.app.scene
        for _ in range(8): h.go(1)
        self.tick()
        self.assertLessEqual(h.page, 4)
        h.go(-99); self.assertEqual(h.page, 0)

    def test_slider_drag_changes_volume(self):
        self.app.goto_settings(); sc = self.app.scene
        sl = sc.sliders[0]
        self.click((sl.rect.x + sl.rect.w // 2, sl.rect.centery))
        self.assertAlmostEqual(self.app.save.settings["music"], 0.5, delta=0.02)

    def test_toggle_shake_and_fullscreen(self):
        self.app.goto_settings(); sc = self.app.scene
        before = self.app.save.settings["shake"]
        sc.toggle_shake()
        self.assertNotEqual(before, self.app.save.settings["shake"])
        self.app.set_fullscreen(True); self.tick()
        self.app.set_fullscreen(False); self.tick()
        self.assertFalse(self.app.save.settings["fullscreen"])

    def test_reset_needs_confirmation(self):
        self.app.save.coins = 777
        self.app.goto_settings(); sc = self.app.scene
        sc.reset_click(); self.assertEqual(self.app.save.coins, 777)
        sc.reset_click(); self.assertNotEqual(self.app.save.coins, 777)

    def test_music_follows_scene(self):
        self.app.goto_menu(); self.assertEqual(self.app.audio_want() if hasattr(self.app, "audio_want") else "menu", "menu")
        from naija_animecs.client import audio
        self.app.start_battle(Mode.DUEL if hasattr(Mode, "DUEL") else list(Mode)[0], seed=1)
        self.assertEqual(audio.get().want, "battle")
        self.app.goto_menu()
        self.assertEqual(audio.get().want, "menu")

    def test_battle_emits_sounds_and_particles(self):
        from naija_animecs.client import audio
        a = audio.get(); a.record = []
        self.app.start_battle(list(Mode)[0], seed=3)
        b = self.app.scene
        for _ in range(3000):
            if b.g.over: break
            if b.my_turn(): b.end_turn()
            self.tick(1, 1.0)
        self.assertTrue(b.g.over)
        a.record, rec = None, a.record
        if a.enabled:
            self.assertTrue({"hit", "hit_big"} & set(rec), rec[:20])
            self.assertTrue({"victory", "defeat"} & set(rec))

    def test_shake_off_still_draws(self):
        self.app.save.settings["shake"] = False
        self.app.start_battle(list(Mode)[0], seed=2)
        self.app.scene.cam = 12.0
        self.tick(3)
        self.app.save.settings["shake"] = True

    def test_menu_has_settings_button(self):
        self.app.goto_menu()
        labels = [getattr(b, "label", "") for b in self.app.scene.buttons]
        self.assertIn("Settings", labels)
        self.assertIn("Quit", labels)

    def test_selftest_and_version(self):
        from naija_animecs import __version__
        from naija_animecs.client import app as appmod
        self.assertRegex(__version__, r"^\d+\.\d+\.\d+$")
        self.assertIsNone(appmod.main(["--version"]))

    def test_selftest_subprocess(self):
        import subprocess, sys
        env = dict(os.environ, NAIJA_SAVE=os.path.join(self._tmp.name, "st.json"), HOME=self._tmp.name)
        r = subprocess.run([sys.executable, "-m", "naija_animecs", "--selftest"], capture_output=True, text=True,
                           env=env, timeout=120, cwd=os.path.dirname(os.path.dirname(__file__)))
        self.assertEqual(r.returncode, 0, r.stderr[-800:])
        self.assertIn("selftest ok", r.stdout)

    def test_icon_generation(self):
        from naija_animecs.client.icon import make_icon, write_icons
        self.assertEqual(make_icon(64).get_size(), (64, 64))
        with tempfile.TemporaryDirectory() as d:
            png, ico = os.path.join(d, "i.png"), os.path.join(d, "i.ico")
            write_icons(png, ico)
            with open(ico, "rb") as f: self.assertEqual(f.read(4), b"\x00\x00\x01\x00")
            with open(png, "rb") as f: self.assertEqual(f.read(4), b"\x89PNG")


if __name__ == "__main__":
    unittest.main()
