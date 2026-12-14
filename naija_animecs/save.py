"""Save data: story progress and collection. JSON, written atomically."""
from __future__ import annotations

import json
import os
import tempfile

from .roster import CARDS
from .story import CHAPTERS, starter_collection

VERSION = 1


def default_path() -> str:
    env = os.environ.get("NAIJA_SAVE")
    if env:
        return env
    return os.path.join(os.path.expanduser("~"), ".naija_animecs", "save.json")


class SaveData:
    def __init__(self, path: str | None = None):
        self.path = path or default_path()
        self.cleared: set[int] = set()
        self.collection: dict[str, int] = starter_collection()
        self.wins = 0
        self.losses = 0
        self.load()

    # -- queries
    @property
    def next_chapter(self) -> int:
        """Highest unlocked chapter number (1-based)."""
        n = 1
        while n in self.cleared:
            n += 1
        return min(n, len(CHAPTERS))

    def unlocked(self, chapter_id: int) -> bool:
        return chapter_id == 1 or (chapter_id - 1) in self.cleared

    @property
    def complete(self) -> bool:
        return len(self.cleared) >= len(CHAPTERS)

    # -- mutation
    def clear_chapter(self, ch) -> list[str]:
        """Record a win; returns reward ids that were NEW to the collection
        (replays grant nothing, so progression can't be farmed)."""
        first = ch.id not in self.cleared
        self.cleared.add(ch.id)
        self.wins += 1
        new = []
        if first:
            for cid in ch.rewards:
                self.collection[cid] = self.collection.get(cid, 0) + 1
                new.append(cid)
        self.save()
        return new

    def record_loss(self):
        self.losses += 1
        self.save()

    def reset(self):
        self.cleared, self.collection, self.wins, self.losses = set(), starter_collection(), 0, 0
        self.save()

    # -- io
    def load(self):
        try:
            with open(self.path, encoding="utf-8") as f:
                d = json.load(f)
            self.cleared = {int(x) for x in d.get("cleared", [])}
            col = {k: int(v) for k, v in d.get("collection", {}).items() if k in CARDS and int(v) > 0}
            self.collection = col or starter_collection()
            self.wins, self.losses = int(d.get("wins", 0)), int(d.get("losses", 0))
        except (OSError, ValueError, TypeError):
            pass   # no/corrupt save: start fresh

    def save(self):
        try:
            os.makedirs(os.path.dirname(self.path), exist_ok=True)
            fd, tmp = tempfile.mkstemp(dir=os.path.dirname(self.path))
            with os.fdopen(fd, "w", encoding="utf-8") as f:
                json.dump({"version": VERSION, "cleared": sorted(self.cleared), "collection": self.collection,
                           "wins": self.wins, "losses": self.losses}, f, indent=1)
            os.replace(tmp, self.path)
        except OSError:
            pass
