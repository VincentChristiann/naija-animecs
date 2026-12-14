"""Story mode: chapters, opponents, dialogue, rewards and the story deck builder."""
from __future__ import annotations

import random
from dataclasses import dataclass, field
from types import SimpleNamespace
from typing import Optional

from .cards import Rarity
from .engine import DECK_SIZE, Game, Mode, Player, validate_deck
from .roster import CARDS

# ---------------------------------------------------------------- starter / collection
STARTER = {
    "danfo_drift": 2, "suya_sensei": 2, "owambe_dancer": 2, "jollof_judge": 2,
    "mama_put": 2, "agbero_ace": 1, "pidgin_poet": 1,
}   # exactly 12 cards


def starter_collection() -> dict[str, int]:
    return dict(STARTER)


def card_power(c) -> float:
    return c.hp * 0.5 + c.atk * 3 + c.defense * 2 + len(c.moves) * 4 + (6 if c.passive_name else 0) + c.rarity.order * 5


def auto_deck(collection: dict[str, int]) -> list:
    """Strongest legal 12-card deck from what you own: max 2 copies, rarity caps,
    and no more than 4 cards costing 4+ so the deck can actually be played."""
    owned = sorted((CARDS[i] for i in collection if i in CARDS), key=card_power, reverse=True)
    deck, by_rarity = [], {}
    for c in owned:
        for _ in range(min(2, collection[c.id])):
            if len(deck) >= DECK_SIZE:
                break
            if by_rarity.get(c.rarity, 0) >= c.rarity.deck_limit:
                break
            if c.cost >= 4 and sum(1 for d in deck if d.cost >= 4) >= 4:
                break
            deck.append(c); by_rarity[c.rarity] = by_rarity.get(c.rarity, 0) + 1
    # fill with cheapest/strongest leftovers if still short
    for c in owned:
        while len(deck) < DECK_SIZE and sum(1 for d in deck if d.id == c.id) < min(2, collection[c.id]) \
                and by_rarity.get(c.rarity, 0) < c.rarity.deck_limit:
            deck.append(c); by_rarity[c.rarity] = by_rarity.get(c.rarity, 0) + 1
    validate_deck(deck)
    return deck


# ---------------------------------------------------------------- characters
def npc(id_, element, archetype, rarity=Rarity.RARE):
    return SimpleNamespace(id=id_, element=element, archetype=archetype, rarity=rarity)


HERO = npc("hero_tunde", "Gold", "Street Racer", Rarity.EPIC)
CAST = {
    "Tunde": HERO,
    "Mama Oracle": npc("npc_oracle", "Earth", "Elder Healer", Rarity.EPIC),
    "Conductor Bisi": npc("npc_bisi", "Gold", "Street Racer"),
    "Mama Ngozi": npc("npc_ngozi", "Fire", "Street Chef"),
    "Chief Agbero": npc("npc_chief", "Iron", "Street Fighter"),
    "DJ Spinz": npc("npc_spinz", "Water", "Afro-House DJ", Rarity.EPIC),
    "Otun Titan": npc("npc_otun", "Iron", "Wrestler", Rarity.EPIC),
    "Senator Oga": npc("npc_senator", "Shadow", "Politician", Rarity.UNIQUE),
    "Zara.exe": npc("npc_zara", "Water", "Tech Founder", Rarity.UNIQUE),
    "Jaga Phantom": npc("npc_jaga", "Shadow", "Mythic Trickster", Rarity.LEGENDARY),
    "Ally": npc("npc_ally", "Wind", "Dancer"),
}


@dataclass
class Foe:
    name: str
    deck: list[str]
    style: str = "balanced"
    hp_mult: float = 1.0
    bonus_vibes: int = 0
    start_board: list[str] = field(default_factory=list)


@dataclass
class Chapter:
    id: int
    title: str
    place: str
    mode: Mode
    blurb: str
    foes: list[Foe]
    intro: list[tuple[str, str]]
    outro: list[tuple[str, str]]
    rewards: list[str]
    ally: Optional[Foe] = None
    boss: bool = False
    rule: str = ""


def _deck(spec: str) -> list[str]:
    """'danfo_drift*2 suya_sensei' -> ['danfo_drift','danfo_drift','suya_sensei']"""
    out = []
    for tok in spec.split():
        cid, _, n = tok.partition("*")
        out += [cid] * int(n or 1)
    return out


CHAPTERS: list[Chapter] = [
    Chapter(1, "Danfo Dash", "Oshodi, Lagos", Mode.DUEL,
            "Every legend starts on the yellow bus. Beat the conductor to earn your seat.",
            [Foe("Conductor Bisi", _deck("danfo_drift*2 suya_sensei*2 mama_put*2 owambe_dancer*2 jollof_judge*2 agbero_ace*2"))],
            [("Mama Oracle", "Tunde! You wan become a Naija legend? Then you must win with your cards, not your mouth."),
             ("Tunde", "I get these cards from my grandfather. Dem say na the street go teach me."),
             ("Conductor Bisi", "Oya enter! Na 'Oshodi, Oshodi, Oshodi!' First, you go collect my fare... with your cards!")],
            [("Conductor Bisi", "Haba! You beat me. Take am, na your fare change."),
             ("Mama Oracle", "Good. But Lagos big. Mama Ngozi's kitchen dey next.")],
            ["lagos_hustler"], rule="Tutorial fight. Deploy cards, then use moves!"),
    Chapter(2, "Mama Put Cook-Off", "Yaba, Lagos", Mode.DUEL,
            "Mama Ngozi's army is hard to kill: she heals everything. Burn through her.",
            [Foe("Mama Ngozi", _deck("mama_put*2 jollof_judge*2 owambe_dancer*2 suya_sensei*2 danfo_drift agbero_ace nollywood_diva*0 pidgin_poet"), "defender")],
            [("Mama Ngozi", "You think you fit chop my jollof? Sit down, small boy."),
             ("Tunde", "Aunty, I no come for food. I come for the cook-off crown.")],
            [("Mama Ngozi", "Hmm. The boy get fire. Take this Diva card. She go wipe tears... of your enemies."),
             ("Tunde", "Thank you, Aunty!")],
            ["nollywood_diva"], rule="Mama Ngozi heals a lot. Use burn and big hits."),
    Chapter(3, "Motor Park Showdown", "Ojota, Lagos", Mode.DUEL,
            "Chief Agbero collects 'park fee'. His fighters stun you, so spread your threats.",
            [Foe("Chief Agbero", _deck("agbero_ace*2 danfo_drift*2 suya_sensei skit_maker*2 lagos_hustler*2 jollof_judge pidgin_poet"), "controller")],
            [("Chief Agbero", "Who send you? Park fee na double today, my friend."),
             ("Tunde", "I no get money, but I get cards.")],
            [("Chief Agbero", "Okay okay, I respect. Make we no fight again. Take this Skit Maker card, he dey tell good jokes."),],
            ["skit_maker"], rule="Foes can stun your fighters."),
    Chapter(4, "Owambe Tag Team", "Ibadan", Mode.TEAMS,
            "A 2v2 party brawl! You and Owambe Spinner against DJ Spinz and his crew.",
            [Foe("DJ Spinz", _deck("owambe_dancer*2 pidgin_poet*2 amapiano_queen suya_sensei*2 skit_maker lagos_hustler*2 danfo_drift"), "aggressive"),
             Foe("Spinz's Cousin", _deck("danfo_drift*2 suya_sensei*2 jollof_judge*2 agbero_ace*2 mama_put*2 owambe_dancer"), "balanced")],
            [("DJ Spinz", "Welcome to my owambe! Today, the music na weapon!"),
             ("Tunde", "Ah, we get party to win."),
             ("Ally", "Don't worry Tunde, I go cover your back!")],
            [("DJ Spinz", "Una wan finish my party? Fine... take my Super Eagle sticker. Dem say he fit score from anywhere.")],
            ["super_eagle", "pidgin_poet"], ally=Foe("Owambe Ally", _deck("owambe_dancer*2 mama_put*2 jollof_judge*2 danfo_drift*2 suya_sensei*2 agbero_ace"), "defender"),
            rule="2v2: win as a team. Your ally is an AI partner."),
    Chapter(5, "Ring of Otun", "Abeokuta", Mode.DUEL,
            "BOSS. Otun Titan is a wall of muscle. Stun him and keep your own fighters alive.",
            [Foe("Otun Titan", _deck("agbero_ace*2 lagos_hustler*2 super_eagle*2 jollof_judge wrestler_otun*2 skit_maker pidgin_poet"), "aggressive",
                 hp_mult=1.25, bonus_vibes=1, start_board=["agbero_ace"])],
            [("Otun Titan", "Many don try, many don fall. The ring no dey forgive."),
             ("Mama Oracle", "He is big, but even mountains get cracks. Stun him and strike!")],
            [("Otun Titan", "Eh! I never see this one before. The ring is yours. Take my belt... I mean, my card."),],
            ["wrestler_otun"], boss=True, rule="Boss: Otun Titan has +5% HP and a deadly Powerbomb. Stun him!"),
    Chapter(6, "Senator's Gala", "Abuja", Mode.FFA,
            "A free-for-all at the Senator's party. Everyone is your enemy. Survive!",
            [Foe("Senator Oga", _deck("agbero_ace*2 lagos_hustler jollof_judge*2 oga_politician suya_sensei nollywood_diva skit_maker*2 pidgin_poet"), "defender", hp_mult=1.1),
             Foe("Gala Guard", _deck("agbero_ace*2 danfo_drift*2 suya_sensei*2 jollof_judge*2 mama_put*2 owambe_dancer"), "aggressive"),
             Foe("Gala Singer", _deck("pidgin_poet*2 owambe_dancer*2 super_eagle skit_maker*2 danfo_drift*2 mama_put*2 suya_sensei"), "balanced")],
            [("Senator Oga", "Welcome to Abuja! Here, na who get connection get everything."),
             ("Tunde", "Four of us, one winner... na so dem set am?")],
            [("Senator Oga", "I dey impressed. Chop this card as 'palliative'."),],
            ["amapiano_queen", "igbo_sage"], rule="Free-for-all: everyone fights everyone."),
    Chapter(7, "Yaba Tech Heist", "Yaba, Lagos", Mode.DUEL,
            "Zara.exe has hacked the street cards. Her Series A strike hits your whole board.",
            [Foe("Zara.exe", _deck("lagos_hustler*2 pidgin_poet*2 nollywood_diva tech_bro skit_maker amapiano_queen super_eagle*2 mama_put*2"), "aggressive", hp_mult=1.1, bonus_vibes=1)],
            [("Zara.exe", "Your cards are 2004. Let me upgrade you."),
             ("Tunde", "My cards get culture, na that one no fit upload.")],
            [("Zara.exe", "Error 404... your weakness not found. Take this, it's open source.")],
            ["tech_bro"], rule="Zara has +15% HP, +1 Vibe per turn and area damage."),
    Chapter(8, "Eclipse Over Eko", "Eko Atlantic", Mode.DUEL,
            "FINAL BOSS. The Jaga Phantom, spirit of the underworld, wants every legend's card.",
            [Foe("Jaga Phantom", _deck("agbero_ace skit_maker*2 nigerian_mother wizkid_sun*0 jagabaan_ghost lagos_hustler super_eagle*2 oga_politician pidgin_poet nollywood_diva"), "controller",
                 hp_mult=1.3, bonus_vibes=2, start_board=["skit_maker"])],
            [("Jaga Phantom", "Every legend I take becomes a shadow. Come, Tunde, be my next."),
             ("Mama Oracle", "Tunde, everything you have learned... use it now."),
             ("Tunde", "Naija no dey carry last. Not today!")],
            [("Jaga Phantom", "Impossible... the street... remembers you."),
             ("Mama Oracle", "You are a legend now, Tunde. The Starboy card is yours."),
             ("Tunde", "Na so e start. Naija go win!")],
            ["nigerian_mother", "wizkid_sun"], boss=True,
            rule="FINAL BOSS: +28% HP and +1 Vibe per turn."),
]
# Balance tuning. Decks/boss modifiers below override the chapter literals above; they were
# tuned by simulation (bot piloting the auto-deck at each stage) to give a rising difficulty curve:
# roughly 85% bot win rate in chapter 1 down to ~40% for the final boss. Humans play better than the bot.
# Note: this game snowballs, so one extra rare or +1 Vibe swings a matchup massively. Re-run
# `python tools/balance.py` after touching any card or deck.
_TUNING = {
1:[dict(deck="danfo_drift*3 mama_put*2 owambe_dancer*2 suya_sensei*2 jollof_judge*2 agbero_ace")],
2:[dict(deck="mama_put*2 jollof_judge*3 owambe_dancer*2 suya_sensei*2 danfo_drift agbero_ace lagos_hustler")],
3:[dict(deck="agbero_ace*3 danfo_drift*2 suya_sensei jollof_judge*2 mama_put skit_maker lagos_hustler")],
4:[dict(deck="owambe_dancer*2 suya_sensei*2 jollof_judge*2 danfo_drift*2 mama_put skit_maker super_eagle"),
   dict(deck="danfo_drift*2 suya_sensei*2 jollof_judge*2 agbero_ace*2 mama_put skit_maker lagos_hustler")],
5:[dict(deck="agbero_ace*3 jollof_judge*2 danfo_drift*2 suya_sensei*2 mama_put wrestler_otun lagos_hustler", hp_mult=1.05, bonus_vibes=0, start_board=[])],
6:[dict(deck="agbero_ace*2 lagos_hustler jollof_judge*2 suya_sensei*2 nollywood_diva skit_maker*2 pidgin_poet", hp_mult=1.2),
   dict(deck="agbero_ace*2 danfo_drift*2 suya_sensei*2 jollof_judge*2 mama_put*2 owambe_dancer*2"),
   dict(deck="pidgin_poet*2 owambe_dancer*2 skit_maker danfo_drift*3 mama_put*2 suya_sensei*2")],
7:[dict(deck="lagos_hustler*2 pidgin_poet*2 nollywood_diva skit_maker tech_bro super_eagle amapiano_queen jollof_judge mama_put", hp_mult=1.15, bonus_vibes=1)],
8:[dict(deck="agbero_ace*2 skit_maker lagos_hustler super_eagle pidgin_poet amapiano_queen jollof_judge*2 igbo_sage mama_put*2", hp_mult=1.28, bonus_vibes=1, start_board=[])],
}
_ALLY_TUNING = {4:"owambe_dancer*2 mama_put*2 jollof_judge*2 danfo_drift*2 suya_sensei*2 agbero_ace lagos_hustler"}

for _ch in CHAPTERS:
    for _foe, _o in zip(_ch.foes, _TUNING.get(_ch.id, [])):
        for _k, _v in _o.items():
            setattr(_foe, _k, _deck(_v) if _k == "deck" else _v)
    if _ch.id in _ALLY_TUNING:
        _ch.ally.deck = _deck(_ALLY_TUNING[_ch.id])


# ---------------------------------------------------------------- game construction
def _foe_player(pid, team, foe: Foe) -> Player:
    deck = [CARDS[c] for c in foe.deck]
    while len(deck) < DECK_SIZE:            # pad short decks with their cheapest card
        deck.append(min(deck, key=lambda c: c.cost))
    return Player(pid, foe.name, team, deck, is_ai=True, hp_mult=foe.hp_mult, bonus_vibes=foe.bonus_vibes,
                  start_board=[CARDS[c] for c in foe.start_board], ai_style=foe.style)


def build_game(ch: Chapter, collection: dict[str, int], seed: Optional[int] = None, deck=None) -> Game:
    """`deck`: list of Card chosen by the player; falls back to the auto-built best deck."""
    me = Player(0, "You", 0, list(deck) if deck else auto_deck(collection))
    if ch.mode is Mode.DUEL:
        players = [me, _foe_player(1, 1, ch.foes[0])]
    elif ch.mode is Mode.TEAMS:
        players = [me, _foe_player(1, 1, ch.foes[0]), _foe_player(2, 0, ch.ally), _foe_player(3, 1, ch.foes[1])]
    else:
        players = [me] + [_foe_player(i + 1, i + 1, f) for i, f in enumerate(ch.foes)]
    return Game(players, seed)
