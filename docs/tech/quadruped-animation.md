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

## In the game (`BeastShape`, `BeastStride`, `BeastAnimator`; `StalkerRig`, `BeastMesh`)
Judged on video (`film.ps1 -Scene BeastStage -Seconds 24`, 2026-12-23). The figures above work as they are.
- Stride 0.7 + 0.32 m per m/s. Phases are kept unwrapped (trot's right fore at 1, not 0), so easing between gaits goes the short way round.
- **The arch of the back must peak when hind and fore feet are together under the body**, just before the left hind lands: `cos(turn + 0.7)`, more arch than sag (+0.31 / -0.13 rad). Late by a sixth of a stride it looks like a broken back.
- Heads keep their own level while the chest pitches; that is what makes them look alive.
- Filming: a camera moved in `_Process` needs physics interpolation off, or the first frame after a jump is the old place.

## Sources
- Trot 0.5 duty and phases, comparison of gaits: <https://arxiv.org/pdf/2412.09440>, <https://arxiv.org/pdf/2410.09336>
- Gallops: <https://arxiv.org/pdf/2503.13716>
- Duty of walks and gait slides: <https://cseweb.ucsd.edu/classes/wi17/cse169-a/slides/CSE169_13.pdf>
- Flexible spine and two leg frames: Coros et al. 2011, <https://www.cs.ubc.ca/~van/papers/2011-TOG-quadruped/paper.pdf>

Read as search summaries, not in full (2026-12-23).
