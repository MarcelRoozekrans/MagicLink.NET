# Brand Mark — `MagicLink`

**Product:** `MagicLink` · **Mark type:** `geometric` · **Generated:** `2026-12-01` · **Design system:** `absent — no design system`; colour taken by the "direction to propose against" route, see [Colour](#colour)

> The record for one mark, saved at `docs/design/LOGO.md`. `logo-concept` filled it in; `logo-review` audits against it. Every value the skill's reference files ask to be written down has a slot below, and an empty slot is a finding rather than a silence.

## Recording conventions

Read this before filling anything in. The distinction it draws is the point of the file: a rule that never reached this mark and a rule that was never run must not look the same.

| Token | Means | Reach for it when |
|---|---|---|
| a value | **Recorded.** The number, the name, or the sentence. | It was done, and this is the result. |
| `n/a — <why>` | **Not applicable.** The rule does not reach this mark at all. | A geometric mark has no webfont. A mark with no drawn container takes no container split. |
| `declined — <why>` | **Applicable, deliberately not taken.** A recorded deviation from a rule that binds. | A uniform ring, where correction 4 binds and was not applied. |
| `UNRUN — <what would decide it>` | **Applicable, not done.** Never a pass. | The contact sheet did not run, so the wordmark's fit is unmeasured. |
| empty | Never valid. | — |

Four rules on top of the table:

- **Every token carries a reason after the dash.** A bare `n/a` is the same failure as an empty cell.
- **`grep UNRUN` over this file lists everything this record admits it does not know.** That list is the honest one. It is not a list of failures, and it must never be emptied by promoting an unrun check to a passed one.
- **Cite, do not copy.** Where a threshold decided a value, the source column names the reference file and its section. The value belongs here; the rule does not.
- **Examples are not content.** This record carries none.

Citations name a reference file and a section — `construction.md § Counter discipline` — rather than linking, because this file lives in the project and the references live in the skill (logo-design 1.33.0).

## Concept & rationale

Two hooks, each a half-ring with one straight wall, set on a 45° axis and point-symmetric through the centre, so that the end of each wall rests inside the other hook's curve. Neither part closes on its own: the link exists only while both are present, which is what a sign-in link does between a person and the service. One weight, no container, four square-cut ends made by one rule.

| Field | Record |
|---|---|
| The brief, in one line | "MagicLink: passwordless magic-link sign-in provider for .NET speaking OIDC. Need a geometric or monogram mark as SVG, a 128 px icon.png for NuGet PackageIcon, and a favicon." · Q1 string: `MagicLink` — proposed from README.md, confirmed unchanged · Q2: "A small identity provider for .NET that signs people in with a link or a short code sent by email, and speaks OpenID Connect to everything else." — proposed from README.md, confirmed unchanged · Q3: "you choose", then on the second pass, verbatim: "Can't we better with an icon instead of a letter, it's just a plain letter M" · Q4: favicon / NuGet icon; dark UI; app icon, composited at export · Q5 must-avoid: nothing beyond the ten anti-slop clichés |
| Why this candidate won | The user chose the chain-link direction, then V1 of its three weight-24 variants. It is the only geometric candidate that reads as a join between two parts without reading as an object (the lens read as an eye), a UI glyph it duplicates (the rounded rings read as "copy"), or a letter (V2 read as `S`). Weight 24 keeps the walls separate at 16 px where weight 16 blurred them, and the whole drawing comes from four numbers: w 24, c 48, s 30, k 25. |
| Candidates rejected | **Angular `M` monogram:** the user called it "just a plain letter M", and it resembled the envelope `M` of a widely known webmail product. **Round `M`:** read cold as a lowercase `m`. **`M` and `L` linked:** cramped at 16 px, two letters halving the ink each gets. **Linked rounded rings:** reads as the generic "copy" glyph. **Lens with a core:** reads as an eye, the show-password icon, which breaks the no-object rule. **V2, hooks on the grid at 0°:** reads as the letter `S`. **V3, one link open and one closed:** reads as a paperclip, or a capsule held in a bracket. **Chain link at weight 16:** its 16-unit walls are 1 device px at 16 px and blur into a squiggle, which is why V1 is weight 24. |
| Keywords present from anti-slop.md pattern 6's list | none — the brief and every Step 1 answer above were scanned against the list in anti-slop.md § 6; no hit |
| Type chosen because | The derivation in `SKILL.md` § "You choose" is derived: Q1's `MagicLink` is 9 characters (long) and Q4 names a favicon and an app icon (size-hostile), so a mark-alone variant is mandatory. The first pass took the monogram row; the user rejected the letter and asked for "an icon instead of a letter". The mark has to stand without the name at favicon and NuGet-icon size, which is the geometric signal in mark-types.md § Choosing the type. Envelope, padlock, key, keyhole, shield, wand and sparkle were not offered: they are pictorial (`SKILL.md` § The Refusal Gate) and category clichés. |
| Mark–name relationship | the mark does not reference the name — the derivation produced a monogram on `M`; geometric was taken instead because the user rejected the letter as plain and as close to a webmail envelope `M`. The mark stands alone and the name is carried only by the wordmark and the lockups. |

### Question 4's consequences, taken before drawing

| Context named | Consequence | Where it landed |
|---|---|---|
| favicon / NuGet icon | reproduction.md § The counter floor, in aggregate, condition 3 is unmet: every counter is built to the target. `logo-favicon.svg` ships as a redraw | see [Favicon](#favicon) |
| dark UI | condition 2 is unmet; counters drawn at the target plus `r · w` (reproduction.md § The counter consequence) | 32.72 at w 24 for the master, 40.96 at w 32 for the favicon |
| app icon | square-tile reading, **composite at export**: no drawn container in the master | correction 6 `n/a — no drawn container` |
| one-colour print, embroidery, large format | `n/a — not named by the user at Q4`; no print-minimum rows are owed | n/a — no row in Print minimums |

### Joint satisfiability (`SKILL.md` § Before Step 2)

```text
w 16  target = max(20, 32) + 0.48 = 32.48
w 24  target = max(30, 32) + 0.72 = 32.72
w 32  target = max(40, 32) + 0.96 = 40.96
```

No letter is drawn, so correction 7's interior-join floor does not bind. All candidate directions fitted the 224 live area at these targets; the space did not collapse.

## Construction

Order of application followed (construction.md § Order of application): layout in a rotated frame → no area matching → no container, no apex, rotation 45° baked in → weight 24, correction 5 by construction, joins → no overshoot that binds → no letterform → round to 2 dp, keep every vertex at least 0.5 from a permitted value, flag, count.

### The rule, and the derivation chain

**Seed:** hook A, a half-ring of outer radius 72 and inner radius 48 centred at (u, v) = (−k, −s), with one straight wall v 18 … 42 running from the half-ring to u = +k, in the frame u along (1,−1)/√2, v along (1,1)/√2, origin (128,128).

**Rule (abstract marks):** `n/a — geometric`

| Element | Derived from | Arithmetic | Result |
|---|---|---|---|
| Counter target | weight 24 and a shipped dark variant | max(1.25 × 24, 32) + 0.03 × 24 | 32.72 |
| Inner radius c, outer h | the target, with every gap equal to c − w/2 | c − 12 ≥ 32.72 → c ≥ 44.72 → up to the grid, 48; h = c + w | c 48, h 72, gap 36 |
| Wall offset s | equal pitch across the cap: wall, gap, wall, gap, wall | s = (2c + w)/4 | 30; walls at v 18 … 42 and −42 … −18 |
| Fit of the overlap k | live area at 45° | 128 − (k + s)/√2 − 72 ≥ 16 → k ≤ 26.57 | k at most 26.57 |
| k | precedence rule 3 | the largest k ≤ 26.57 at which no painted vertex sits within 0.5 of a multiple of 8 | k 25; cap centres (89.11,124.46) and (166.89,131.54); x extremes 17.11 and 238.89 |
| Outer wall of the weight-16 version | precedence rule 3 | its tip lands on 55.88 for every k, 0.12 from a permitted value | dropped; each hook is a J |
| Wall end | hook B's cap centre | the square-cut end is centred on it, corners 12 away | gap to the inner arc 48 − 12 = 36 |
| Hook B | hook A | point reflection (x, y) → (256 − x, 256 − y) | caps, walls and ends of hook A, mirrored through (128,128) |
| Screen coordinates | the frame | x = 128 + (u + v)/√2, y = 128 + (v − u)/√2, no `transform` | ink x 17.11 … 238.89, y 59.53 … 196.47 |
| Arcs | construction.md § Arc flags | each half-turn drawn as two arcs, so no chord is exactly 2r | 4 arcs per hook |

The favicon's own derivation is under [Favicon](#favicon). The lockups place the master's geometry unchanged: in the full lockup at the same coordinates, in the stacked lockup with every x + 168 and every y − 24, baked in.

### Optical exceptions

| Variant | Flag, verbatim | Distinct reason |
|---|---|---|
| `logo-mark.svg`, `logo-mono-black.svg`, `logo-mono-white.svg`, `logo-full.svg` | `OPTICAL: every vertex of both hooks · 45 degree rotation baked into path data · (u,v) → (128 + (u+v)/√2, 128 + (v−u)/√2)` | 1 — rotation |
| the same four | `OPTICAL: cap centres (89.11, 124.46) and (166.89, 131.54), x extremes 17.11 and 238.89 · fit k = 25 below the 26.57 limit · 128 ± (k + s)/√2 = 128 ± 38.89; ± 72` | 2 — fit |
| `logo-stacked.svg` | `OPTICAL: every vertex of both hooks · 45 degree rotation baked into path data · (u,v) → (296 + (u+v)/√2, 104 + (v−u)/√2)` | 1 — rotation |
| `logo-stacked.svg` | `OPTICAL: cap centres (257.11, 100.46) and (334.89, 107.54), x extremes 185.11 and 406.89 · fit k = 25 below the 26.57 limit · 296 ± (k + s)/√2 = 296 ± 38.89; ± 72` | 2 — fit |
| `logo-favicon.svg` | `OPTICAL: every vertex of both hooks · 45 degree rotation baked into path data · (u,v) → (128 + (u+v)/√2, 128 + (v−u)/√2)` | 1 — rotation |
| `logo-favicon.svg` | `OPTICAL: arc ends at (74.02,181.98) and (181.98,74.02) ± 41.02 and ± 18.39 · semicircle ends rounded up so each chord is at least 2r · 58/√2 = 41.012 → 41.02; 26/√2 = 18.385 → 18.39` | 3 — chord rounding |

**Surviving flags:** 2 distinct reasons per file, against construction.md § Precedence's ceiling of about six. No painted vertex in the master sits within 0.5 of a multiple of 8, which is how k was chosen; the stacked lockup's shifts are multiples of 8 and keep every residual; no favicon vertex sits within 0.98 of a multiple of 16. **Flags in a separate dark master:** `n/a — no dark master; D1 is state 1, see [Dark inversion](#dark-inversion)`.

### The nine corrections

| # | Correction | Status, and how it was answered |
|---|---|---|
| 1 | Overshoot at a shared edge | n/a — no flat form shares an alignment edge with a curve; the caps continue the walls tangentially as one stroke |
| 2 | Whole-shape size matching | n/a — the two hooks are congruent by point reflection |
| 3 | Apex centring | n/a — no apex; the mark is point-symmetric about (128,128) and centred exactly |
| 4 | Horizontal strokes read heavier | declined — master: the walls run at 45°, so the only horizontal tangent is one point of each rotated cap; thinning it by 0.96 makes the inner cap a rotated ellipse for a difference not visible on the 256 px render |
| 4 | the same, `logo-favicon.svg` | declined — at w 32 the thinning is 1.28 units, 0.08 device px at 16 px; the correction is below the resolution of every size this variant renders at (reproduction.md § The favicon's own spec) |
| 5 | Perpendicular stroke width | value — 24 exactly in the master and 32 in the favicon: every wall is built in the (u, v) frame and rotated rigidly, so the perpendicular width is the declared weight; the horizontal run is 24 / cos 45° = 33.94. The 2% diagonal thickening is declined: 0.48 at w 24 is under the 0.5 snap tolerance, and 0.64 at w 32 is 0.04 px at 16 px |
| 6 | Placement inside a drawn container | n/a — no drawn container; the app icon composites at export (`SKILL.md` § Question 4's consequences) |
| 7 | Corners and joins | value — the caps meet the walls tangentially; every square-cut end meets its stroke at 90°; no ink join under 60°; no acute aperture, so no trap |
| 8 | Rotation | value — a rigid 45° rotation holds area; corrections 1 and 4 re-derived from the final orientation, rows 1 and 4 |
| 9 | Optical sidebearings | n/a — no letterform in the mark; the wordmark is a single `text` run, where mark-types.md § Wordmark says correction 9 does not apply |

### Stroke and counters

| Field | Record | Source |
|---|---|---|
| Declared weight(s) | 24 (master); 32 (favicon) | construction.md § Stroke discipline; reproduction.md § The favicon's own spec |
| Construction | filled, one `path`, two subpaths, `fill-rule="evenodd"` | construction.md § The knockout, and the way it fails silently |
| Narrowest ink | 24 | the declared weight, measured perpendicular (correction 5) |
| Widest ink | 24 — walls and caps share the weight | half-ring h − c = 72 − 48 |
| Thick–thin axis | n/a — 1×, uniform | construction.md § Stroke discipline |
| Counter count at 256 | 3 open counters, 0 enclosed: the slot between the two walls, and the round gap around each wall's end inside the other hook's cap. They are one connected negative region | construction.md § Counter discipline |

| Counter | Family | Narrowest width | Clears | Source |
|---|---|---|---|---|
| Slot between the walls | parallel straight | 36 | target 32.72 | v −18 … 18, `2s − w` |
| Wall end to the other cap's inner arc (two) | concentric round | 36 | target 32.72 | `c − w/2` = 48 − 12 |
| Favicon: slot between the walls | parallel straight | 52 | target 40.96 | `2r` = 2 × 26 |
| Favicon: the two cuts | parallel straight | 45.25 | target 40.96 | 32 × √2 |

### Silhouette

Computed analytically (reproduction.md § Mono collapse, M4): half-ring and wall areas in closed form; hull by monotone chain over the nodes plus densely sampled arc points.

| Field | `logo-mark.svg` | `logo-favicon.svg` |
|---|---|---|
| Ink area | 11447.8 = 2 × (π(72² − 48²)/2 + 24 × 2k) | 15319.7 = 2 × (π(58² − 26²)/2 + 32 × (2L − g)) |
| Convex hull area | 25135.1 | 28280.6 |
| Ratio | 0.455 | 0.542 |
| Deliberate primitive? | n/a — under the M4 gate of 0.85 | n/a — under it |

### Derivation answers for the anti-slop patterns

| Pattern | Applies? | Test A — what produced this number | Test B — what is left when the feature is removed |
|---|---|---|---|
| 1 — circle with a gap | n/a — no interrupted ring: each hook's arcs sweep 180° about their own centre, under the 270° signature; the favicon's likewise | n/a — no gap to derive | n/a — no ring to close |
| 9 — hexagon container | n/a — no hexagon, no container | n/a — no container | n/a — no container |
| 6 — the lens | n/a — no lens, and no keyword in the brief | n/a — no lens geometry | n/a — Test B does not apply to this pattern |
| 8 — the loop | yes, as a risk: two equal-radius arc systems on a diagonal. Source passes: no subpath carries equal-radius arcs of opposite sweep meeting within 16 of (128,128), and no subpath self-intersects. The render reads mildly as a tilted `∞` at 16 px, see C7 | strict form: s = (2c + w)/4 = 30 with c = 48 from the 32.72 target; k = 25 from the 26.57 fit and the snap rule. Favicon: r 26 and R 58 from the 40.96 target and the live-area fit, cut 32√2 | n/a — Test B does not apply to this pattern |

Source signatures for the other six: pattern 2, no gradient anywhere (the indigo accent's hue, 243°, sits in the 235–340° band, but the test fires only on gradient stops and the masters carry no colour); pattern 3, no alpha; pattern 4, no 0.577 or 0.500 slopes, every straight segment is at slope 1; pattern 5, no circles or connectors; pattern 7, no letterform, and the 45° and 135° angles each appear many times; pattern 10, one `currentColor` fill per file.

### Type-specific records

| Field | Applies to | Record |
|---|---|---|
| Base sidebearing `s` | monogram | n/a — geometric |
| Container clearance at the letterform's nearest point, after correction 6 moved it | monogram | n/a — geometric, no container |
| Wordmark model | wordmark variant | single `text` run (mark-types.md § Wordmark) |
| Tracking | wordmark variant | `letter-spacing` 1.56 at `font-size` 31.34, `t` = 0.05 |
| Fit | wordmark variant | measured on the verification render: ink edge 223.94, Δ −0.06 to 224, fit × 1.0003; the renderer applies no trailing letter-spacing step (measured by the harness) |
| Row asymmetry | wordmark variant | the anchor x 32 is an origin, not an ink edge; fitting the right ink edge to 224 does not put the left ink on 32; the readout's left value 32.00 is the anchor from `getBBox()`, not ink (see Checks recorded unrun). Mixed case: cap `M` and `L` and the ascenders of `i` and `k` stand above the x-height; the `g` descends below the baseline |
| The one custom detail | wordmark variant | declined — the chain-link mark is the brand's detail, and the wordmark's job is to carry the declared face for the φ measurement and the lockups. A drawn detail beside the type would put a second mark next to the hooks in both lockups; anti-slop.md Test B calls that decoration |
| Rule applications | abstract | n/a — geometric |

### Path complexity and reuse (reproduction.md § Path complexity)

| File | Nodes | Reuse ratio (distinct / counted) | Long `C` runs |
|---|---|---|---|
| `logo-mark.svg` | 16 (8 · 8) | 24 / 48 = 0.50 | none, no `C` |
| `logo-favicon.svg` | 12 (6 · 6) | 18 / 32 = 0.56 | none |

Both under the 28-per-contour, 56-per-file and 24 redraw-signal ceilings, and under 0.75. Read off the verification render's readout.

## Variants

| File | Intended use | `viewBox` | Aspect | Minimum size | Source of the minimum |
|---|---|---|---|---|---|
| `logo-mark.svg` | the mark alone, above 48 px; source of every raster above 48 px | `0 0 256 256` | 1:1 | 14.22 px by formula; at 48 px and below use `logo-favicon` | reproduction.md § Mark alone: narrowest counter 36, `256 × 2 / 36` = 14.22; ink 24, `256 / 24` = 10.67. The exporter routes every size at or below 48 px to the favicon (`SKILL.md` § Step 6.5) |
| `logo-full.svg` | horizontal lockup: README headers, docs, slides | `0 0 1092 256` | 4.27:1 | 182 px wide | derived from its components — see Lockup measurements |
| `logo-stacked.svg` | stacked lockup: square-ish slots | `0 0 592 344` | 1.72:1 | 148 px wide | derived — same |
| `logo-wordmark.svg` | the name alone | `0 0 256 256` | 1:1 | 180 px artboard | measured — the type-side cap minimum of 16 px against a cap height of 22.88 on the artboard: `16 × 256 / 22.88` = 179.04, up to 180 |
| `logo-mono-black.svg` | one-value use on light grounds | `0 0 256 256` | 1:1 | inherits `logo-mark`'s, 14.22 px | the `currentColor` binding — same geometry, `color="#000000"` |
| `logo-mono-white.svg` | one-value use on dark grounds | `0 0 256 256` | 1:1 | inherits, 14.22 px; specified up to 355 px | same, `color="#ffffff"`; D1 state 1 below the 356 px threshold |
| `logo-favicon.svg` | favicon and every raster at or below 48 px | `0 0 256 256` | 1:1 | 11.31 px by formula; specified for 16 … 48 px | reproduction.md § The favicon redraw: the cuts, 45.25, `256 × 2 / 45.25` = 11.31; slot 52, 9.85; ink 32, 8 |

Mono variants diffed against `logo-mark.svg`: the only difference is the `color` attribute on the root `svg`.

### Lockup measurements

| Field | Record |
|---|---|
| `k` — mark's rendered height ÷ lockup cap height | full: 256 / 96 = 2.67 · stacked: 256 / 64 = 4 (the mark's 256-unit artboard, which is what its minimum is stated on) |
| Cap-height minimum from the mark side | 14.22 / 2.67 = 5.33 px (full), 14.22 / 4 = 3.56 px (stacked) |
| `φ_ink` — narrowest ink ÷ cap height | 34 / 256 = **0.1328** — the `a`'s bowl, near its join to the stem |
| `φ_ctr` — narrowest counter ÷ cap height | 32 / 256 = **0.1250** — the `a`'s upper channel between its terminal arc and its bowl |
| How φ was measured | on 2026-12-01, earlier in this branch, in the sheet's Chromium (build 1255): the declared face at 700 rendered at a 256 px cap height and scanned along fixed columns through each glyph. Not on the wordmark file's own 256 px render, where the cap height is 22.88 px and a stroke is about 3 px, too coarse to measure. Face, weight, string and engine are unchanged in this set, and the lockup ink runs re-measured now (131.51: 12 … 802 from the anchor; 87.67: 8 … 535) match that run |
| Cap-height minimum from the type side | max(1 / 0.1328, 2 / 0.1250) = max(7.53, 16.00) → round up to the next 4 px → **16 px** |
| Lockup `viewBox` width ÷ cap height inside the lockup | full: 1092 / 96 = 11.375 · stacked: 592 / 64 = 9.25 |
| Lockup width minimum | full: max(5.33, 16) × 11.375 = **182 px** · stacked: max(3.56, 16) × 9.25 = **148 px** |
| Lockup's own size status | derived from its components — the mark side from `k`, the type side from the wordmark's `φ`. The lockup is not size-tested on the contact sheet. |
| Composition check (render) | Chromium render of both files at 1:1, read back. Full: mark ink x 17 … 239, type ink x 283 … 1072, gap 44 ≈ half the cap height, right margin 20 against the mark's 17 on the left; cap 80 … 176 centred on the mark's 128. Stacked: mark ink centred on 296, y 35.5 … 172.5; type ink x 32 … 557, margins 32 and 35; type top 220, 47.5 below the mark. Composition holds |
| Typeface the `φ` values were measured against | DejaVu Sans Bold, 700 |

### Favicon

The favicon is a redraw, not a scale: two J-hooks of weight 32 on one shared 45° axis, point-symmetric through (128,128), caps of outer radius 58 and inner 26 centred at (74.02,181.98) and (181.98,74.02), each wall stopping 45.25 short of the other hook's cap end.

| Feature dropped | Why, in reproduction terms |
|---|---|
| the interlock — each wall entering the other hook's cap | at the favicon's w 32 and the dark target 40.96, a cap wrapping the other wall needs wall + gap + wall + gap + wall = 3 × 32 + 2 × 40.96 = 177.92 across it, 79% of the 224 live area, which is the two-counter case reproduction.md § The favicon's own spec caps at one. It does not fit at all: c 56.96, h 88.96 and the pitch s = (2c + w)/4 = 36.48 put one axis's half-extent at s/√2 + h = 114.76 or more at any rotation, past 112, before the hooks overlap. So the hooks share one axis and face each other across one slot |
| the offset between the two walls' axes | follows from the row above: with the interlock gone, both walls sit on the one slot, 52 wide (3.25 px at 16 px) |
| the master's weight 24 | at 16 px a 24-unit wall is 1.5 device px and splits across two half-covered rows at any offset; the favicon spec's 32 is 2 px and keeps one full row |
| the two-arc half-turns | each cap is one semicircle; F2 needs fewer than the master's 16 nodes, and four mid-arc nodes would bring it to 16. The chord-equals-2r case is kept exact by rounding the end offsets up (41.02, 18.39), so SVG centres each arc on its chord |
| correction 4 and the 2% diagonal thickening | declined — 0.08 px and 0.04 px at 16 px, below the resolution of every size this variant renders at |

| Field | Record |
|---|---|
| Nodes — favicon / master | 12 / 16 (F2 pass) |
| Counters — favicon / master | 1 / 3 by construction.md's count (the slot; its two cuts open it to the outside), and 1 / 2 by the cross-section count reproduction.md § The favicon's own spec budgets: no section of the favicon crosses more than one gap, a section across either cap of the master crosses two. F3 passes by both counts |
| Subpaths shared with the master | none (F1 pass) |
| Declared weight | 32 |
| Ink reaches the live-area bounds on its longer axis | graded on the geometry box; filled, the two boxes coincide: the readout reads 16.02 … 239.98 on both axes. The arcs are drawn at their chord's half-length, 58.011, so with the centres on (74,182) the ink would spill 0.011 past 16 and 240; the centres sit 0.02 inside, leaving the ink 0.01 short of each bound by arithmetic and 0.02 by the readout's getBBox, 0.001 device px at 16 px. Recorded as a deviation of 2-dp precision, not a pass on the nose |
| Uniform weight | recorded as `declined` under correction 4 in [The nine corrections](#the-nine-corrections) |
| Favicon critique pass | two renders, read back (scratch sheet, not committed): slot A the shipped favicon, slot B a closed-link alternative (the same caps joined into one stadium ring, 8 nodes), slot C the master. **C1** — slot A at 16 px: walls 2 px, the slot and both cuts open on both grounds, two hooks facing across one slot; it reads as a link, more plainly than the master, which at 16 px reads as a slanted `S` squiggle. Judgement finding: it is the same idea, two hooks making one link, but not the same silhouette as the master, because the interlock could not be carried. Slot B read as a capsule outline, V3's rejected reading, and was not taken. **C2** — the 20 and 24 px cells hold the same reading, counters open; read at device-pixel-ratio 1, see Checks recorded unrun. **C3** — the mono columns carry the same structure; M3 Δmax 0/255 over 15919 ink px. **C9** — render 1 flagged the live area as outside (ink 15.99 … 240.01, the arc rounding above); fixed by moving the cap centres 0.02 inward; render 2 reads inside, no other `warn` or `bad` row. **C10** n/a — geometric |

### Raster set

| File | px | Rasterised from | Intended slot | Status |
|---|---|---|---|---|
| `favicon-16.png` | 16 | indigo-resolved copy of `logo-favicon.svg` (`currentColor` → `#4F46E5`) | `<link rel="icon" sizes="16x16">` | written — 16 × 16, corners transparent, ink `#4F46E5` |
| `favicon-32.png` | 32 | indigo-resolved copy of `logo-favicon.svg` | `<link rel="icon" sizes="32x32">` | written — 32 × 32, corners transparent, ink `#4F46E5` |
| `favicon-48.png` | 48 | indigo-resolved copy of `logo-favicon.svg` | legacy browser tab | written — 48 × 48, corners transparent, ink `#4F46E5` |
| `favicon.ico` | 16/32/48 | indigo-resolved copy of `logo-favicon.svg` | site root, for hosts that ignore `favicon.svg` | written — three PNG frames, 16 / 32 / 48 |
| `apple-touch-icon.png` | 180 | indigo-resolved copy of `logo-mark.svg` | iOS home screen | written — 180 × 180, corners transparent, ink `#4F46E5` |
| `icon-128.png` | 128 | indigo-resolved copy of `logo-mark.svg` | **NuGet package icon**, packed as `icon.png`; NuGet asks for PNG, JPEG or GIF of at most 1 MB and recommends 128 × 128 | written — 128 × 128 RGBA PNG, 3260 bytes, corners transparent, ink `#4F46E5`; outside the exporter's fixed list, produced with the exporter's own `rsvg-convert` argv `-w 128 -h 128` |
| `icon-192.png` | 192 | indigo-resolved copy of `logo-mark.svg` | web app manifest; the README logo | written — 192 × 192, corners transparent, ink `#4F46E5` |
| `icon-512.png` | 512 | indigo-resolved copy of `logo-mark.svg` | web app manifest, splash | written — 512 × 512, corners transparent, ink `#4F46E5` |
| `icon-1024.png` | 1024 | indigo-resolved copy of `logo-mark.svg` | app store listing | written — 1024 × 1024, corners transparent, ink `#4F46E5` |

Why indigo-resolved copies: the masters paint in `currentColor`, which has no inherited `color` inside a rasteriser, an `<img>`, a NuGet gallery tile or a home-screen icon, so it renders black. Every raster comes from a temporary copy of its source with `currentColor` replaced by the light-ground value `#4F46E5`; the committed SVGs keep `currentColor`. The exporter ran against a scratch directory holding those two copies, and its output was copied into `assets/brand/`. Each PNG was read back for its size, its transparent corners and its ink colour. All the rasters are the light-ground colour; none is a dark variant.

| Field | Record |
|---|---|
| Rasteriser used | rsvg-convert 2.60.0 (librsvg), through `export-raster.mjs` (logo-design 1.33.0), exit 0 |
| Sizes at or below 48 px come from the favicon redraw | yes — the exporter's fixed routing; never the master |
| Files written | 8 by the exporter, plus `icon-128.png` with the same converter and argv — 9 |

### Print minimums

`n/a — Q4 named no print or embroidery process`

## Colour

### Binding

`docs/design/MASTER.md` is absent. At Step 0 the user took the second legal answer (`SKILL.md` § Step 0 item 2), **a direction to propose against**: "one accent, deep indigo". The values below were **proposed against that direction and confirmed by the user**. They are not a design system; running `ui-design-system` would still produce a better-integrated result.

The masters bind every paint to `currentColor` (construction.md § Colour binding). The values below are what `color` resolves to at the call site and in the rasters; they never appear in a committed SVG.

| Role | Source | Resolved value |
|---|---|---|
| Mark on light | proposed against the user's direction, confirmed | `#4F46E5` |
| Mark on dark | proposed against the user's direction, confirmed (a lighter tint of the same accent) | `#A5B4FC` |
| Accent, two-colour derived variants only | n/a — no second value | n/a — single-value mark |
| Background pairings tested | the two grounds the mark is specified for | `#FFFFFF` (light), `#0B1020` (dark) |

### Contrast

WCAG relative luminance, sRGB linearised; ratio = (L_hi + 0.05) / (L_lo + 0.05).

| Variant | Against | Ratio | Clears 3:1 (WCAG 2.2 SC 1.4.11) |
|---|---|---|---|
| mark on light, `#4F46E5` (L 0.11700) | `#FFFFFF` (L 1.00000) | **6.29** | yes |
| mark on dark, `#A5B4FC` (L 0.47670) | `#0B1020` (L 0.00546) | **9.50** | yes |
| not specified: `#4F46E5` | `#0B1020` | 3.01 | technically yes, by 0.01; not a specified pairing, see Misuse |
| not specified: `#A5B4FC` | `#FFFFFF` | 1.99 | **no**; see Misuse |

### One-colour print and mono

| Field | Record |
|---|---|
| Mono collapse M1 — every paint is `currentColor` | yes, every SVG in the set: one `fill="currentColor"` per painted element, no alpha, no blend, no gradient |
| M2 — no element's geometry wholly inside another's | mark, mono, favicon: n/a — one path each, the two hooks are subpaths of it. Lockups: the `text` and the `path` sit side by side or stacked; neither bounding box nests in the other, so M2a passes and M2b is not reached |
| M3 — inversion identity at 256 px | `logo-mark.svg` **1/255** (12058 ink px), `logo-favicon.svg` **0/255** (15919 ink px), from the verification render's readout; both under the 2/255 gate. `logo-wordmark.svg`: the drawn geometry has nothing to grade (type only); the type's share is UNRUN — whole-file Δmax 18/255 on 770 px is glyph rasterisation, which reproduction.md § Mono collapse records unrun until the type is outlined |
| M4 — ink ÷ hull | recorded in [Construction § Silhouette](#silhouette) |
| One-colour print | n/a — no print process named at Q4 |

### Dark inversion

| Field | Record | Source |
|---|---|---|
| `r`, the reversed-weight compensation rate | default — the rate pinned in reproduction.md § r is pinned at 3% | reproduction.md § r is pinned at 3% |
| `r · w` for this mark | 0.72 (master, w 24); 0.96 (favicon, w 32) | 0.03 × w |
| Fork threshold at this `w` and `r` | ⌈256 / 0.72⌉ = 356 px (master); ⌈256 / 0.96⌉ = 267 px (favicon) | reproduction.md § When the dark variant forks |
| **D1 — the dark fork** | **no fork, below the threshold (state 1)** — `logo-mono-white` is byte-identical to `logo-mono-black` apart from the resolved `color`; the dark variant, and the mark resolved to `#A5B4FC`, are specified up to 355 px, where the compensation is under one device pixel. The favicon renders at 48 px at most | reproduction.md § Three states, not two |
| **D2** — every counter reduced by `r · w` still clears its target | master 36 − 0.72 = 35.28 ≥ 32; favicon slot 52 − 0.96 = 51.04 ≥ 40, cuts 45.25 − 0.96 = 44.29 ≥ 40 | reproduction.md § The two tests, D2 |
| Counters drawn at target plus compensation | yes — 36 ≥ 32.72 and 45.25 ≥ 40.96 | reproduction.md § The counter consequence |

## Clearspace & minimum sizes

Per-variant minimum sizes are in the [Variants](#variants) table, with their sources.

### Clearspace

| Field | Record |
|---|---|
| Largest **enclosed** counter | none: the slot and the two round gaps open to the outside between the wall ends and the caps |
| Widest axis of it | n/a — no enclosed counter |
| Rounded up to a whole grid unit | n/a — no enclosed counter |
| Floor applied? | yes — no qualifying enclosed counter (reproduction.md § Clearspace, "Enclosed") |
| **Clearspace** | 64 units = 25% of the mark's rendered size |
| Datum | the artboard edge, per reproduction.md § Clearspace — never the ink, and the live area's margin is not counted toward it |
| For the lockup | 64 / 256 × 256 = 64 units on all four sides of the lockup's bounding box, where the mark's height inside both lockups is its full 256-unit artboard: 64 / 1092 of the full lockup's width, 64 / 592 of the stacked one's |

### The counter floor

n/a — every counter clears the target (32.72 at w 24, 40.96 at w 32); no counter relies on the 16-unit floor, which a 24-unit weight forfeits anyway and which a dark variant and a favicon both rule out.

## Misuse

| Do not | What breaks, in this mark's terms |
|---|---|
| Render `logo-mark` below 14.22 px, or at 48 px and below where `logo-favicon` exists | the 36-unit gaps fall under 2 device px and the 24-unit walls split across half-covered rows; at 16 px the master already reads as a slanted `S` squiggle |
| Scale the master down to favicon size | the interlock needs 177.92 units across each cap at the favicon's weight and does not fit; the favicon drops it and carries one 52-unit slot and two 45.25-unit cuts at w 32 instead |
| Place ink closer than 64 units (25% of the mark's size) | the mark's open gaps are 36 wide; anything nearer than 64 sits inside the distance the eye already reads as part of the link |
| Recolour, add a gradient, a filter, or a shadow | the mark is one `currentColor` path; a second value or alpha fails M1 and the mark stops being the same in one-colour use |
| Use it on a ground under 3:1 | `#A5B4FC` on white is 1.99; `#4F46E5` on `#0B1020` is 3.01, one hundredth over the line, so use `#A5B4FC` on dark grounds. The indigo rasters are for light grounds |
| Use the white or `#A5B4FC` mark on dark above 355 px | at 356 px and above the dark-ground compensation (0.72 units) reaches a device pixel; D1 is recorded as state 1 only below that |
| Paint `logo-mark.svg` where `color` is not set | `currentColor` falls back to black in an `<img>`, a rasteriser or a NuGet tile; use the rasters or set `color` |
| Rotate the mark off its 45° axis or straighten it | V2, the same hooks at 0°, read as the letter `S`; the diagonal is what keeps it a link |
| Reset the wordmark or the lockups in another face | φ_ink 0.1328, φ_ctr 0.1250, the 16 px cap minimum, the 180 / 182 / 148 px minimums and the 1.0003 fit were all measured against DejaVu Sans Bold |
| Use the `text`-bearing wordmark or lockups where the webfont is not guaranteed | outline conversion has not been performed — see [Production handoff](#production-handoff) |

## Production handoff

### Outline conversion — not performed

**This skill has no font engine and does not convert type to outlines. That is an explicit non-goal, not an oversight.** Where this mark ships a `text` element, the master resolves against the declared webfont at render time. **Outline conversion has NOT been performed here.** It must happen before the mark is used anywhere the webfont is not guaranteed — print, embroidery, a third party's site, an email client. Until it has, a `text`-bearing wordmark is not a finished asset.

This paragraph ships with the template and is not edited or removed. Where the mark carries no `text` element, add one line under it: `n/a — no text element in any variant`.

### Typeface

| Field | Record |
|---|---|
| Family | DejaVu Sans, chosen at Step 0 item 8 from the faces installed on the render machine (`fc-list`: DejaVu Sans Book and Bold among them). It is sturdy at small sizes, and its open, even strokes sit beside the mark's single weight |
| Weight | 700 (Bold) |
| `letter-spacing` | wordmark 1.56 @ 31.34 · full lockup 6.58 @ 131.51 · stacked 4.38 @ 87.67 — `t` = 0.05 in all three |
| Fallback stack | `'DejaVu Sans', Verdana, sans-serif` |
| Resolves on the render machine | yes — the verification sheet's readout: "available — "DejaVu Sans" resolved; the widths below are the declared face"; `document.fonts.check` true for all three sizes |
| The seven slots `SKILL.md` § Step 0 item 8 names | `φ_ink`, `φ_ctr`, `k`, both cap-height minimums, the width minimum and the wordmark Fit all carry values, because the face resolved |
| Install step for another render machine | install DejaVu Sans (Debian and Ubuntu: `fonts-dejavu-core`), check with `fc-list \| grep "DejaVu Sans"` |
| Licence / where it is hosted | DejaVu Fonts licence, the Bitstream Vera licence with the DejaVu changes in the public domain: free to use, embed and redistribute. Not hosted by this project; it is a system face here and is absent on GitHub's and NuGet's renderers, a further reason the outline conversion above must happen before the wordmark or the lockups are used there |

### Trademark clearance — not performed

**No trademark, design-mark or prior-art clearance has been performed, and nothing in this skill measures collision with an existing mark.** A vision pass over a contact sheet can notice a resemblance it happens to recognise; that is not a search, and it did not run as one here. Clearance is a step for counsel, before the mark is used commercially or filed.

This paragraph ships with the template and is not edited or removed.

### What the renders settled

Renders read back: the candidate renders (two, then one for V1 to V3), the favicon pass (two, scratch sheet), the Step 7 verification of the final set (`logo-mark`, `logo-favicon`, `logo-wordmark`, one render, nothing to re-verify) and a 1:1 render of both lockups for composition. Playwright MCP is broken on this machine; the sheet was rendered by a Playwright script against Chromium build 1255, which waits for `data-sheet-ready` and takes the full-page and `#readout` shots the template asks for.

| Check | Result |
|---|---|
| C1 — same mark in the smallest column | master: the walls stay separate and the gaps open at 16, 20 and 24 px on both grounds, but at 16 px it reads as a small slanted `S`. Favicon: holds, fills the cell; same idea, different silhouette, see [Favicon](#favicon) |
| C3 — mono columns | the same structure as the colour columns, both files |
| C4 — dark ground | no gap closes on the dark columns; white reads slightly bolder, ink growth not visible at these sizes |
| C5 — optical balance | point-symmetric and centred on 128; the vertical extent 59.53 … 196.47 makes it read wide and low-weighted against a square slot. Judgement finding, accepted at Step 5 |
| C6 — horizontal thinning, two largest columns | correction 4 declined; at 64 and 256 px nothing reads heavier on the cap tangents |
| C7 — reads as a cliché | pattern 8's tell, mild: at 16 px the slanted hook pair reads near a tilted `∞` or an `S`-swirl. At 256 px it reads as two hooks. None of the other nine |
| C8 — resembles a mark the model recognises | vision pass only, never a trademark search. Close to the generic hyperlink icon of common UI icon sets, heavier and with square-cut ends; fewer stock icons look like this exact J-pair. Mildly an `S`-swirl or an infinity sign at 16 px. The favicon is close to the same hyperlink icon, and can read as a "broken link". Worth naming to counsel |
| C9 — `warn` and `bad` readout rows | the only flagged row is the wordmark's M3, UNRUN because it is type only; answered under M3 above |
| C10 — the letter, read cold | n/a — geometric |
| M3 | master 1/255, favicon 0/255 |
| Live area | master x 17.11 … 238.89, y 59.53 … 196.47; favicon 16.02 … 239.98 both axes; wordmark ink x 32 … 223.94; all inside 16 … 240 |
| Wordmark fit | 1.0003, ink edge 223.94 |

### Checks recorded unrun

| Check | Why it could not be run | What would decide it |
|---|---|---|
| `text` element top and bottom extents | `getBBox()` returns the layout box — ascent to descent — not tight ink, and the relation between them is a property of the face | UNRUN — nothing available in this skill; outline the type and the path's box decides it |
| `text` element left extent | the anchor is an origin, not a painted edge; a negative left sidebearing puts ink to the left of it | UNRUN — the anchor x 32 is graded as a chosen value only; outline the type to grade the ink |
| `text` element right extent | graded on the harness's `ink edge` | recorded: 223.94 on the verification render |
| Stroked containment, indeterminate | n/a — nothing is stroked | n/a — filled marks, the two boxes coincide |
| Cold read of the mark and the favicon | the renders were graded by the agent that drew the marks and knew the intent; C7 and C8 above are its own reading | UNRUN — a viewer who has not seen the brief, shown the 256 px and 16 px bands |
| C2 — device-pixel-ratio rasters | the sheet's 20 and 24 px cells were read (they hold, for the master and the favicon), but they are rendered at device-pixel-ratio 1; no browser at device-pixel-ratio 1.25 or 1.5 rasterised a nominal 16 px favicon | UNRUN — a screenshot of `logo-favicon.svg` at 16 CSS px with `deviceScaleFactor` 1.25 and 1.5 |
| M3, the type's share | glyph rasterisation is not symmetric under inversion in this engine | UNRUN — the type is not outlined; outline it and M3 decides the whole wordmark file |
| C8 beyond the vision pass | the vision pass sees, it does not search | UNRUN — trademark clearance by counsel; see above |

### Still to do

| Step | Status |
|---|---|
| Outline conversion | **not performed** — see above |
| Trademark clearance | **not performed** — see above; name the hyperlink-icon resemblance from C8 |
| Declared face installed where the sheet renders | yes — DejaVu Sans resolved; the measured rows in Lockup measurements and Type-specific records carry values |
| Icon raster set exported | yes — 9 files, rsvg-convert 2.60.0, from indigo-resolved copies |
| NuGet package icon | wired: `Directory.Build.props` packs `assets/brand/icon-128.png` as `icon.png` into every packable project |
| Cold read by someone who has not seen the brief | not performed — see Checks recorded unrun |
| C2 at real device pixel ratios | not performed — see Checks recorded unrun |

## Asset manifest

| Path | Role | `viewBox` | Nodes | Distinct `OPTICAL:` reasons | Notes |
|---|---|---|---|---|---|
| `assets/brand/logo-mark.svg` | master | `0 0 256 256` | 16 | 2 | reuse 0.50; byte-identical to the chosen V1 |
| `assets/brand/logo-wordmark.svg` | wordmark | `0 0 256 256` | 0 (one `text`) | 0 | DejaVu Sans 700, 31.34, ls 1.56 |
| `assets/brand/logo-full.svg` | horizontal lockup | `0 0 1092 256` | 16 | 2 | aspect 4.27:1; `k` 2.67; mark path identical to the master |
| `assets/brand/logo-stacked.svg` | stacked lockup | `0 0 592 344` | 16 | 2 | aspect 1.72:1; `k` 4; mark x + 168, y − 24 |
| `assets/brand/logo-mono-black.svg` | mono, light grounds | `0 0 256 256` | 16 | 2 | `color="#000000"` on the root |
| `assets/brand/logo-mono-white.svg` | mono, dark grounds | `0 0 256 256` | 16 | 2 | `color="#ffffff"` on the root |
| `assets/brand/logo-favicon.svg` | favicon redraw | `0 0 256 256` | 12 | 2 | reuse 0.56 |

| Field | Record |
|---|---|
| Files in the set | 7 SVG |
| Every variant carries `role="img"` and an `aria-label` naming the product | yes, the favicon included |
| No `width` or `height` on any root `svg` element | yes |
| No empty groups, unreferenced `defs`, or surviving construction geometry | yes |
| Mono variants diffed against their source | only the root's `color` attribute differs |
| Every variant's ink sits inside the live area | mark and favicon on the geometry box, which equals the ink box for a filled path; the wordmark's right edge on `ink edge` 223.94, its other extents in Checks recorded unrun; the lockups are not on the 256 artboard and were checked for composition only |
| Raster files recorded in [Raster files](#raster-files) | 9 |

### Raster files

| Path | px | Rasterised from | Bytes |
|---|---|---|---|
| `assets/brand/favicon-16.png` | 16 | `logo-favicon.svg`, indigo-resolved | 433 |
| `assets/brand/favicon-32.png` | 32 | `logo-favicon.svg`, indigo-resolved | 788 |
| `assets/brand/favicon-48.png` | 48 | `logo-favicon.svg`, indigo-resolved | 1229 |
| `assets/brand/favicon.ico` | 16/32/48 | `logo-favicon.svg`, indigo-resolved | 2504 |
| `assets/brand/apple-touch-icon.png` | 180 | `logo-mark.svg`, indigo-resolved | 4668 |
| `assets/brand/icon-128.png` | 128 | `logo-mark.svg`, indigo-resolved | 3260 |
| `assets/brand/icon-192.png` | 192 | `logo-mark.svg`, indigo-resolved | 4937 |
| `assets/brand/icon-512.png` | 512 | `logo-mark.svg`, indigo-resolved | 14039 |
| `assets/brand/icon-1024.png` | 1024 | `logo-mark.svg`, indigo-resolved | 30913 |

| Field | Record |
|---|---|
| Files in the raster set | 8 of 8 from the exporter, plus `icon-128.png` |
| Every raster's source appears in the SVG manifest above | yes — `logo-mark.svg` and `logo-favicon.svg`, each through an indigo-resolved temporary copy that is not committed |
| Rasteriser used | recorded once in [Raster set](#raster-set) |

### Project files replaced

| Field | Record |
|---|---|
| Files replaced | none. `Directory.Build.props` gains the NuGet `PackageIcon` and `README.md` shows `icon-192.png`; both are additions, not replacements |
| Every replaced path was tracked and clean before the write | n/a — nothing was replaced |
| Slots found but skipped | none |
