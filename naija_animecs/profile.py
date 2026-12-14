"""Player profile: coins, collection, decks, story progress and win/loss stats.

One implementation of the rules, used in three places:
  * `SaveData`      (save.py)          - the local, offline save file
  * `AccountStore`  (net/accounts.py)  - the server's authoritative copy for a logged-in account
  * `RemoteProfile` (net/remote.py)    - the client's mirror of the server copy (mutations are RPCs)
Subclasses override `_changed()` to persist after each mutation."""
from __future__ import annotations

import random
import time
from typing import Optional

from . import economy
from .roster import CARDS
from .story import CHAPTERS, auto_deck, starter_collection

MAX_DECKS = 5
START_COINS = 200
PROFILE_VERSION = 1


class ProfileError(ValueError):
    """A rejected profile operation (message is safe to show to the player)."""


class Profile:
    def __init__(self):
        self._reset_progress()

    def _reset_progress(self):
        self.cleared: set[int] = set()
        self.collection: dict[str, int] = starter_collection()
        self.wins = 0
        self.losses = 0
        self.coins = START_COINS
        self.pity = 0
        self.packs_opened = 0
        self.active = 0
        self.decks: list[dict] = [{"name": "Starter Deck", "cards": [c.id for c in auto_deck(self.collection)]}]
        self.earn_day = 0          # YYYYMMDD of the last capped earning ...
        self.earn_today = 0        # ... and how many capped coins were earned that day

    def _changed(self):            # persistence hook
        pass

    # ---------------------------------------------------------------- (de)serialisation
    def to_dict(self) -> dict:
        return {"version": PROFILE_VERSION, "cleared": sorted(self.cleared), "collection": self.collection,
                "wins": self.wins, "losses": self.losses, "coins": self.coins, "pity": self.pity,
                "packs_opened": self.packs_opened, "active": self.active, "decks": self.decks,
                "earn_day": self.earn_day, "earn_today": self.earn_today}

    def apply(self, d: dict):
        """Load (and sanitise) a dict from disk, the database or the network. Never trusts its shape."""
        try:
            cleared = {int(x) for x in d.get("cleared", [])}
            col = {k: int(v) for k, v in d.get("collection", {}).items() if k in CARDS and int(v) > 0}
            usable = sum(min(economy.MAX_COPIES, n) for n in col.values())
            if usable < economy.DECK_SIZE:          # unusable / hand-edited -> starter collection
                col = starter_collection()
            wins, losses = max(0, int(d.get("wins", 0))), max(0, int(d.get("losses", 0)))
            coins = max(0, int(d.get("coins", START_COINS)))
            pity, packs = max(0, int(d.get("pity", 0))), max(0, int(d.get("packs_opened", 0)))
            decks = []
            for dk in d.get("decks", [])[:MAX_DECKS]:
                decks.append({"name": str(dk.get("name", "Deck"))[:20],
                              "cards": [c for c in dk.get("cards", []) if c in CARDS][:economy.DECK_SIZE]})
            if not decks:
                decks = [{"name": "Starter Deck", "cards": [c.id for c in auto_deck(col)]}]
            active = min(max(0, int(d.get("active", 0))), len(decks) - 1)
            earn_day, earn_today = max(0, int(d.get("earn_day", 0))), max(0, int(d.get("earn_today", 0)))
        except (ValueError, TypeError, AttributeError):
            self._reset_progress()
            return
        self.cleared, self.collection, self.wins, self.losses, self.coins = cleared, col, wins, losses, coins
        self.pity, self.packs_opened, self.decks, self.active = pity, packs, decks, active
        self.earn_day, self.earn_today = earn_day, earn_today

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

    # ---------------------------------------------------------------- earning
    @staticmethod
    def _today() -> int:
        return int(time.strftime("%Y%m%d", time.gmtime()))

    def _earn(self, amount: int, cap: Optional[int]) -> int:
        """Add coins from a repeatable source. `cap` is the daily limit for such coins (None = unlimited).
        Returns the amount actually granted."""
        if cap is not None:
            today = self._today()
            if self.earn_day != today:
                self.earn_day, self.earn_today = today, 0
            amount = max(0, min(amount, cap - self.earn_today))
            self.earn_today += amount
        self.coins += amount
        return amount

    def clear_chapter(self, ch, cap: Optional[int] = None) -> tuple[list[str], int]:
        """Record a win. Returns (new card ids, coins earned). The first clear pays a bonus and unlocks cards
        (not capped); replays pay a little (capped) and no cards, so progression can't be farmed."""
        first = ch.id not in self.cleared
        self.cleared.add(ch.id)
        self.wins += 1
        new = []
        if first:
            for cid in ch.rewards:
                self.collection[cid] = self.collection.get(cid, 0) + 1
                new.append(cid)
            coins = economy.story_reward(ch.id, True)
            self.coins += coins
        else:
            coins = self._earn(economy.story_reward(ch.id, False), cap)
        self._changed()
        return new, coins

    def record_loss(self):
        self.losses += 1
        self._changed()

    def record_quick_win(self, mode_label: str, cap: Optional[int] = None) -> int:
        self.wins += 1
        coins = self._earn(economy.QUICK_WIN.get(mode_label, 20), cap)
        self._changed()
        return coins

    # ---------------------------------------------------------------- shop
    def buy_pack(self, key: str, rng: Optional[random.Random] = None) -> list[str]:
        pack = economy.PACKS.get(key)
        if pack is None:
            raise ProfileError("Unknown pack")
        if self.coins < pack.price:
            raise ProfileError(f"Need {pack.price} coins")
        self.coins -= pack.price
        cards, self.pity = economy.open_pack(pack, rng or random.Random(), self.pity)
        for c in cards:
            self.collection[c] = self.collection.get(c, 0) + 1
        self.packs_opened += 1
        self._changed()
        return cards

    def sell_extras(self) -> int:
        ex = economy.extras(self.collection)
        gain = economy.sell_value(ex)
        for c, n in ex.items():
            self.collection[c] -= n
        self.coins += gain
        self._changed()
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

    def _check_slot(self, i):
        if isinstance(i, bool) or not isinstance(i, int) or not 0 <= i < len(self.decks):
            raise ProfileError("No such deck")

    def set_deck(self, i: int, cards: list[str], name: Optional[str] = None, strict: bool = False):
        """Replace a deck's contents. Partial decks are fine while editing. Cards must exist and the deck-size
        limit holds; with `strict` (the server) the copy limit and ownership are enforced too, so a client can
        never put a card it doesn't own into a saved deck."""
        self._check_slot(i)
        if not isinstance(cards, list) or not all(isinstance(c, str) for c in cards):
            raise ProfileError("Deck must be a list of card ids")
        if len(cards) > economy.DECK_SIZE:
            raise ProfileError(f"A deck holds at most {economy.DECK_SIZE} cards")
        counts: dict[str, int] = {}
        for c in cards:
            if c not in CARDS:
                raise ProfileError("Unknown card")
            counts[c] = counts.get(c, 0) + 1
            if not strict:
                continue
            if counts[c] > economy.MAX_COPIES:
                raise ProfileError(f"Max {economy.MAX_COPIES} copies of {CARDS[c].name}")
            if counts[c] > self.collection.get(c, 0):
                raise ProfileError(f"You don't own enough copies of {CARDS[c].name}")
        self.decks[i]["cards"] = list(cards)
        if isinstance(name, str) and name.strip():
            self.decks[i]["name"] = "".join(ch for ch in name if ch.isprintable()).strip()[:20] or self.decks[i]["name"]
        self._changed()

    def new_deck(self) -> int:
        if len(self.decks) >= MAX_DECKS:
            raise ProfileError("Deck slots full")
        self.decks.append({"name": f"Deck {len(self.decks) + 1}", "cards": []})
        self._changed()
        return len(self.decks) - 1

    def delete_deck(self, i: int):
        self._check_slot(i)
        if len(self.decks) <= 1:
            raise ProfileError("Keep at least one deck")
        del self.decks[i]
        self.active = min(self.active if self.active < i else max(0, self.active - (1 if self.active >= i else 0)), len(self.decks) - 1)
        self._changed()

    def set_active(self, i: int, require_legal: bool = False):
        self._check_slot(i)
        if require_legal:
            errs = self.deck_errors(i)
            if errs:
                raise ProfileError(errs[0])
        self.active = i
        self._changed()

    def auto_fill(self, i: int):
        self._check_slot(i)
        self.decks[i]["cards"] = [c.id for c in auto_deck(self.collection)]
        self._changed()
