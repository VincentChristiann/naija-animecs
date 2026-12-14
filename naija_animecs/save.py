"""Save data: the local (offline) profile plus settings and account login. JSON, written atomically."""
from __future__ import annotations

import json
import os
import tempfile

from .profile import MAX_DECKS, START_COINS, Profile, ProfileError   # noqa: F401  (re-exported)

VERSION = 2
DEFAULT_SETTINGS = {"music": 0.6, "sfx": 0.8, "fullscreen": False, "shake": True}


def default_path() -> str:
    env = os.environ.get("NAIJA_SAVE")
    if env:
        return env
    return os.path.join(os.path.expanduser("~"), ".naija_animecs", "save.json")


class SaveData(Profile):
    def __init__(self, path: str | None = None):
        self.path = path or default_path()
        super().__init__()
        self._reset_fields()
        self.load()

    def _reset_fields(self):
        self._reset_progress()
        self.player_name = "Player"
        self.settings = dict(DEFAULT_SETTINGS)
        self.server = "127.0.0.1:7777"
        self.account: dict = {}            # {"server": "host:port", "username": ..., "token": ...} when logged in

    def _changed(self):
        self.save()

    def reset(self):
        self._reset_fields()
        self.save()

    def set_setting(self, key: str, value):
        if key not in DEFAULT_SETTINGS:
            raise KeyError(key)
        self.settings[key] = value
        self.save()

    # ---------------------------------------------------------------- io
    def load(self):
        try:
            with open(self.path, encoding="utf-8") as f:
                d = json.load(f)
        except (OSError, ValueError):
            return
        if not isinstance(d, dict):
            return
        try:
            self.apply(d)
            self.player_name = str(d.get("player_name", "Player"))[:16] or "Player"
            self.server = str(d.get("server", self.server))[:80]
            raw = d.get("settings", {}) if isinstance(d.get("settings"), dict) else {}
            for k in ("music", "sfx"):
                try: self.settings[k] = max(0.0, min(1.0, float(raw.get(k, DEFAULT_SETTINGS[k]))))
                except (TypeError, ValueError): pass
            for k in ("fullscreen", "shake"):
                if isinstance(raw.get(k), bool): self.settings[k] = raw[k]
            acc = d.get("account")
            if isinstance(acc, dict) and all(isinstance(acc.get(k), str) for k in ("server", "username", "token")):
                self.account = {k: acc[k][:200] for k in ("server", "username", "token")}
        except (ValueError, TypeError, AttributeError):
            self._reset_fields()

    def save(self):
        try:
            os.makedirs(os.path.dirname(self.path), exist_ok=True)
            fd, tmp = tempfile.mkstemp(dir=os.path.dirname(self.path))     # mkstemp files are 0600: the token stays private
            with os.fdopen(fd, "w", encoding="utf-8") as f:
                d = self.to_dict(); d["version"] = VERSION
                d.update({"player_name": self.player_name, "server": self.server, "settings": self.settings,
                          "account": self.account})
                json.dump(d, f, indent=1)
            os.replace(tmp, self.path)
        except OSError:
            pass
