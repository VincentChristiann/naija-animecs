"""Story difficulty curve: a bot pilots the story auto-deck through every chapter.
Usage: python tools/balance.py [games_per_chapter]"""
import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
from naija_animecs import ai
from naija_animecs.story import CHAPTERS, auto_deck, build_game, starter_collection

N = int(sys.argv[1]) if len(sys.argv) > 1 else 150
col = starter_collection()
for ch in CHAPTERS:
    w = 0
    for s in range(N):
        g = build_game(ch, col, s)
        g.players[0].is_ai = True
        k = 0
        while not g.over and k < 800:
            ai.take_turn(g); k += 1
        w += g.winner_team == 0
    print(f"ch{ch.id} {ch.title:<22}{ch.mode.value:<13} bot-win {w / N:4.0%}")
    for r in ch.rewards:
        col[r] = col.get(r, 0) + 1
