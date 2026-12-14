# Naija Animecs

Collectible card battler: anime-styled characters inspired by Naija culture and celebrity archetypes.
Rarities: **Common, Rare, Epic, Unique, Legendary**. Modes: **1v1, 2v2, free-for-all** ; **Story Mode** (8 chapters). Online play coming.

Language: Python 3.11+. The rules engine (`naija_animecs/engine.py`) has no I/O so the terminal client,
the pygame client, the AI, story mode and the online server all share it.

## Play
    pip install -r requirements.txt
    python -m naija_animecs                     # graphical client (pygame)
    python -m naija_animecs --cli --mode 2v2    # terminal version (1v1 / 2v2 / free-for-all)

Controls: click a hand card to deploy it, click your fighter then a move, then click a target.
Right-click/Esc cancels, Space ends your turn. Hover a fighter to see its full card.

Card art is generated procedurally (naija_animecs/client/art.py). To use real illustrations,
drop `assets/cards/<card_id>.png` (any size, ~4:3) and it is picked up automatically.
## Story mode
Play as Tunde through 8 chapters across Lagos, Ibadan, Abeokuta, Abuja and Eko Atlantic. You start with a
fixed 12-card starter deck; every first-time chapter win unlocks new cards, and the game auto-builds your
strongest legal deck. Chapters use all three modes (1v1, a 2v2 with an AI partner, a free-for-all) and
include two bosses (extra HP / Vibes). Progress saves to `~/.naija_animecs/save.json` (override with `NAIJA_SAVE`).
Replays give no rewards. Re-check difficulty after balance changes: `python tools/balance.py`.

## Collection, packs & decks
One collection and coin balance are shared by every mode. Earn coins by winning (story chapters pay most; a first
clear also unlocks cards), then buy **Street Packs** (N100, 5 cards, 1+ Rare; every 10th pack guarantees an Epic+)
or **Legend Packs** (N400, Rare or better, 1+ Epic). Extra copies beyond 2 can be sold. The deck builder has 5
deck slots with live legality checks (12 cards, max 2 copies, rarity caps); the **active deck** is used for Story
and quick battles. Left-click a card to add it, right-click to remove it.

## Online multiplayer
Stdlib-only TCP protocol (newline-delimited JSON, see `naija_animecs/net/protocol.py`). The **server is
authoritative**: it owns the game, validates every action with the real engine, and sends each player a view
where opponents' hands are hidden. Modes: 1v1, 2v2, free-for-all; quick-match queues, private 4-letter room codes,
optional bots to fill empty seats, a 60 s turn timer, and a bot takes over if you disconnect or go AFK.

Two ways to play:
- **Host from the game:** Online Play -> *Start hosting on this PC*. Friends on your LAN connect to the address it
  shows. For the internet, forward TCP port 7777 on your router.
- **Dedicated server** (VPS/always-on box, no display needed):

      python -m naija_animecs.net.server --host 0.0.0.0 --port 7777

  Players type `your-host:7777` in Online Play. Open TCP 7777 in the firewall.

Known limits (be aware before running a public server): there are no accounts, so names aren't unique or
authenticated; deck *legality* is verified by the server but *card ownership* is not (collections live in local save
files, so a modified client could claim cards it hasn't unlocked); there is no reconnect to a game in progress and no
TLS/encryption. Fine for friends and LAN parties; a public ranked ladder would need accounts + server-side collections.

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
1. Core engine + terminal  (done)  2. Pygame client (done)  3. Story mode (done)  4. Collection/packs/deck builder (done)
5. Online multiplayer (done)  6. Art/sound/polish/packaging
