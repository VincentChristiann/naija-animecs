"""Save data: story progress, collection, coins and deck slots. JSON, written atomically."""
from __future__ import annotations

import json
import os
import random
import tempfile
from typing import Optional

from . import economy
from .roster import CARDS
from .story import CHAPTERS, auto_deck, starter_collection

VERSION = 2
DEFAULT_SETTINGS = {"music": 0.6, "sfx": 0.8, "fullscreen": False, "shake": True}
MAX_DECKS = 5
START_COINS = 200


def default_path() -> str:
    env = os.environ.get("NAIJA_SAVE")
    if env:
        return env
    return os.path.join(os.path.expanduser("~"), ".naija_animecs", "save.json")


class SaveData:
    def __init__(self, path: str | None = None):
        self.path = path or default_path()
        self._reset_fields()
        self.load()

    def _reset_fields(self):
        self.cleared: set[int] = set()
        self.collection: dict[str, int] = starter_collection()
        self.wins = 0
        self.losses = 0
        self.coins = START_COINS
        self.pity = 0
        self.packs_opened = 0
        self.player_name = "Player"
        self.settings = dict(DEFAULT_SETTINGS)
        self.server = "127.0.0.1:7777"
        self.active = 0
        self.decks: list[dict] = [{"name": "Starter Deck", "cards": [c.id for c in auto_deck(self.collection)]}]

    # ---------------------------------------------------------------- story
    @property
    def next_chapter(self) -> int:
        n = 1
        while n in self.cleared:
            n += 1
        return min(n, len(CHAPTERS))

    def unlocked(self, chapter_id: int) -> bool:
        return chapter_id == 1 or (chapter_id - 1) in self.cleared

    @property
    def complete(self) -> bool:
        return len(self.cleared) >= len(CHAPTERS)

    def clear_chapter(self, ch) -> tuple[list[str], int]:
        """Record a win. Returns (new card ids, coins earned). Replays pay a small
        amount of coins but no cards, so progression can't be farmed."""
        first = ch.id not in self.cleared
        self.cleared.add(ch.id)
        self.wins += 1
        new = []
        if first:
            for cid in ch.rewards:
                self.collection[cid] = self.collection.get(cid, 0) + 1
                new.append(cid)
        coins = economy.story_reward(ch.id, first)
        self.coins += coins
        self.save()
        return new, coins

    def record_loss(self):
        self.losses += 1
        self.save()

    def record_quick_win(self, mode_label: str) -> int:
        coins = economy.QUICK_WIN.get(mode_label, 20)
        self.wins += 1
        self.coins += coins
        self.save()
        return coins

    def reset(self):
        self._reset_fields()
        self.save()

    # ---------------------------------------------------------------- shop
    def buy_pack(self, key: str, rng: Optional[random.Random] = None) -> list[str]:
        pack = economy.PACKS[key]
        if self.coins < pack.price:
            raise ValueError(f"Need {pack.price} coins")
        self.coins -= pack.price
        cards, self.pity = economy.open_pack(pack, rng or random.Random(), self.pity)
        for c in cards:
            self.collection[c] = self.collection.get(c, 0) + 1
        self.packs_opened += 1
        self.save()
        return cards

    def sell_extras(self) -> int:
        ex = economy.extras(self.collection)
        gain = economy.sell_value(ex)
        for c, n in ex.items():
            self.collection[c] -= n
        self.coins += gain
        self.save()
        return gain

    # ---------------------------------------------------------------- decks
    @property
    def deck(self) -> dict:
        return self.decks[self.active]

    def deck_errors(self, i: Optional[int] = None) -> list[str]:
        d = self.decks[self.active if i is None else i]
        return economy.check_deck(d["cards"], self.collection)

    def active_deck_cards(self):
        """Card objects of the active deck, or None if it isn't a legal, owned deck."""
        if self.deck_errors():
            return None
        return [CARDS[c] for c in self.deck["cards"]]

    def set_deck(self, i: int, cards: list[str], name: Optional[str] = None):
        self.decks[i]["cards"] = list(cards)
        if name:
            self.decks[i]["name"] = name[:20]
        self.save()

    def new_deck(self) -> int:
        if len(self.decks) >= MAX_DECKS:
            raise ValueError("Deck slots full")
        self.decks.append({"name": f"Deck {len(self.decks) + 1}", "cards": []})
        self.save()
        return len(self.decks) - 1

    def delete_deck(self, i: int):
        if len(self.decks) <= 1:
            raise ValueError("Keep at least one deck")
        del self.decks[i]
        self.active = min(self.active if self.active < i else max(0, self.active - (1 if self.active >= i else 0)), len(self.decks) - 1)
        self.save()

    def set_active(self, i: int):
        self.active = i
        self.save()

    def auto_fill(self, i: int):
        self.decks[i]["cards"] = [c.id for c in auto_deck(self.collection)]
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
        try:
            self.cleared = {int(x) for x in d.get("cleared", [])}
            col = {k: int(v) for k, v in d.get("collection", {}).items() if k in CARDS and int(v) > 0}
            usable = sum(min(economy.MAX_COPIES, n) for n in col.values())
            self.collection = col if usable >= economy.DECK_SIZE else starter_collection()   # unusable/hand-edited saves
            self.wins, self.losses = int(d.get("wins", 0)), int(d.get("losses", 0))
            self.coins = max(0, int(d.get("coins", START_COINS)))      # v1 saves get the starting coins
            self.player_name = str(d.get("player_name", "Player"))[:16] or "Player"
            self.server = str(d.get("server", self.server))[:80]
            raw = d.get("settings", {}) if isinstance(d.get("settings"), dict) else {}
            for k in ("music", "sfx"):
                try: self.settings[k] = max(0.0, min(1.0, float(raw.get(k, DEFAULT_SETTINGS[k]))))
                except (TypeError, ValueError): pass
            for k in ("fullscreen", "shake"):
                if isinstance(raw.get(k), bool): self.settings[k] = raw[k]
            self.pity = int(d.get("pity", 0)); self.packs_opened = int(d.get("packs_opened", 0))
            decks = []
            for dk in d.get("decks", [])[:MAX_DECKS]:
                decks.append({"name": str(dk.get("name", "Deck"))[:20],
                              "cards": [c for c in dk.get("cards", []) if c in CARDS][:economy.DECK_SIZE]})
            self.decks = decks or [{"name": "Starter Deck", "cards": [c.id for c in auto_deck(self.collection)]}]
            self.active = min(max(0, int(d.get("active", 0))), len(self.decks) - 1)
        except (ValueError, TypeError, AttributeError):
            self._reset_fields()

    def save(self):
        try:
            os.makedirs(os.path.dirname(self.path), exist_ok=True)
            fd, tmp = tempfile.mkstemp(dir=os.path.dirname(self.path))
            with os.fdopen(fd, "w", encoding="utf-8") as f:
                json.dump({"version": VERSION, "cleared": sorted(self.cleared), "collection": self.collection,
                           "wins": self.wins, "losses": self.losses, "coins": self.coins, "pity": self.pity,
                           "packs_opened": self.packs_opened, "active": self.active, "decks": self.decks,
                           "player_name": self.player_name, "server": self.server, "settings": self.settings},
                          f, indent=1)
            os.replace(tmp, self.path)
        except OSError:
            pass
