"""Core card data model: rarities, effects, moves, cards."""
from __future__ import annotations

from dataclasses import dataclass, field
from enum import Enum


class Rarity(Enum):
    COMMON = "Common"
    RARE = "Rare"
    EPIC = "Epic"
    UNIQUE = "Unique"
    LEGENDARY = "Legendary"

    @property
    def order(self) -> int:
        return list(Rarity).index(self)

    @property
    def drop_weight(self) -> int:
        return {"Common": 60, "Rare": 25, "Epic": 10, "Unique": 4, "Legendary": 1}[self.value]

    @property
    def deck_limit(self) -> int:
        """Max copies of one rarity tier allowed in a 12-card deck."""
        return {"Common": 12, "Rare": 6, "Epic": 3, "Unique": 2, "Legendary": 1}[self.value]


class EffectKind(Enum):
    DAMAGE = "damage"        # amount + attacker ATK - target DEF
    TRUE_DAMAGE = "true"     # ignores DEF and shield
    HEAL = "heal"
    SHIELD = "shield"        # absorbs damage
    BUFF_ATK = "buff_atk"    # +amount ATK for `duration` turns
    BURN = "burn"            # amount damage at start of owner's turn, `duration` turns
    STUN = "stun"            # skip next action, `duration` turns
    DRAIN = "drain"          # damage, heal attacker for dealt amount
    ENERGY = "energy"        # gain Vibes
    DRAW = "draw"            # draw cards
    CLEANSE = "cleanse"      # remove burn / stun
    TAUNT = "taunt"          # enemies must target this fighter for `duration` turns


class Target(Enum):
    ENEMY = "enemy"              # choose one enemy fighter
    ALL_ENEMIES = "all_enemies"
    RANDOM_ENEMY = "random_enemy"
    ALLY = "ally"                # choose one ally (may be self)
    ALL_ALLIES = "all_allies"
    SELF = "self"


@dataclass(frozen=True)
class Effect:
    kind: EffectKind
    amount: int = 0
    target: Target = Target.ENEMY
    duration: int = 0


@dataclass(frozen=True)
class Move:
    name: str
    description: str
    effects: tuple[Effect, ...]
    cost: int = 0        # Vibes (energy) to use
    cooldown: int = 0    # turns before reuse

    @property
    def primary_target(self) -> Target:
        return self.effects[0].target

    @property
    def needs_choice(self) -> bool:
        return any(e.target in (Target.ENEMY, Target.ALLY) for e in self.effects)


@dataclass(frozen=True)
class Card:
    id: str
    name: str
    title: str
    rarity: Rarity
    archetype: str        # e.g. "Afrobeats Star", "Comedian"
    element: str          # flavour/colour theme used by the UI
    cost: int             # Vibes to deploy
    hp: int
    atk: int
    defense: int
    moves: tuple[Move, ...]
    passive_name: str = ""
    passive_desc: str = ""
    on_enter: tuple[Effect, ...] = ()        # passive: when deployed
    on_turn_start: tuple[Effect, ...] = ()   # passive: each own turn start
    lore: str = ""

    def __post_init__(self):
        if not self.moves:
            raise ValueError(f"{self.id}: card needs at least one move")
