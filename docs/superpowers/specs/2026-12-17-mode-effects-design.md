# Mode effects: design

**Date:** 17 December 2026
**Status:** approved by Ryan, 17 December 2026, with the highlight reel added

## Why

Each timed mode has one moment that decides the match, and today each of them changes in a single frame: the Hot Potato holder vanishes, a caught player turns white, the crown jumps between heads, and a Mother Lode simply appears with a sound and a message. Players miss them. Each moment gets one clear effect, picked by Ryan from mockups drawn on real match footage (17 December 2026).

## The four effects

| Mode | Moment | Effect | Length |
|---|---|---|---|
| Hot Potato | The cursed package goes off | **Cursed blast** | about 1.4 s |
| Infection | Someone is caught | **Colour drain** | about 0.8 s |
| Kings Crown | The crown is taken | **Light from above** | about 1.3 s |
| Gold Rush | A Mother Lode appears | **Gold strike** | about 1.3 s |

### Hot Potato: cursed blast
- Where the holder was: a pink and purple inked star burst, a purple smoke cloud with a dark outline, and a pink and purple ring that spreads along the road to about 11 m.
- Pink sparks arc out and fall.
- **The player's real hat** (the hat they chose) is thrown up spinning and falls back down. A player with no hat throws none.
- **A real ghost model** in that player's colour rises out of the smoke, sways and fades. It is the game's ghost, not a drawing.
- The player is hidden as soon as the blast starts, as today.

### Infection: colour drain
- Over the first 0.3 s, wisps in the player's own colour are pulled out of the ghost, spiral outwards and upwards and fade, while a pale glow and thin white rings move down the body.
- The ghost turns white at the end of that, not in the first frame.
- One pale ring then spreads along the road to about 5 m.
- The effect never covers the ghost: the wisps travel away from it.

### Kings Crown: light from above
- A soft beam of pale gold light drops onto the new holder from high above and stays for about a second, moving with them.
- **The real crown** floats down the beam and settles on their head in about 0.33 s. It is the crown the game already shows, moved, not a second one.
- Gold rays turn slowly behind the crown, a pale disc and gold ring sit on the road under the holder, and small lights rise in the beam.
- It plays when the crown changes heads and when it is picked up off the road. When the crown is dropped (no new holder) nothing plays.
- The new holder sees their own beam thinner and fainter than everyone else does, so it does not fill their view.

### Gold Rush: gold strike
- The gold pillar comes down from the sky onto the pickup spot in 0.2 s, with the golden package under it. This is the pillar the Mother Lode already has, arriving instead of appearing.
- On landing: a flash, a gold and white ring that spreads to about 10 m, and jagged cracks of gold light in the road that fade after about a second.
- About eleven gold nuggets bounce out, bounce once and vanish. They are decoration: they can't be collected and score nothing.

## Rules for all four

- Everyone sees them, including players who are boosting.
- They look the same online. They are driven by what every machine already knows (who holds the crown, who is infected, who is out, where the Mother Lode is), so no new message is sent.
- Nothing covers the road ahead for long, and nothing covers your own ghost.
- With Reduce motion on: no flying hat, no bouncing nuggets, no turning rays, no camera-filling flash. The rings and the colour change stay.
- Scoring, timing and rules don't change. The existing sounds stay; no new sounds are added here.
- A player who joins or looks at a match already under way sees no late effects.
- The highlight reel shows them (Ryan, 17 December 2026): a clip whose key moment is an explosion, a catch or a crown taken plays that effect on the stand-in at that moment. In the reel the caught ghost keeps its own colour until the drain, the new holder wears the crown from the moment it lands, and the exploded player is gone after the blast. A Mother Lode appearing is never a reel clip of its own, so the gold strike is not in the reel.

## Not in this piece

The smaller effect for each mode (package passed, last one free, sparkles behind the crown, nugget collected) comes after these four are played and liked, in the same style.

## Approaches

1. **One shared effect system, drawn by a shader, with real models for the hat, ghost and crown (chosen).** The same way the pickup and drop-off effects are built: pooled, cheap, tested by pictures from real matches. Real models are added only where Ryan asked for them.
2. **Unity particle systems for each effect.** Quick to start, but the inked look of the mockups is hard to match, they are hard to test, and four prefabs would need hand setup in the editor.
3. **Animated sprite sheets.** Would match the mockups exactly, but needs drawn art for every frame and can't use the real hat, ghost or crown.

## Left to the builder

Exact sizes, colours and timings may be tuned against pictures from real matches, staying close to the mockups. How the pieces are split into files follows the pickup and drop-off effects.
