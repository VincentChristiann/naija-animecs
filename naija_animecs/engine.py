"""Rules engine. Pure logic: no I/O, no rendering. Deterministic given a seed.

Turn structure (per player):
  1. start of turn: +1 max Vibes (cap 10), refill, draw 1, burn ticks,
     cooldowns tick, passive turn-start effects fire.
  2. main phase: deploy cards (cost Vibes) and use moves (one per fighter).
  3. end turn -> next living player.
A player is eliminated when they have no fighters, no hand and no deck.
Game ends when only one team has living players.
"""
from __future__ import annotations

import random
from dataclasses import dataclass, field
from enum import Enum
from typing import Optional

from .cards import Card, Effect, EffectKind as K, Move, Rarity, Target as T
from .roster import CARDS

BOARD_SIZE = 3
MAX_VIBES = 10
HAND_LIMIT = 6
DECK_SIZE = 12
START_HAND = 4
FATIGUE_AFTER_ROUND = 14   # then fighters take 1,2,3.. true damage per own turn


class Mode(Enum):
    DUEL = "1v1"
    TEAMS = "2v2"
    FFA = "free-for-all"


class GameError(Exception):
    """Raised for illegal actions."""


@dataclass
class Fighter:
    uid: int
    card: Card
    owner: int
    hp: int
    shield: int = 0
    atk_bonus: int = 0
    stun: int = 0
    burn_dmg: int = 0
    burn_turns: int = 0
    taunt: int = 0
    buffs: list = field(default_factory=list)   # [amount, turns_left]
    cooldowns: dict = field(default_factory=dict)  # move index -> turns left
    acted: bool = False
    maxhp: int = 0           # 0 -> use card HP (bosses may have more)

    @property
    def name(self) -> str:
        return self.card.name

    @property
    def max_hp(self) -> int:
        return self.maxhp or self.card.hp

    @property
    def atk(self) -> int:
        return self.card.atk + sum(a for a, _ in self.buffs)

    @property
    def defense(self) -> int:
        return self.card.defense

    @property
    def alive(self) -> bool:
        return self.hp > 0


@dataclass
class Player:
    pid: int
    name: str
    team: int
    deck: list[Card]
    hand: list[Card] = field(default_factory=list)
    board: list[Fighter] = field(default_factory=list)
    vibes: int = 0
    max_vibes: int = 0
    is_ai: bool = False
    eliminated: bool = False
    # --- story / boss modifiers ---
    hp_mult: float = 1.0          # multiplies HP of every fighter this player deploys
    bonus_vibes: int = 0          # extra Vibes each turn (on top of max_vibes)
    start_board: list = field(default_factory=list)   # cards already deployed at game start
    ai_style: str = "balanced"    # balanced | aggressive | controller | defender

    def out_of_cards(self) -> bool:
        return not (self.board or self.hand or self.deck)


def build_deck(rng: random.Random, pool: Optional[list[Card]] = None) -> list[Card]:
    """Random legal deck: weighted by rarity, respecting per-rarity limits."""
    pool = pool or list(CARDS.values())
    counts: dict[Rarity, int] = {}
    deck: list[Card] = []
    guard = 0
    while len(deck) < DECK_SIZE and guard < 5000:
        guard += 1
        card = rng.choices(pool, weights=[c.rarity.drop_weight for c in pool])[0]
        if counts.get(card.rarity, 0) >= card.rarity.deck_limit:
            continue
        if sum(1 for c in deck if c.id == card.id) >= 2:
            continue
        counts[card.rarity] = counts.get(card.rarity, 0) + 1
        deck.append(card)
    rng.shuffle(deck)
    return deck


def validate_deck(deck: list[Card]) -> None:
    if len(deck) != DECK_SIZE:
        raise GameError(f"Deck must have {DECK_SIZE} cards, has {len(deck)}")
    for r in Rarity:
        n = sum(1 for c in deck if c.rarity is r)
        if n > r.deck_limit:
            raise GameError(f"Too many {r.value} cards ({n}/{r.deck_limit})")


class Game:
    def __init__(self, players: list[Player], seed: Optional[int] = None):
        if len(players) < 2:
            raise ValueError("need at least 2 players")
        self.rng = random.Random(seed)
        self.players = players
        self.current = 0
        self.turn_no = 0
        self._uid = 0
        self.log: list[str] = []
        self.winner_team: Optional[int] = None
        for p in self.players:
            p.deck = list(p.deck)
            self.rng.shuffle(p.deck)
            for _ in range(START_HAND):
                self._draw(p)
            for card in p.start_board[:BOARD_SIZE]:
                f = self._deploy(p, card)
                f.acted = False
                self._say(f"{p.name} starts with {card.name} on the field!")
        self._start_turn()

    # ---------- construction helpers ----------
    @classmethod
    def new(cls, mode: Mode, names: list[str], ai: list[bool], seed: Optional[int] = None,
            player_deck: Optional[list[Card]] = None) -> "Game":
        need = {Mode.DUEL: 2, Mode.TEAMS: 4, Mode.FFA: 4}[mode]
        if len(names) != need or len(ai) != need:
            raise ValueError(f"{mode.value} needs {need} players")
        rng = random.Random(seed)
        players = []
        for i in range(need):
            team = i % 2 if mode is Mode.TEAMS else i   # 2v2: seats 0,2 vs 1,3
            deck = list(player_deck) if (player_deck and i == 0) else build_deck(rng)
            players.append(Player(i, names[i], team, deck, is_ai=ai[i]))
        return cls(players, seed)

    # ---------- queries ----------
    @property
    def active(self) -> Player:
        return self.players[self.current]

    @property
    def over(self) -> bool:
        return self.winner_team is not None

    def living_players(self) -> list[Player]:
        return [p for p in self.players if not p.eliminated]

    def enemies_of(self, pid: int) -> list[Fighter]:
        team = self.players[pid].team
        return [f for p in self.players if p.team != team and not p.eliminated for f in p.board]

    def allies_of(self, pid: int) -> list[Fighter]:
        team = self.players[pid].team
        return [f for p in self.players if p.team == team and not p.eliminated for f in p.board]

    def valid_targets(self, pid: int, tgt: T) -> list[Fighter]:
        if tgt is T.ENEMY:
            foes = self.enemies_of(pid)
            taunters = [f for f in foes if f.taunt > 0]
            return taunters or foes
        if tgt is T.ALLY:
            return self.allies_of(pid)
        return []

    def find_fighter(self, uid: int) -> Optional[Fighter]:
        for p in self.players:
            for f in p.board:
                if f.uid == uid:
                    return f
        return None

    def can_use(self, f: Fighter, idx: int) -> bool:
        p = self.players[f.owner]
        m = f.card.moves[idx]
        return (not self.over and p is self.active and not f.acted and f.stun <= 0
                and f.cooldowns.get(idx, 0) <= 0 and p.vibes >= m.cost)

    # ---------- actions ----------
    def play_card(self, hand_idx: int) -> Fighter:
        self._ensure_live()
        p = self.active
        if not 0 <= hand_idx < len(p.hand):
            raise GameError("No such card in hand")
        card = p.hand[hand_idx]
        if len(p.board) >= BOARD_SIZE:
            raise GameError("Your board is full")
        if p.vibes < card.cost:
            raise GameError(f"Need {card.cost} Vibes, you have {p.vibes}")
        p.vibes -= card.cost
        p.hand.pop(hand_idx)
        f = self._deploy(p, card)
        self._say(f"{p.name} deploys {card.name} ({card.rarity.value})!")
        for e in card.on_enter:
            self._apply(f, e, None, f"{card.name}'s {card.passive_name}")
        return f

    def _deploy(self, p: Player, card: Card) -> Fighter:
        self._uid += 1
        hp = max(1, round(card.hp * p.hp_mult))
        f = Fighter(self._uid, card, p.pid, hp, maxhp=hp)
        f.acted = True  # summoning sickness: acts next turn
        p.board.append(f)
        return f

    def use_move(self, fighter_uid: int, move_idx: int, target_uid: Optional[int] = None) -> None:
        self._ensure_live()
        f = self.find_fighter(fighter_uid)
        if f is None or f.owner != self.current:
            raise GameError("Not your fighter")
        if not 0 <= move_idx < len(f.card.moves):
            raise GameError("No such move")
        m = f.card.moves[move_idx]
        if f.acted:
            raise GameError(f"{f.name} already acted")
        if f.stun > 0:
            raise GameError(f"{f.name} is stunned")
        if f.cooldowns.get(move_idx, 0) > 0:
            raise GameError(f"{m.name} is on cooldown ({f.cooldowns[move_idx]})")
        p = self.active
        if p.vibes < m.cost:
            raise GameError(f"Need {m.cost} Vibes")
        chosen = None
        if m.needs_choice:
            kinds = {e.target for e in m.effects if e.target in (T.ENEMY, T.ALLY)}
            if len(kinds) > 1:
                raise GameError("Move has ambiguous targets")
            kind = kinds.pop()
            legal = self.valid_targets(p.pid, kind)
            chosen = self.find_fighter(target_uid) if target_uid is not None else None
            if chosen is None or chosen not in legal:
                raise GameError("Illegal target")
        p.vibes -= m.cost
        f.cooldowns[move_idx] = m.cooldown
        f.acted = True
        self._say(f"{f.name} uses {m.name}!")
        for e in m.effects:
            self._apply(f, e, chosen, m.name)
        self._cleanup()

    def end_turn(self) -> None:
        self._ensure_live()
        self._advance()

    # ---------- internals ----------
    def _ensure_live(self):
        if self.over:
            raise GameError("Game is over")

    def _say(self, s: str):
        self.log.append(s)

    def _draw(self, p: Player, n: int = 1):
        for _ in range(n):
            if p.deck and len(p.hand) < HAND_LIMIT:
                p.hand.append(p.deck.pop())

    def _start_turn(self):
        p = self.active
        self.turn_no += 1
        p.max_vibes = min(MAX_VIBES, p.max_vibes + 1)
        p.vibes = min(MAX_VIBES, p.max_vibes + p.bonus_vibes)
        self._draw(p)
        self._say(f"--- Turn {self.turn_no}: {p.name} ({p.vibes} Vibes) ---")
        rnd = (self.turn_no - 1) // len(self.players) + 1
        fatigue = max(0, rnd - FATIGUE_AFTER_ROUND)
        if fatigue and p.board:
            self._say(f"  Hype Fatigue! Fighters take {fatigue} true damage.")
        for f in list(p.board):
            f.acted = False
            if fatigue:
                self._hit(f, fatigue, "Hype Fatigue", true=True)
            for i in list(f.cooldowns):
                f.cooldowns[i] = max(0, f.cooldowns[i] - 1)
            f.buffs = [[a, t - 1] for a, t in f.buffs if t - 1 > 0]
            f.taunt = max(0, f.taunt - 1)
            if f.burn_turns > 0:
                f.burn_turns -= 1
                self._hit(f, f.burn_dmg, f"burn on {f.name}", true=True)
            if f.alive:
                for e in f.card.on_turn_start:
                    self._apply(f, e, None, f"{f.name}'s {f.card.passive_name}")
            if f.stun > 0:
                f.acted = True      # lose this turn's action
                f.stun -= 1
        self._cleanup()

    def _advance(self):
        n = len(self.players)
        for _ in range(n):
            self.current = (self.current + 1) % n
            if not self.players[self.current].eliminated:
                break
        if not self.over:
            self._start_turn()

    def _apply(self, src: Fighter, e: Effect, chosen: Optional[Fighter], label: str):
        owner = self.players[src.owner]
        targets = self._resolve(src, e.target, chosen)
        for t in targets:
            k = e.kind
            if k is K.DAMAGE:
                self._hit(t, max(1, e.amount + src.atk - t.defense), label)
            elif k is K.TRUE_DAMAGE:
                self._hit(t, e.amount, label, true=True)
            elif k is K.DRAIN:
                dealt = self._hit(t, max(1, e.amount + src.atk - t.defense), label)
                self._heal(src, dealt)
            elif k is K.HEAL:
                self._heal(t, e.amount)
            elif k is K.SHIELD:
                t.shield += e.amount
                self._say(f"  {t.name} gains {e.amount} shield")
            elif k is K.BUFF_ATK:
                t.buffs.append([e.amount, e.duration])
                self._say(f"  {t.name} +{e.amount} ATK for {e.duration} turns")
            elif k is K.BURN:
                t.burn_dmg, t.burn_turns = e.amount, max(t.burn_turns, e.duration)
                self._say(f"  {t.name} is burning ({e.amount} x {e.duration})")
            elif k is K.STUN:
                t.stun = max(t.stun, e.duration)
                self._say(f"  {t.name} is stunned for {e.duration}")
            elif k is K.TAUNT:
                t.taunt = e.duration
                self._say(f"  {t.name} taunts the enemy")
            elif k is K.CLEANSE:
                t.burn_turns = 0
                t.stun = 0
                self._say(f"  {t.name} is cleansed")
            elif k is K.ENERGY:
                owner.vibes = min(MAX_VIBES, owner.vibes + e.amount)
                self._say(f"  {owner.name} gains {e.amount} Vibes")
            elif k is K.DRAW:
                self._draw(owner, e.amount)
                self._say(f"  {owner.name} draws {e.amount}")

    def _resolve(self, src: Fighter, tgt: T, chosen: Optional[Fighter]) -> list[Fighter]:
        if tgt is T.SELF:
            return [src]
        if tgt is T.ENEMY or tgt is T.ALLY:
            return [chosen] if chosen and chosen.alive else []
        if tgt is T.ALL_ENEMIES:
            return list(self.enemies_of(src.owner))
        if tgt is T.ALL_ALLIES:
            return list(self.allies_of(src.owner))
        if tgt is T.RANDOM_ENEMY:
            foes = [f for f in self.enemies_of(src.owner) if f.alive]
            return [self.rng.choice(foes)] if foes else []
        return []

    def _hit(self, t: Fighter, amount: int, label: str, true: bool = False) -> int:
        absorbed = 0
        if not true and t.shield > 0:
            absorbed = min(t.shield, amount)
            t.shield -= absorbed
        dmg = amount if true else amount - absorbed
        t.hp -= dmg
        extra = f" ({absorbed} absorbed)" if absorbed else ""
        self._say(f"  {t.name} takes {dmg}{extra} from {label}")
        return dmg

    def _heal(self, t: Fighter, amount: int):
        healed = min(amount, t.max_hp - t.hp)
        t.hp += healed
        self._say(f"  {t.name} heals {healed}")

    def _cleanup(self):
        for p in self.players:
            dead = [f for f in p.board if not f.alive]
            for f in dead:
                p.board.remove(f)
                self._say(f"  >> {f.name} is knocked out!")
            if not p.eliminated and p.out_of_cards():
                p.eliminated = True
                self._say(f"*** {p.name} is eliminated! ***")
        teams = {p.team for p in self.players if not p.eliminated}
        if len(teams) <= 1:
            self.winner_team = next(iter(teams), -1)
            names = ", ".join(p.name for p in self.players if p.team == self.winner_team)
            self._say(f"=== VICTORY: {names} ===")
        elif self.active.eliminated:
            self._advance()


def _int(v, name):
    if isinstance(v, bool) or not isinstance(v, int):
        raise GameError(f"Bad action field: {name}")
    return v


def apply_action(game: Game, act: dict):
    """Apply a serialisable action for the ACTIVE player:
         {"a": "play", "i": hand_index}
         {"a": "move", "f": fighter_uid, "m": move_index, "tg": target_uid_or_None}
         {"a": "end"}
    Raises GameError on anything illegal/malformed. Returns the Fighter involved (or None)."""
    if not isinstance(act, dict):
        raise GameError("Malformed action")
    kind = act.get("a")
    if kind == "play":
        return game.play_card(_int(act.get("i"), "i"))
    if kind == "move":
        tg = act.get("tg")
        uid = _int(act.get("f"), "f")
        game.use_move(uid, _int(act.get("m"), "m"), None if tg is None else _int(tg, "tg"))
        return game.find_fighter(uid)
    if kind == "end":
        game.end_turn()
        return None
    raise GameError("Unknown action")
