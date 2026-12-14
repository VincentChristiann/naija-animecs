"""ClientGame: a read-only mirror of the server's game, rebuilt from `view_of` snapshots.

It subclasses the real engine Game so the UI can reuse valid_targets / can_use / enemies_of etc.
unchanged, but never mutates rules state itself: all changes arrive from the server."""
from __future__ import annotations

import random

from ..engine import Fighter, Game, Player
from ..roster import CARDS


class ClientGame(Game):
    def __init__(self):                     # deliberately skips Game.__init__ (no decks/RNG setup)
        self.rng = random.Random(0)
        self.players: list[Player] = []
        self.current = 0
        self.turn_no = 0
        self._uid = 0
        self.log: list[str] = []
        self.winner_team = None

    def apply(self, view: dict, new_log: list[str] | None = None):
        self.turn_no = view["turn"]
        self.current = view["active"]
        self.winner_team = view["winner"]
        players = []
        for pv in view["players"]:
            hand = [CARDS[c] for c in pv["hand"]] if pv["hand"] is not None else [None] * pv["hand_n"]
            p = Player(pv["pid"], pv["name"], pv["team"], [None] * pv["deck"], hand=hand,
                       vibes=pv["vibes"], max_vibes=pv["max_vibes"], is_ai=pv["ai"], eliminated=pv["out"])
            for fv in pv["board"]:
                f = Fighter(fv["uid"], CARDS[fv["card"]], fv["owner"], fv["hp"], shield=fv["shield"],
                            stun=fv["stun"], burn_dmg=fv["burn_dmg"], burn_turns=fv["burn_turns"],
                            taunt=fv["taunt"], buffs=[list(b) for b in fv["buffs"]],
                            cooldowns={int(k): v for k, v in fv["cd"].items()}, acted=fv["acted"], maxhp=fv["maxhp"])
                p.board.append(f)
            players.append(p)
        self.players = players
        if new_log:
            self.log.extend(new_log)
