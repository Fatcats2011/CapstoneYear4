# Pickup and drop-off effects: design

Status: looks picked by Ryan on 2026-12-17 ("3 and C"), from six mockups drawn over a real drive in the game. The rules below were listed with the mockups as the plan unless Ryan said otherwise.

## Why

An order just disappears. On a pickup the package is on the seat a frame later and the beam is gone. On a drop-off the package slides to the customer in a quarter of a second and vanishes, and a golden order doesn't even slide.

## What players see

- **Pickup, power-up rings:** the light beam shoots up into the sky, a ring bursts across the ground, and the package tumbles onto the seat. Three rings of light then rise round the scooter as it drives off, with sparks.
- **Drop-off, happy poof:** the package arcs over to the customer, who catches it. Hearts float up, then the customer vanishes in a big puff of ghost smoke.
- **Who sees it:** everyone, in split-screen and online, including players in the purple view. CPU drivers have it too.
- **Colour:** the light is the package's own colour. The smoke is pale ghost violet.
- **Bigger orders:** the golden order's and the Mother Lode's are one and a half times the size.

| Value | Amount |
|---|---|
| Package reaches the seat in | 0.22 s |
| Ground ring | out to about 6 m in 0.5 s |
| Rings round the scooter | three, 0.13 s apart, 0.45 s each |
| Package reaches the customer in | 0.36 s |
| Smoke | from 0.70 s, gone by 1.37 s |

## Other cases

- **Steals and knocked-off packages:** neither effect plays. Those have their own.
- **Scoring, timing and rules:** unchanged. The order is still paid, erased and back in play exactly when it was.
- **A rider who respawns during the rings:** the rings stay where they were.
- **Reduce motion:** no ground ring, no sparks, no tumbling, and a fainter beam.

## Approaches

1. **A stand-in package and a light show made by a shader (picked):** the real package is only hidden for a moment, so nothing about the order itself changes.
2. **Moving the real package:** it fights the package's own bobbing, and a slower throw would hold up the order's return to play.
3. **Particles:** they can't make clean rings or inked smoke, and the purple view draws most of them wrongly.

## Not included

- New sounds. Pickup and drop-off keep the ones they have.
- The highlight reel: its replays don't show these effects.
