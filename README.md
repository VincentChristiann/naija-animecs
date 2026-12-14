# Naija Animecs

Collectible card battler: anime-styled characters inspired by Naija culture and celebrity archetypes.
Rarities: **Common, Rare, Epic, Unique, Legendary**. Modes: **1v1, 2v2, free-for-all** (story mode, online play coming).

Language: Python 3.11+. The rules engine (`naija_animecs/engine.py`) has no I/O so the terminal client,
the pygame client, the AI, story mode and the online server all share it.

## Play (terminal)
    python -m naija_animecs --mode 1v1      # or 2v2 / free-for-all
    python -m naija_animecs --mode free-for-all --watch   # bots only
## Test
    python -m unittest discover -s tests

## Rules
- Each player has a 12-card deck, starts with 4 cards, draws 1 per turn.
- Vibes (energy): +1 max per turn, cap 10. Deploy cards (cost) and use moves (cost, cooldown).
- Board holds 3 fighters; each acts once per turn; new fighters act next turn.
- Damage = move power + ATK - DEF (min 1); shield absorbs first. Status: stun, burn, taunt, buffs.
- Epic+ cards have passives. A player is out when they have no fighters, hand, or deck.
- Hype Fatigue: after round 14 all fighters take escalating true damage (ends stalemates).
- 2v2: seats 0&2 vs 1&3. Last team standing wins.

## Roadmap
1. Core engine + terminal  (done)  2. Pygame client  3. Story mode  4. Collection/packs/deck builder
5. Online multiplayer  6. Art/sound/polish/packaging
