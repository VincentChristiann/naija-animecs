# Naija Animecs - Godot (mobile)

Portrait, Clash-style card game with a **Hype + Powerups** system. This replaces the Unity project (`unity/`), which could
not be installed on the target machine. The rules engine is the same C# port of the Python game; only the screens were
rebuilt for Godot.

## Run it
1. Install **Godot 4.8, the ".NET" (C#) edition** (`Godot_v4.8-stable_mono_win64.zip`, not the plain build, which cannot run C#) from godotengine.org. It is a zip: unzip and run, no installer.
2. Install the **.NET SDK, version 8 or newer** (Godot's C# edition needs one on the PATH). **.NET 8, 9 and 10 all work**:
   the project targets `net8.0`, and newer SDKs build it fine, so don't install an older one if you already have 10. If an
   installer is blocked by permissions, a per-user install works: run Microsoft's `dotnet-install.ps1 -Channel 10.0`
   (Windows) or `dotnet-install.sh --channel 10.0`.
3. Godot Project Manager > **Import** > pick `godot/NaijaAnimecs/project.godot`.
4. First open imports the assets and builds the C# solution (a minute). Press **F5** to play.
   The window is a 390x844 phone layout; resize it freely, the layout stretches.

## Build for your phone
Project > Export > add **Android** (needs the Android SDK/JDK, see Godot's "Exporting for Android" page) or **iOS**
(needs a Mac and Xcode). Godot 4 C# supports Android; iOS C# export is still marked experimental by Godot.

## What works (offline vs bots)
- 5-tab layout (Shop, Cards, Battle in the middle, Lab, Story). Red pips mark reasons to visit.
- **Home:** Lagos arena with your best cards, deck strip, free-pack timer, big BATTLE button.
- **Story mode:** 8 chapters on a winding road map: dialogue scenes with a typewriter effect, a briefing sheet per chapter
  (foes, tip, rewards), 1v1 / 2v2 with an AI partner / free-for-all, two bosses. First clears pay Naira, gems and unlock
  cards (Otun Titan, Starboy Solaris...); replays pay 20. You bring your own active deck and powerups, and foes get
  powerups, bonus Vibes and extra HP. Progress is saved. Content lives in `Scripts/Core/Story.cs`.
- **Battle (quick 1v1, or any story mode):** deploy, moves with targeting (taunt enforced), cooldowns, statuses, floating numbers, Hype,
  3 single-use powerups, Hype Fatigue after round 14, result screen with rewards.
- **Shop:** free pack every 4 h, Street (100) and Legend (400) packs with odds and an Epic+ pity guarantee,
  tap-to-open ceremony with rarity bursts, selling spare cards.
- **Cards:** 12-slot deck, rarity filters, 28-card collection, card sheet with ADD/REMOVE and the reason when blocked.
- **Lab:** 3-slot loadout, powerup upgrades to level 3.
- Saves to `user://naija_save.json`.

## Not built yet
Online play and accounts (port the Python server protocol), sound, real hand-drawn art, art for the story characters
(dialogue scenes reuse card portraits: Mama Oracle is the Nne Oracle card, and so on).

## Layout
- `NaijaAnimecs/Scripts/Core` - rules engine (no Godot code). `Roster.g.cs` is generated: `python tools/export_unity_roster.py`.
- `NaijaAnimecs/Scripts/Client` - UI. `Ui.cs` is the visual kit (panels, glossy buttons, outlined text, scroll lists);
  `Skin.cs` holds the design tokens; one file per page. Design rules and research: `docs/design/ui-spec.md`.
- `NaijaAnimecs/Assets` - Lilita One font, procedural icons (`tools/make_icons.py`), 28 AI-generated portraits.
  Replace `Assets/Portraits/<card_id>.png` or `Assets/Icons/*.png` to swap art, no code changes.
- `CoreTests` - rules + story tests: `cd godot/CoreTests && dotnet test`. `NAIJA_SIM_N=300 dotnet test --filter CampaignDifficultyCurve`
  prints bot win rates per chapter; `NAIJA_TUNE=1 dotnet test --filter TuneHp` prints win rate vs foe HP for retuning.

## Visual testing without a window
The app reads `NAIJA_PAGE` (`home`, `shop`, `shop:free:2`, `cards`, `cards:<card_id>`, `lab`, `battle`, `battle:deploy`,
`battle:sheet`, `battle:round`, `story`, `story:brief:<1-8>`, `story:dlg:<1-8>:<taps>`, `battle:story:<1-8>[:deploy|round|win|lose]`;
`NAIJA_STORY_DONE=<n>` pretends the first n chapters are cleared) and `NAIJA_SHOT=<file.png>` (+ `NAIJA_WAIT` seconds): it opens that screen, saves a
screenshot and quits. Under Linux: `xvfb-run -a godot --rendering-driver opengl3 --path godot/NaijaAnimecs`.

## Online play (v0.3)

Online is a separate **server** (`godot/Server`) that runs the same rules as the game (it compiles the same `Core` code),
so every move is checked by the server and nobody can fake a collection. Accounts, collections, Naira, packs, decks and
powerup levels all live on the server while you are logged in.

### Run a server
```bash
cd godot/Server
dotnet run -- --port 7777            # data is saved to naija_accounts.json next to where you run it
```
Options: `--host`, `--port`, `--data <file>`, `--tls-pfx cert.pfx --tls-password pw`. Back up the `.json` file: it is everyone's progress.
For anything beyond a LAN, use TLS (otherwise passwords cross the network in plain text), and give players `tls://yourhost:7777`.

### Play
Home screen > **ONLINE**. Enter the server address (`host:port`, or `tls://host:port`), register or log in.
- **Quick match** (1v1, 2v2, free-for-all): waits for real players; bots join after ~12 s, or tap *Play vs bots now*.
- **Rooms**: Create room > share the 4-letter code > friends tap Join > host taps Start (bots fill empty seats).
- A match with 2+ real players is *rated* (Naira + trophies). Matches with bots are practice and pay nothing.
- Turns last 60 s; if you time out a bot plays the turn, after 3 misses a bot takes your seat. Quit with X twice.
- While logged in the Shop, Cards and Lab use your **server** profile; Story mode and offline battles stay on your offline save
  (log out to play them).

### Check the server without the game
`python3 Server/tools/smoke_test.py <port>` registers accounts and plays real games over the wire (needs Python 3 only).

### Known limits
No password reset or email, no spectating, no reconnecting into a running match (a bot keeps your seat), one live device per account.

## Starting out
A new player (offline or online account) begins with **no cards**. The home screen offers a one-time **Starter Pack**: 3 different cards, Common and/or Rare only. Decks may hold 3 to 12 cards; new cards fill an unfilled deck automatically, and opponents bring as many cards as you do. Old saves that were never played are reset to this beginning; saves with progress keep their cards.

## Money and prices
The currency is **Jara** (saved fields are still called `naira` so old saves keep working). New players start with 400 Jara, which buys nothing; a win pays 180 (a loss 45), story chapters pay 240 to 1,200 the first time. Packs: Street 900, Legend 3,600. Any card can also be bought directly from its sheet in CARDS. Its price is the tier (Common 600, Rare 2,400, Epic 9,000, Unique 26,000, Legendary 70,000) scaled by how strong that card is within its tier (x0.8 to x1.4), so the strongest Legendary costs about 98,000. `Market.Price` in `Core/Economy.cs` is the formula.
