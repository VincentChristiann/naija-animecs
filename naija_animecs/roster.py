"""The card roster. Original anime-styled characters inspired by Naija
celebrity archetypes. Swap names/lore here without touching any game logic."""
from __future__ import annotations

from .cards import Card, Effect, EffectKind as K, Move, Rarity as R, Target as T


def fx(kind, amount=0, target=T.ENEMY, duration=0) -> Effect:
    return Effect(kind, amount, target, duration)


def mv(name, desc, *effects, cost=0, cooldown=0) -> Move:
    return Move(name, desc, tuple(effects), cost, cooldown)


_CARDS: list[Card] = [
    # ---------------- COMMON ----------------
    Card("danfo_drift", "Danfo Drifter", "Yellow Bus Menace", R.COMMON, "Street Racer", "Gold",
         1, 22, 3, 0,
         (mv("Rear Bumper", "Deal 3 + ATK damage.", fx(K.DAMAGE, 3)),
          mv("Sharp Brake", "Gain 4 shield.", fx(K.SHIELD, 4, T.SELF), cost=1, cooldown=2))),
    Card("suya_sensei", "Suya Sensei", "Pepper Blade Master", R.COMMON, "Street Chef", "Fire",
         1, 20, 3, 0,
         (mv("Yaji Slice", "Deal 2 + ATK damage.", fx(K.DAMAGE, 2)),
          mv("Extra Pepper", "Burn an enemy for 2 x 2 turns.", fx(K.BURN, 2, T.ENEMY, 2), cost=1, cooldown=2))),
    Card("agbero_ace", "Agbero Ace", "Motor Park Enforcer", R.COMMON, "Street Fighter", "Iron",
         2, 28, 4, 1,
         (mv("Park Fee Punch", "Deal 4 + ATK damage.", fx(K.DAMAGE, 4)),
          mv("Pay Up!", "Stun an enemy for 1 turn.", fx(K.STUN, 0, T.ENEMY, 1), cost=2, cooldown=3))),
    Card("owambe_dancer", "Owambe Spinner", "Aso-Ebi Whirlwind", R.COMMON, "Dancer", "Wind",
         1, 18, 2, 0,
         (mv("Spray Money", "Deal 2 + ATK damage to a random enemy.", fx(K.DAMAGE, 2, T.RANDOM_ENEMY)),
          mv("Gele Flair", "Heal an ally for 5.", fx(K.HEAL, 5, T.ALLY), cost=1, cooldown=1))),
    Card("jollof_judge", "Jollof Judge", "Party Rice Arbiter", R.COMMON, "Foodie", "Fire",
         2, 26, 3, 1,
         (mv("Ladle Smash", "Deal 3 + ATK damage.", fx(K.DAMAGE, 3)),
          mv("Smokey Bottom", "Heal self 6 and gain 2 shield.", fx(K.HEAL, 6, T.SELF), fx(K.SHIELD, 2, T.SELF), cost=1, cooldown=2))),
    Card("mama_put", "Mama Put Mage", "Spoon of Destiny", R.COMMON, "Support", "Earth",
         1, 20, 2, 0,
         (mv("Hot Spoon", "Deal 2 + ATK damage.", fx(K.DAMAGE, 2)),
          mv("Extra Meat", "Heal an ally for 7.", fx(K.HEAL, 7, T.ALLY), cost=1, cooldown=1))),
    # ---------------- RARE ----------------
    Card("lagos_hustler", "Lagos Hustler", "Third Mainland Ronin", R.RARE, "Entrepreneur", "Gold",
         3, 32, 5, 1,
         (mv("Side Hustle", "Deal 4 + ATK damage.", fx(K.DAMAGE, 4)),
          mv("Cash Flow", "Gain 2 Vibes.", fx(K.ENERGY, 2, T.SELF), cooldown=3),
          mv("Hostile Takeover", "Deal 8 + ATK damage.", fx(K.DAMAGE, 8), cost=3, cooldown=2))),
    Card("nollywood_diva", "Nollywood Diva", "Tears of a Thousand Scenes", R.RARE, "Actress", "Water",
         3, 30, 4, 1,
         (mv("Slap Scene", "Deal 4 + ATK damage.", fx(K.DAMAGE, 4)),
          mv("Dramatic Pause", "Stun an enemy for 1 turn.", fx(K.STUN, 0, T.ENEMY, 1), cost=2, cooldown=3),
          mv("Crying Rain", "Heal ALL allies for 5.", fx(K.HEAL, 5, T.ALL_ALLIES), cost=3, cooldown=3))),
    Card("pidgin_poet", "Pidgin Poet", "Bars of the Boys' Quarters", R.RARE, "Rapper", "Wind",
         2, 26, 5, 0,
         (mv("Freestyle", "Deal 4 + ATK damage.", fx(K.DAMAGE, 4)),
          mv("Diss Track", "Deal 3 damage to ALL enemies.", fx(K.DAMAGE, 3, T.ALL_ENEMIES), cost=3, cooldown=3),
          mv("Hype Man", "Give an ally +3 ATK for 2 turns.", fx(K.BUFF_ATK, 3, T.ALLY, 2), cost=1, cooldown=2))),
    Card("super_eagle", "Super Eagle", "Green-White-Green Striker", R.RARE, "Footballer", "Wind",
         3, 30, 6, 1,
         (mv("Rabona Strike", "Deal 5 + ATK damage.", fx(K.DAMAGE, 5)),
          mv("Counter Break", "Deal 3 damage to ALL enemies.", fx(K.DAMAGE, 3, T.ALL_ENEMIES), cost=3, cooldown=3),
          mv("Hat-trick Hunger", "Gain +2 ATK for 3 turns.", fx(K.BUFF_ATK, 2, T.SELF, 3), cost=1, cooldown=3))),
    Card("skit_maker", "Skit Maker", "Comedy Trickster", R.RARE, "Comedian", "Shadow",
         2, 24, 4, 0,
         (mv("Punchline", "Deal 3 + ATK damage.", fx(K.DAMAGE, 3)),
          mv("Roast Session", "Burn an enemy 3 x 2 turns.", fx(K.BURN, 3, T.ENEMY, 2), cost=2, cooldown=2),
          mv("Awkward Silence", "Stun an enemy for 1 turn.", fx(K.STUN, 0, T.ENEMY, 1), cost=2, cooldown=3))),
    # ---------------- EPIC ----------------
    Card("afro_beat_king", "Afrobeat Emperor", "The Black President's Echo", R.EPIC, "Afrobeats Legend", "Gold",
         4, 40, 6, 2,
         (mv("Shakara Strike", "Deal 6 + ATK damage.", fx(K.DAMAGE, 6)),
          mv("Sax Solo", "Heal ALL allies 6 and +2 ATK for 2 turns.", fx(K.HEAL, 6, T.ALL_ALLIES), fx(K.BUFF_ATK, 2, T.ALL_ALLIES, 2), cost=3, cooldown=3),
          mv("Zombie Army", "Deal 5 damage to ALL enemies.", fx(K.DAMAGE, 5, T.ALL_ENEMIES), cost=4, cooldown=3)),
         "Groove Aura", "Allies deployed after him gain nothing, but he gains 3 shield each turn.",
         on_turn_start=(fx(K.SHIELD, 3, T.SELF),)),
    Card("amapiano_queen", "Piano Queen", "Log Drum Empress", R.EPIC, "Afro-House DJ", "Water",
         4, 36, 5, 1,
         (mv("Bass Drop", "Deal 5 + ATK damage.", fx(K.DAMAGE, 5)),
          mv("Remix", "Draw 2 cards.", fx(K.DRAW, 2, T.SELF), cost=2, cooldown=3),
          mv("Dance Floor Trance", "Stun ALL enemies 1 turn.", fx(K.STUN, 0, T.ALL_ENEMIES, 1), cost=5, cooldown=5)),
         "Opening Set", "On deploy: gain 2 Vibes.", on_enter=(fx(K.ENERGY, 2, T.SELF),)),
    Card("igbo_sage", "Nne Oracle", "Highlife Seer of Onitsha", R.EPIC, "Elder Healer", "Earth",
         4, 38, 4, 2,
         (mv("Staff Tap", "Deal 4 + ATK damage.", fx(K.DAMAGE, 4)),
          mv("Kolanut Blessing", "Heal an ally 12, cleanse.", fx(K.HEAL, 12, T.ALLY), fx(K.CLEANSE, 0, T.ALLY), cost=2, cooldown=2),
          mv("Ancestral Wall", "All allies gain 6 shield.", fx(K.SHIELD, 6, T.ALL_ALLIES), cost=4, cooldown=4)),
         "Elder's Wisdom", "At turn start: heal self 3.", on_turn_start=(fx(K.HEAL, 3, T.SELF),)),
    Card("wrestler_otun", "Otun Titan", "Pillar of the Ring", R.EPIC, "Wrestler", "Iron",
         4, 42, 6, 2,
         (mv("Powerbomb", "Deal 6 + ATK damage.", fx(K.DAMAGE, 6)),
          mv("Taunting Roar", "Taunt for 2 turns, gain 6 shield.", fx(K.TAUNT, 0, T.SELF, 2), fx(K.SHIELD, 6, T.SELF), cost=2, cooldown=3),
          mv("Suplex", "Deal 6 + ATK damage and stun.", fx(K.DAMAGE, 6), fx(K.STUN, 0, T.ENEMY, 1), cost=3, cooldown=3))),
    # ---------------- UNIQUE ----------------
    Card("oga_politician", "Oga Senator", "Lord of the Brown Envelope", R.UNIQUE, "Politician", "Shadow",
         5, 44, 6, 2,
         (mv("Policy Slap", "Deal 6 + ATK damage.", fx(K.DAMAGE, 6)),
          mv("Constituency Project", "Heal all allies 6, gain 3 Vibes.", fx(K.HEAL, 6, T.ALL_ALLIES), fx(K.ENERGY, 3, T.SELF), cost=2, cooldown=4),
          mv("Impeachment", "Drain 10 + ATK from an enemy.", fx(K.DRAIN, 10), cost=4, cooldown=3)),
         "Immunity", "On deploy: gain 10 shield.", on_enter=(fx(K.SHIELD, 10, T.SELF),)),
    Card("tech_bro", "Yaba Techno", "Silicon Lagoon Hacker", R.UNIQUE, "Tech Founder", "Water",
         5, 36, 7, 1,
         (mv("Zero-Day", "Deal 6 + ATK damage.", fx(K.DAMAGE, 6)),
          mv("Pivot", "Draw 1 card, gain 2 Vibes.", fx(K.DRAW, 1, T.SELF), fx(K.ENERGY, 2, T.SELF), cooldown=3),
          mv("Series A Strike", "Deal 7 true damage to ALL enemies.", fx(K.TRUE_DAMAGE, 7, T.ALL_ENEMIES), cost=5, cooldown=4)),
         "Move Fast", "On deploy: +3 ATK for 3 turns.", on_enter=(fx(K.BUFF_ATK, 3, T.SELF, 3),)),
    Card("nigerian_mother", "Mama Wrath", "Slipper of Judgement", R.UNIQUE, "Mother", "Fire",
         4, 46, 7, 2,
         (mv("Flying Slipper", "Deal 7 + ATK damage.", fx(K.DAMAGE, 7)),
          mv("Full Name Call", "Stun an enemy 2 turns.", fx(K.STUN, 0, T.ENEMY, 2), cost=3, cooldown=4),
          mv("Pray for Your Enemies", "Heal ALL allies 10, burn all enemies 2 x 2.", fx(K.HEAL, 10, T.ALL_ALLIES), fx(K.BURN, 2, T.ALL_ENEMIES, 2), cost=5, cooldown=4)),
         "Mother's Love", "At turn start: heal ALL allies 2.", on_turn_start=(fx(K.HEAL, 2, T.ALL_ALLIES),)),
    # ---------------- LEGENDARY ----------------
    Card("wizkid_sun", "Starboy Solaris", "Sun God of Afrobeats", R.LEGENDARY, "Global Superstar", "Gold",
         6, 55, 9, 2,
         (mv("Sunbeam", "Deal 8 + ATK damage.", fx(K.DAMAGE, 8)),
          mv("Essence Overflow", "Heal ALL allies 8, +3 ATK 2 turns.", fx(K.HEAL, 8, T.ALL_ALLIES), fx(K.BUFF_ATK, 3, T.ALL_ALLIES, 2), cost=3, cooldown=3),
          mv("Grammy Supernova", "Deal 9 true damage to ALL enemies.", fx(K.TRUE_DAMAGE, 9, T.ALL_ENEMIES), cost=6, cooldown=5)),
         "Global Aura", "On deploy: gain 3 Vibes. Each turn: +2 shield.",
         on_enter=(fx(K.ENERGY, 3, T.SELF),), on_turn_start=(fx(K.SHIELD, 2, T.SELF),),
         lore="Rose from Surulere to light up the entire world."),
    Card("jagabaan_ghost", "Jaga Phantom", "Spirit of the Lagos Underworld", R.LEGENDARY, "Mythic Trickster", "Shadow",
         6, 50, 10, 1,
         (mv("Phantom Fist", "Deal 9 + ATK damage.", fx(K.DAMAGE, 9)),
          mv("Soul Siphon", "Drain 8 + ATK from an enemy.", fx(K.DRAIN, 8), cost=2, cooldown=2),
          mv("Eclipse Over Eko", "Deal 7 to ALL enemies and stun them 1 turn.", fx(K.DAMAGE, 7, T.ALL_ENEMIES), fx(K.STUN, 0, T.ALL_ENEMIES, 1), cost=6, cooldown=5)),
         "Untouchable", "On deploy: gain 8 shield.",
         on_enter=(fx(K.SHIELD, 8, T.SELF),)),
]

CARDS: dict[str, Card] = {c.id: c for c in _CARDS}


def by_rarity(rarity: R) -> list[Card]:
    return [c for c in _CARDS if c.rarity is rarity]
