"""Terminal client: play against bots in 1v1, 2v2 or free-for-all."""
from __future__ import annotations

import argparse
import sys

from . import ai
from .cards import Target as T
from .engine import Game, GameError, Mode, Fighter

RARITY_TAG = {"Common": "C", "Rare": "R", "Epic": "E", "Unique": "U", "Legendary": "L"}


def fighter_line(f: Fighter) -> str:
    st = []
    if f.shield: st.append(f"sh{f.shield}")
    if f.stun: st.append("STUN")
    if f.burn_turns: st.append(f"burn{f.burn_dmg}x{f.burn_turns}")
    if f.taunt: st.append("TAUNT")
    if f.acted: st.append("done")
    return (f"[{RARITY_TAG[f.card.rarity.value]}] {f.name:<17} HP {f.hp:>2}/{f.max_hp:<2} "
            f"ATK {f.atk} DEF {f.defense} {' '.join(st)}")


def show(game: Game, me: int) -> None:
    print()
    for p in game.players:
        tag = "YOU" if p.pid == me else ("ally" if p.team == game.players[me].team else "foe")
        mark = ">" if p is game.active else " "
        dead = " (OUT)" if p.eliminated else ""
        print(f"{mark} P{p.pid} {p.name} [{tag}] team {p.team} | deck {len(p.deck)} hand {len(p.hand)}{dead}")
        for f in p.board:
            print(f"     #{f.uid} {fighter_line(f)}")
    p = game.players[me]
    print(f"\nVibes: {p.vibes}/{p.max_vibes}")
    for i, c in enumerate(p.hand):
        print(f"  hand {i}: {c.name} ({c.rarity.value}, cost {c.cost}) HP{c.hp} ATK{c.atk} DEF{c.defense}"
              + (f"  *{c.passive_name}: {c.passive_desc}" if c.passive_name else ""))


def pick_target(game: Game, pid: int, kind: T) -> int | None:
    ts = game.valid_targets(pid, kind)
    for f in ts:
        print(f"   target #{f.uid}: {f.name} (HP {f.hp})")
    raw = input("   target uid> ").strip()
    return int(raw) if raw.isdigit() else None


def human_turn(game: Game) -> None:
    me = game.active.pid
    while not game.over and game.active.pid == me:
        show(game, me)
        print("\ncommands: play <hand#> | moves <uid> | use <uid> <move#> | end | log | quit")
        parts = input("> ").strip().split()
        if not parts:
            continue
        cmd = parts[0]
        try:
            if cmd == "play":
                game.play_card(int(parts[1]))
            elif cmd == "moves":
                f = game.find_fighter(int(parts[1]))
                for i, m in enumerate(f.card.moves):
                    print(f"  {i}: {m.name} (cost {m.cost}, cd {m.cooldown}, now {f.cooldowns.get(i, 0)}) - {m.description}")
            elif cmd == "use":
                f = game.find_fighter(int(parts[1]))
                m = f.card.moves[int(parts[2])]
                tgt = None
                if m.needs_choice:
                    kind = next(e.target for e in m.effects if e.target in (T.ENEMY, T.ALLY))
                    tgt = pick_target(game, me, kind)
                n = len(game.log)
                game.use_move(f.uid, int(parts[2]), tgt)
                print("\n".join(game.log[n:]))
            elif cmd == "end":
                game.end_turn()
            elif cmd == "log":
                print("\n".join(game.log[-15:]))
            elif cmd == "quit":
                sys.exit(0)
        except (GameError, ValueError, IndexError, AttributeError) as e:
            print(f"!! {e}")


def main(argv=None) -> None:
    ap = argparse.ArgumentParser(description="Naija Animecs (terminal)")
    ap.add_argument("--mode", choices=[m.value for m in Mode], default="1v1")
    ap.add_argument("--seed", type=int)
    ap.add_argument("--watch", action="store_true", help="bots only")
    a = ap.parse_args(argv)
    mode = Mode(a.mode)
    n = 2 if mode is Mode.DUEL else 4
    names = ["You"] + [f"Bot{i}" for i in range(1, n)]
    flags = [a.watch] + [True] * (n - 1)
    game = Game.new(mode, names, flags, a.seed)
    while not game.over:
        if game.active.is_ai:
            n0 = len(game.log)
            ai.take_turn(game)
            print("\n".join(game.log[n0:]))
        else:
            human_turn(game)
    print("\n".join(game.log[-3:]))


if __name__ == "__main__":
    main()
