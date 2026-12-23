# Four-legged bodies posed by code

**Used for:** the two-headed dog (Milestone 7) · **Since:** 2026-12-23 · Builds on [procedural-animation.md](procedural-animation.md).

## Gaits
Share of the stride at which each foot lands, and share of the stride it stays down (duty). LH, LF, RF, RH = left/right hind/fore.

| Gait | LH | LF | RH | RF | Duty | Speed used ✦ |
|---|---|---|---|---|---|---|
| Walk | 0 | 0.25 | 0.5 | 0.75 | 0.6-0.7 | < 2 m/s |
| Trot (diagonal pairs) | 0 | 0.5 | 0.5 | 0 | 0.5 | 2-5 m/s |
| Gallop (hinds, then fores) | 0 | 0.5 | 0.1 | 0.6 | 0.3 | > 5 m/s |

- Duty falls with speed; the gallop has moments with no foot down.
- Trot's phases and duty are from the literature. The walk's order is the usual lateral sequence. The gallop's offsets, the speeds and the stride lengths are **our starting values**: no source with figures for dogs was found. Judge them on video.

## Method
- Planted feet do not move (as in `Stride`); shoulders and hips take their height from the feet, and the spine is what joins them. A flexible spine matters most in the gallop: it bends and stretches once per stride.
- Changing gait = easing the phase of each foot, not cutting from one to another.

## Sources
- Trot 0.5 duty and phases, comparison of gaits: <https://arxiv.org/pdf/2412.09440>, <https://arxiv.org/pdf/2410.09336>
- Gallops: <https://arxiv.org/pdf/2503.13716>
- Duty of walks and gait slides: <https://cseweb.ucsd.edu/classes/wi17/cse169-a/slides/CSE169_13.pdf>
- Flexible spine and two leg frames: Coros et al. 2011, <https://www.cs.ubc.ca/~van/papers/2011-TOG-quadruped/paper.pdf>

Read as search summaries, not in full (2026-12-23).
