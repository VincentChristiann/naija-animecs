"""Heuristic AI. Picks actions for the active player; used for bots and story foes."""
from __future__ import annotations

from .cards import EffectKind as K, Target as T
from .engine import BOARD_SIZE, Fighter, Game, GameError, apply_action


# per-style multipliers on kinds of effects
STYLES = {
    "balanced": {},
    "aggressive": {"dmg": 1.3, "heal": 0.6, "shield": 0.6},
    "controller": {"stun": 1.6, "burn": 1.4, "dmg": 0.9},
    "defender": {"heal": 1.5, "shield": 1.8, "dmg": 0.85},
}


def _score(game: Game, f: Fighter, idx: int, target: Fighter | None) -> float:
    w = STYLES.get(game.players[f.owner].ai_style, {})
    m = f.card.moves[idx]
    s = 0.0
    for e in m.effects:
        foes = game.enemies_of(f.owner)
        allies = game.allies_of(f.owner)
        s0 = s
        if e.kind in (K.DAMAGE, K.TRUE_DAMAGE, K.DRAIN):
            dmg = e.amount + (f.atk if e.kind is not K.TRUE_DAMAGE else 0)
            if e.target is T.ENEMY and target:
                d = max(1, dmg - (target.defense if e.kind is not K.TRUE_DAMAGE else 0))
                s += d + (15 if d >= target.hp + target.shield else 0)
            elif e.target in (T.ALL_ENEMIES, T.RANDOM_ENEMY):
                s += dmg * (len(foes) if e.target is T.ALL_ENEMIES else 1) * 0.9
        elif e.kind is K.HEAL:
            tgts = [target] if (e.target is T.ALLY and target) else (allies if e.target is T.ALL_ALLIES else [f])
            s += sum(min(e.amount, t.max_hp - t.hp) for t in tgts) * 0.8
        elif e.kind is K.SHIELD:
            s += e.amount * 0.4 * (len(allies) if e.target is T.ALL_ALLIES else 1)
        elif e.kind is K.STUN:
            s += 7 * (len(foes) if e.target is T.ALL_ENEMIES else 1)
        elif e.kind is K.BURN:
            s += e.amount * e.duration * (len(foes) if e.target is T.ALL_ENEMIES else 1) * 0.8
        elif e.kind is K.BUFF_ATK:
            s += e.amount * e.duration * 0.8 * (len(allies) if e.target is T.ALL_ALLIES else 1)
        elif e.kind in (K.ENERGY, K.DRAW):
            s += 2.5 * e.amount
        elif e.kind is K.TAUNT:
            s += 2
        key = {K.DAMAGE: "dmg", K.TRUE_DAMAGE: "dmg", K.DRAIN: "dmg", K.HEAL: "heal", K.SHIELD: "shield",
               K.STUN: "stun", K.BURN: "burn"}.get(e.kind)
        if key in w:
            s = s0 + (s - s0) * w[key]
    return s - m.cost * 0.3


def next_action(game: Game) -> dict:
    """Pick the single best next action for the active player (see engine.apply_action)."""
    p = game.active
    if len(p.board) < BOARD_SIZE:
        options = [(c.cost, c.rarity.order, i) for i, c in enumerate(p.hand) if c.cost <= p.vibes]
        if options:
            return {"a": "play", "i": max(options)[2]}
    for f in p.board:
        if f.acted or not f.alive:
            continue
        best = None
        for idx, m in enumerate(f.card.moves):
            if not game.can_use(f, idx):
                continue
            if m.needs_choice:
                kind = next(e.target for e in m.effects if e.target in (T.ENEMY, T.ALLY))
                cands = game.valid_targets(p.pid, kind)
            else:
                cands = [None]
            for t in cands:
                if kind_is_ally_pointless(m, t):
                    continue
                sc = _score(game, f, idx, t)
                if best is None or sc > best[0]:
                    best = (sc, idx, t)
        if best and best[0] > 0:
            return {"a": "move", "f": f.uid, "m": best[1], "tg": best[2].uid if best[2] else None}
    return {"a": "end"}


def turn_steps(game: Game):
    """Generator: performs the active player's turn one action at a time,
    yielding (kind, fighter) after each so a UI can animate. Ends the turn when exhausted."""
    for _ in range(40):          # safety valve; a turn never needs this many actions
        act = next_action(game)
        if act["a"] == "end" or game.over:
            break
        try:
            f = apply_action(game, act)
        except GameError:
            break
        yield (act["a"], f)
        if game.over:
            return
    if not game.over:
        game.end_turn()


def take_turn(game: Game) -> None:
    """Play a full turn for the active player (then end it)."""
    for _ in turn_steps(game):
        pass


def kind_is_ally_pointless(move, target) -> bool:
    """Skip healing a full-health ally."""
    if target is None:
        return False
    first = move.effects[0]
    return first.kind is K.HEAL and target.hp >= target.max_hp
