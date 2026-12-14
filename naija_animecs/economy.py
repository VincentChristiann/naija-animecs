"""Coins, card packs, selling extras and deck rules for owned collections."""
from __future__ import annotations

import random
from dataclasses import dataclass

from .cards import Rarity
from .engine import DECK_SIZE
from .roster import CARDS, by_rarity

COIN = "N"          # shown as a Naira-style glyph in the UI ("₦" isn't in every font)
MAX_COPIES = 2       # per card in a deck

# ---------------------------------------------------------------- earning
STORY_FIRST_CLEAR = 150      # + 25 per chapter number
STORY_REPLAY = 30
QUICK_WIN = {"1v1": 20, "2v2": 30, "free-for-all": 40}
SELL_VALUE = {Rarity.COMMON: 5, Rarity.RARE: 20, Rarity.EPIC: 60, Rarity.UNIQUE: 150, Rarity.LEGENDARY: 400}


def story_reward(chapter_id: int, first_clear: bool) -> int:
    return STORY_FIRST_CLEAR + 25 * chapter_id if first_clear else STORY_REPLAY


# ---------------------------------------------------------------- packs
@dataclass(frozen=True)
class PackType:
    key: str
    name: str
    price: int
    size: int
    weights: dict          # Rarity -> weight
    min_rarity: Rarity     # at least one card of this rarity or better
    blurb: str


PACKS = {
    "street": PackType("street", "Street Pack", 100, 5,
                       {Rarity.COMMON: 60, Rarity.RARE: 25, Rarity.EPIC: 10, Rarity.UNIQUE: 4, Rarity.LEGENDARY: 1},
                       Rarity.RARE, "5 cards. At least 1 Rare or better."),
    "legend": PackType("legend", "Legend Pack", 400, 5,
                       {Rarity.COMMON: 0, Rarity.RARE: 50, Rarity.EPIC: 33, Rarity.UNIQUE: 13, Rarity.LEGENDARY: 4},
                       Rarity.EPIC, "5 cards. Rare or better only, at least 1 Epic+."),
}
PITY_EVERY = 10    # every Nth Street Pack is guaranteed an Epic or better


def _pull(rng: random.Random, weights: dict, minimum: Rarity | None = None) -> str:
    rars = [r for r in Rarity if weights.get(r, 0) > 0 and (minimum is None or r.order >= minimum.order)]
    r = rng.choices(rars, weights=[weights[x] for x in rars])[0]
    return rng.choice(by_rarity(r)).id


def open_pack(pack: PackType, rng: random.Random, pity_counter: int = 0) -> tuple[list[str], int]:
    """Roll a pack. Returns (card ids, new pity counter). Pity only applies to the Street Pack:
    the counter increments each pack and the PITY_EVERY-th guarantees an Epic+; it resets on any
    natural Epic+ pull. Cards are returned sorted weakest->best so the reveal builds up."""
    cards = [_pull(rng, pack.weights) for _ in range(pack.size)]
    need_min = lambda r: any(CARDS[c].rarity.order >= r.order for c in cards)
    if not need_min(pack.min_rarity):          # guarantee the pack's floor
        i = min(range(len(cards)), key=lambda k: CARDS[cards[k]].rarity.order)
        cards[i] = _pull(rng, pack.weights, pack.min_rarity)
    pity = pity_counter
    if pack.key == "street":
        pity += 1
        if pity >= PITY_EVERY and not need_min(Rarity.EPIC):
            i = min(range(len(cards)), key=lambda k: CARDS[cards[k]].rarity.order)
            cards[i] = _pull(rng, pack.weights, Rarity.EPIC)
        if need_min(Rarity.EPIC):
            pity = 0
    cards.sort(key=lambda c: (CARDS[c].rarity.order, c))
    return cards, pity


# ---------------------------------------------------------------- collection helpers
def extras(collection: dict[str, int]) -> dict[str, int]:
    """Copies beyond what a deck can use (MAX_COPIES per card) -> sellable."""
    return {c: n - MAX_COPIES for c, n in collection.items() if n > MAX_COPIES and c in CARDS}


def sell_value(extra_map: dict[str, int]) -> int:
    return sum(SELL_VALUE[CARDS[c].rarity] * n for c, n in extra_map.items())


def check_deck(ids: list[str], collection: dict[str, int]) -> list[str]:
    """Return a list of human-readable problems (empty == legal and fully owned)."""
    errs = []
    if len(ids) != DECK_SIZE:
        errs.append(f"Needs {DECK_SIZE} cards ({len(ids)}/{DECK_SIZE})")
    counts: dict[str, int] = {}
    for c in ids:
        counts[c] = counts.get(c, 0) + 1
    for c, n in counts.items():
        if c not in CARDS:
            errs.append(f"Unknown card {c}")
            continue
        if n > MAX_COPIES:
            errs.append(f"Max {MAX_COPIES} copies of {CARDS[c].name}")
        if n > collection.get(c, 0):
            errs.append(f"You only own {collection.get(c, 0)} x {CARDS[c].name}")
    for r in Rarity:
        n = sum(k for c, k in counts.items() if c in CARDS and CARDS[c].rarity is r)
        if n > r.deck_limit:
            errs.append(f"Too many {r.value} cards ({n}/{r.deck_limit})")
    return errs
