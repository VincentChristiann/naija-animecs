"""Audio runtime: loads/generates sounds, plays them with user volumes, handles missing audio devices.

Generated audio is cached in the user dir (first launch builds the music in a background thread, so
the menu appears instantly). Files in naija_animecs/assets/{sfx,music}/ override the generated ones."""
from __future__ import annotations

import os
import threading

from .. import paths, synth

try:
    import pygame
except ImportError:  # pragma: no cover
    pygame = None

CACHE_VERSION = "1"
EXTS = (".ogg", ".wav", ".mp3")
SFX_GAIN = {"click": 0.5, "hit": 0.8, "hit_big": 1.0, "victory": 0.9, "defeat": 0.9, "pack_burst": 0.9}


def _override(kind: str, name: str):
    for ext in EXTS:
        p = os.path.join(paths.asset_dir(), kind, name + ext)
        if os.path.exists(p):
            return p
    return None


class Audio:
    def __init__(self):
        self.enabled = False
        self.music_vol, self.sfx_vol = 0.6, 0.8
        self.sounds: dict[str, "pygame.mixer.Sound"] = {}
        self.music_files: dict[str, str] = {}
        self.want: str | None = None       # track the current scene wants
        self.playing: str | None = None
        self.record: list[str] | None = None   # tests: collects played sfx names
        self._lock = threading.Lock()
        self._thread: threading.Thread | None = None
        self.cache_dir = os.path.join(paths.user_dir(), "audio_v" + CACHE_VERSION)

    # ---------------------------------------------------------------- lifecycle
    def init(self, music=0.6, sfx=0.8, background=True) -> bool:
        self.music_vol, self.sfx_vol = music, sfx
        if pygame is None:
            return False
        try:
            if not pygame.mixer.get_init():
                pygame.mixer.init(synth.SR, -16, 1, 512)
            pygame.mixer.set_num_channels(16)
        except pygame.error:
            self.enabled = False
            return False
        self.enabled = True
        self._load_sfx()
        if background:
            self._thread = threading.Thread(target=self._build_music, daemon=True)
            self._thread.start()
        else:
            self._build_music()
        return True

    def wait_ready(self, timeout=30.0):
        if self._thread:
            self._thread.join(timeout)

    def _load_sfx(self):
        need = {}
        os.makedirs(self.cache_dir, exist_ok=True) if self._writable() else None
        built = None
        for name in synth_names():
            ov = _override("sfx", name)
            path = ov or os.path.join(self.cache_dir, name + ".wav")
            try:
                if ov is None and not os.path.exists(path):
                    if built is None:
                        built = synth.build_sfx()
                    self._write(path, synth.wav_bytes(built[name]))
                self.sounds[name] = pygame.mixer.Sound(path)
            except (pygame.error, OSError):
                if built is None:
                    built = synth.build_sfx()
                self.sounds[name] = pygame.mixer.Sound(buffer=built[name])   # unwritable cache: keep in memory

    def _build_music(self):
        try:
            for name in ("menu", "battle"):
                ov = _override("music", name)
                if ov:
                    self.music_files[name] = ov; continue
                path = os.path.join(self.cache_dir, f"music_{name}.wav")
                if not os.path.exists(path):
                    tracks = synth.build_music()
                    for k, pcm in tracks.items():
                        self._write(os.path.join(self.cache_dir, f"music_{k}.wav"), synth.wav_bytes(pcm))
                self.music_files[name] = path
        except Exception:      # audio is optional: never let it take the game down
            return
        with self._lock:
            self._apply_music()

    def _writable(self) -> bool:
        try:
            os.makedirs(self.cache_dir, exist_ok=True)
            return os.access(self.cache_dir, os.W_OK)
        except OSError:
            return False

    @staticmethod
    def _write(path, data: bytes):
        tmp = path + ".tmp"
        with open(tmp, "wb") as f:
            f.write(data)
        os.replace(tmp, path)

    # ---------------------------------------------------------------- playback
    def play(self, name: str):
        if self.record is not None:
            self.record.append(name)
        if not self.enabled or self.sfx_vol <= 0:
            return
        snd = self.sounds.get(name)
        if snd is None:
            return
        snd.set_volume(min(1.0, self.sfx_vol * SFX_GAIN.get(name, 0.7)))
        snd.play()

    def music(self, track: str | None):
        """Ask for a looping track (None = silence). Starts as soon as it's built."""
        with self._lock:
            self.want = track
            self._apply_music()

    def _apply_music(self):
        if not self.enabled:
            return
        try:
            if self.want is None:
                if self.playing:
                    pygame.mixer.music.fadeout(300); self.playing = None
                return
            if self.want == self.playing:
                return
            path = self.music_files.get(self.want)
            if not path:
                return          # still being generated; _build_music re-applies when done
            pygame.mixer.music.load(path)
            pygame.mixer.music.set_volume(self.music_vol)
            pygame.mixer.music.play(-1, fade_ms=700)
            self.playing = self.want
        except pygame.error:
            self.playing = None

    def set_volumes(self, music: float | None = None, sfx: float | None = None):
        if music is not None:
            self.music_vol = max(0.0, min(1.0, music))
            if self.enabled:
                try: pygame.mixer.music.set_volume(self.music_vol)
                except pygame.error: pass
        if sfx is not None:
            self.sfx_vol = max(0.0, min(1.0, sfx))

    def shutdown(self):
        if self.enabled:
            try: pygame.mixer.quit()
            except pygame.error: pass
        self.enabled = False


def synth_names():
    return ["click", "error", "deploy", "hit", "hit_big", "heal", "shield", "stun", "ko", "turn", "coin", "pack_shake",
            "pack_burst", "flip", "flip_rare", "flip_epic", "flip_legend", "victory", "defeat"]


# module-level singleton + convenience functions used by the scenes
_audio = Audio()


def get() -> Audio:
    return _audio


def play(name: str):
    _audio.play(name)


def music(track: str | None):
    _audio.music(track)
