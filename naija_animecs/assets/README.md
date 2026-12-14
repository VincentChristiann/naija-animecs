# Drop-in assets

The game ships with generated placeholders. Put real files here and they are used automatically
(no code changes, delete the file to go back to the generated version):

- `cards/<card_id>.png`  - card illustration, any size (~4:3 works best). Card ids are in `naija_animecs/roster.py`.
- `sfx/<name>.wav|.ogg`  - sound effect. Names: click, deploy, hit, hit_big, heal, shield, ko, stun, turn,
  error, coin, pack_shake, pack_burst, flip, flip_rare, flip_epic, flip_legend, victory, defeat.
- `music/<track>.ogg|.wav|.mp3` - looping music. Tracks: menu, battle.
