# Naija Animecs - Unity (mobile)

Portrait, Clash-of-Clans-style rebuild of the card game, with a new **Hype + Powerups** system.
The Python game in the repo root stays the reference for rules and balance; the C# engine is a port of it.

**Design source:** Figma file "Naija Animecs Mobile - UI Kit" (colour tokens, buttons, rarity cards, fighter slots,
Hype meter, Home Hub and Battle screens). `Assets/Scripts/Game/Theme.cs` mirrors those tokens.

## Open it
1. Install **Unity 2022.3 LTS** (any 2022.3.x) with Android and/or iOS build support.
2. Unity Hub > Add > select `unity/NaijaAnimecs`. First import takes a few minutes.
3. Menu **Naija > Configure Project** (portrait, bundle id, creates + registers `Assets/Scenes/Main.unity`).
4. Open `Main.unity` and press Play. Use the Game view in a portrait preset (e.g. 1170x2532 or Simulator).

No scene objects are needed: `App.cs` bootstraps the camera, canvas and pages at runtime, and every screen is
built in code from the design tokens.

## What works (milestone 1: core loop + powerups, offline vs bots)
- **Lagos Hub** home with tappable buildings, resources, record, Battle button, bottom nav.
- **1v1 battle vs a bot** (the same heuristic AI as the Python game): deploy cards, use moves with targeting
  (taunt rules enforced), cooldowns, statuses, floating damage numbers, Hype Fatigue after round 14, result screen.
- **Hype + Powerups (new):** Hype (0-100) fills as you deploy (+6), use moves (+10) and take hits (+4).
  Equip 3 of 7 single-use powerups and fire each once per battle when you have enough Hype:
  Jollof Boost, Owambe Rush, Agbada Shield (25), Danfo Dash, Pepper Soup, Naija Pride (50), Wahala Bomb (75).
  Levels 1-3 are bought with Naira in the **Power Lab**.
- **Card Vault:** all 28 cards, rarity filters, deck builder with the real rules (12 cards, max 2 copies,
  Common 12 / Rare 6 / Epic 3 / Unique 2 / Legendary 1), Auto-build, Inspect mode with full move text.
- Progress saves to `persistentDataPath/naija_save.json` (Naira, trophies, deck, powerup levels).

## Not built yet (later milestones)
Story mode, card packs / shop with timers, 2v2 and free-for-all, online play and accounts (the Python server's
protocol v2 is the contract to port), sound, animations beyond floating text, real character art for 21 cards.

## Art
`Assets/Resources/Portraits/<card_id>.png` replaces a card's portrait automatically. Seven cards have generated
portraits (low-res 160x199 previews); the other 21 use a generated placeholder silhouette with the card's initial.
Optional font: put a TTF at `Assets/Resources/Fonts/LilitaOne.ttf` (Lilita One, the design's display font).

## Tests
- Unity: **Window > General > Test Runner > EditMode > Run All** (`Assets/Tests/EditMode/CoreTests.cs`).
- Without Unity: `cd unity/CoreCheck && dotnet run` compiles the engine (`Assets/Scripts/Core`, no UnityEngine
  dependency) and runs rule checks plus 400 bot-vs-bot games.

## Keeping the roster in sync
Cards live in `naija_animecs/roster.py`. After editing, regenerate the C# list:
`python tools/export_unity_roster.py` (writes `Assets/Scripts/Core/Roster.g.cs`; do not edit that file).

## Verification status (be aware)
The engine is compiled and tested with the .NET SDK. The Unity-facing code (`Assets/Scripts/Game`) was type-checked
against a stub of the UnityEngine API but has **not been opened in the Unity editor**, so expect small first-run
fixes (layout tweaks, API differences in your exact Unity version). Layout is absolute-positioned for a 390x844
reference canvas and has not been looked at on a real device.
