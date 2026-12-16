# Mobile UI spec (Unity client)

Rules the rebuilt screens follow, and where each came from. "Research" = a page read for this project;
"Judgement" = my own design call where the research was silent. The research is thin on *visual* detail
(none of it gives colours, fonts, bevels or radii), so the visual language below is judgement, previewed
in `tools/` before being ported to C#.

## Layout and navigation (research)

| Rule | Source |
|---|---|
| Everything primary sits in the lower half of the screen; portrait, one-handed | [The Rookies: Clash Royale UX breakdown](https://www.therookies.co/blog/game-design-ux-best-practices-detailed-breakdown-of-clash-royale/) |
| Bottom bar of 5 destinations, battle in the middle; switch by tap (swipe is optional) | same |
| UI almost never more than one level deep; popups are *not* full screen, the screen behind stays visible, tap outside closes | same |
| Shop shows at most ~6 items; a discount is explained in one line | same |
| One popup at most, otherwise a notification bubble on the icon | same |
| Put the right button in the right place: battle-related things live behind the Battle entry, upgrades in one place | [Supercell: Clash of Clans UI revamp](https://supercell.com/en/games/clashofclans/blog/news/weve-revamped-the-clash-of-clans-user-interface/) |
| Show only the currencies a screen can spend | same |
| A red pip means "there is a reason to visit" and clears after the visit | same |
| Visible timers create a reason to return; keep them small on the home screen | [Game Developer: Deconstructing Clash Royale](https://www.gamedeveloper.com/business/deconstructing-clash-royale) |
| Surface controls instead of burying them; every action gets feedback | [Game Developer: 6 UI examples](https://gamedeveloper.com/audio/6-examples-of-ui-design-that-every-game-developer-should-study) |
| Players skip long tutorials and want waits to be skippable | [Game Developer: CoC vs Rival Kingdoms](https://gamedeveloper.com/business/ux-comparison-clash-of-clans-vs-rival-kingdoms) |

## Colour roles (research)

- **Gold/yellow = the one key action on a screen** (Battle, Open, Use). Do not use it for anything else.
- **Green = secondary/transactional** (Buy, Upgrade, Equip). **Red = notifications and destructive.**
- **Blue is the dominant background**, kept for less important surfaces.
- Do not drop the "can't afford" red price colour; a missing affordance reads as a bug.
- Rarity colours: Common grey, Rare blue, Epic purple, Unique pink, Legendary gold (Clash Royale uses white/orange/purple; ours differ on purpose because we have five tiers).

Source for all four: The Rookies article above.

## Visual language (judgement, previewed first)

Chunky, toy-like, high contrast: dark ink outline on everything, glossy gradient face, a darker "lip" under
buttons, soft drop shadow, thick-outlined display text (Lilita One, SIL OFL, bundled), generous radii.
Pressing squashes the control. Panels and buttons are drawn from code (9-sliced runtime sprites), icons from
`tools/make_icons.py`, so there are no imported art dependencies besides the portraits.

## Feedback ("juice") (research + judgement)

Pop-in on panels, count-up on currencies, squash on press, idle pulse on the single key CTA, pack opening as
a tap-to-reveal ritual with a rarity burst. Research gave no timings; the values in code are tuned by feel
and need a pass on a real device.

## Not done / unknown

No haptics, no sound hooks on the new screens yet, no localisation, and nothing here has been seen running
in the Unity editor. Layout numbers are computed, not eyeballed on device.
