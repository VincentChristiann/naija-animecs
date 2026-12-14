"""Wire protocol: newline-delimited JSON over TCP.

Client -> server                                   Server -> client
  hello {name, v, token?}                            welcome {v, you, auth, account, accounts, register, require}
  register {username, password}                      auth {username, token, profile}
  login {username, password}                         auth {username, token, profile}
  passwd {old, new}                                  auth {...}   (signs out every other session)
  logout {}                                          loggedout {reason}
  delete_account {password}                          loggedout {reason}
  profile {}                                         profile {profile}
  buy_pack {pack}                                    pack {cards, profile}
  sell_extras {}                                     sold {coins, profile}
  deck_set {i, cards, name?} deck_new {}             profile {profile}
  deck_delete {i} deck_active {i} deck_auto {i}      profile {profile}
  story_start {chapter}      (account only)          start {...}  then rewards {...}
  create_room {mode, deck}                           room {code, mode, host, seats:[...], you}
  join_room {code, deck}                             queue {mode, have, need}
  quick_match {mode, deck}                           start {seat, view, log, turn_secs}
  queue_bots            (start now vs bots)          state {view, log, src, by, act, left}
  cancel_queue                                       over {view, log, winner, you_won}
  start {fill_bots}     (host only)                  left {reason}
  action {a, ...}       (see engine.apply_action; move targets use key 'tg')    error {msg}
  leave                                              notice {msg}
  ping                                               pong
                                                     rewards {won, coins, new, chapter?, first?, profile}  (after `over`)
With an account the server ignores any `deck` field and uses the account's saved active deck.
Modes are the strings "1v1", "2v2", "free-for-all".
"""
from __future__ import annotations

import json

from ..engine import Game, Mode

PROTOCOL = 2
MAX_LINE = 64 * 1024
MODES = {m.value: m for m in Mode}
SEATS = {Mode.DUEL: 2, Mode.TEAMS: 4, Mode.FFA: 4}


class ProtocolError(Exception):
    pass


def encode(msg: dict) -> bytes:
    return (json.dumps(msg, separators=(",", ":")) + "\n").encode("utf-8")


def decode(line: bytes) -> dict:
    if len(line) > MAX_LINE:
        raise ProtocolError("line too long")
    try:
        msg = json.loads(line.decode("utf-8"))
    except (ValueError, UnicodeDecodeError):
        raise ProtocolError("invalid json")
    if not isinstance(msg, dict) or not isinstance(msg.get("t"), str):
        raise ProtocolError("message needs a string 't' field")
    return msg


def clean_name(raw, fallback="Player") -> str:
    if not isinstance(raw, str):
        return fallback
    name = "".join(ch for ch in raw if ch.isprintable()).strip()[:16]
    return name or fallback


def view_of(game: Game, viewer: int) -> dict:
    """Snapshot of the game as seen by seat `viewer`: only your own hand is revealed;
    opponents' hands and all decks are reduced to counts."""
    players = []
    for p in game.players:
        players.append({
            "pid": p.pid, "name": p.name, "team": p.team, "ai": p.is_ai,
            "vibes": p.vibes, "max_vibes": p.max_vibes, "deck": len(p.deck),
            "hand_n": len(p.hand), "hand": [c.id for c in p.hand] if p.pid == viewer else None,
            "out": p.eliminated,
            "board": [{
                "uid": f.uid, "card": f.card.id, "owner": f.owner, "hp": f.hp, "maxhp": f.max_hp,
                "shield": f.shield, "stun": f.stun, "burn_dmg": f.burn_dmg, "burn_turns": f.burn_turns,
                "taunt": f.taunt, "buffs": f.buffs, "cd": {str(k): v for k, v in f.cooldowns.items() if v},
                "acted": f.acted} for f in p.board],
        })
    return {"turn": game.turn_no, "active": game.current, "winner": game.winner_team, "players": players}
