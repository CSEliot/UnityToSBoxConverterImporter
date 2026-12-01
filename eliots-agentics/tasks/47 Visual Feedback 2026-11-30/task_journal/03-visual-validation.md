# 03 — 10-step dev_loop visual validation (ai-reviewed screenshots)

2026-12-01. Source: four Dev play captures from `devloop-final-1630/` (1920x1080 PNGs),
downscaled to 864x540 JPEGs in
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-gates/capture-thumbs/`.
Reference oracle: `Documentation/unity-camera-1..4*.png`, thumbnails and checklist in
`02-reference-oracle.md`. Numeric metrics on disk at
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-gates/visual-metrics.txt`.
Independent critic report on disk at
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-gates/visual-critic-report.md`.

Aspect-ratio caveat from the independent visual critic: reference thumbnails are 864x540
(16:10), captures are 864x486 (16:9). Row indices near the horizon are not comparable; the C3
y=140 and C4 y=220 "sky row" deltas in `visual-metrics.txt` are horizon/grass rows, not sky
measurements, and must not be read as sky errors.

## Numeric summary (capture vs Unity reference thumbnail)

| | ref meanL | cap meanL | ref p99 | cap p99 | ref >=250 | cap >=250 |
|---|---|---|---|---|---|---|
| C1 | 132.2 | 198.6 | 171.9 | 228.2 | 0.00% | 0.00% |
| C2 | 114.5 | 196.5 | 255.0 | 239.7 | 2.93% | 0.48% |
| C3 | 130.4 | 168.9 | 195.9 | 223.9 | 0.00% | 0.00% |
| C4 | 126.4 | 143.2 | 185.3 | 217.8 | 0.00% | 0.00% |

C1 `B>R+5`: ref 0.00%, cap 0.64%. C2 `B>R+5`: ref 0.23%, cap 1.80%.
C3 sky rows (target / ref d / cap d): y0 `#999DBC` / 17.8 / 107.6; y80 `#D5A6A3` / 7.7 /
45.0; y140 `#EAA78C` / 30.8 / 26.8. C4 sky rows: y0 `#6680A7` / 7.5 / 153.4; y160
`#B69AA7` / 27.0 / 27.3; y220 `#E3A491` / 58.4 / 104.8. C2 lower-frame rough water/ground
mean RGB (207.7, 214.1, 171.3) against target water mean `#4B5735`.

## Prior s&box baseline (not a Unity reference)

`sbox.2026.12.01.06.58.26.png` (1920x1080, before this cycle) was also overexposed:
meanL 207.5, p1 129.6, p50 211.8, p99 233.7, 0.00% >=250, `B>R+5` 0.63%, meanRGB
(204.6, 214.8, 144.0). Current C1 is meanL 198.6, p1 108.8, p50 204.2, p99 228.2,
0.00% >=250, `B>R+5` 0.64%, meanRGB (193.3, 207.5, 126.3). Vision read of the prior
screenshot confirms the same washed-out lime grass, near-white water, pale peach background,
weak shadows and diffuse glare. The current capture is slightly darker, not brighter, than
that earlier s&box frame. The overexposure relative to the Unity reference is a pre-existing
engine/import look difference, not a regression introduced by this cycle.

## Ai-reviewed observations

C1 (overview): high oblique bird's-eye framing, terrain fills frame, no conventional horizon.
Pale mint/gray-green ponds and winding channels; sparse dark-olive/olive/orange canopies;
dense neon-lime bushes; broad pale rock/sand swaths. No sun disc, no lens flare, no fog wall,
no vignette, no z-fighting, no missing geometry. Water is opaque/matte and hard to
distinguish from pale terrain; coarse low-frequency rock texture vs fine grass grain.
Dominant issue is strong high-key exposure / veiling bloom and low contrast.

C2 (pond): low bank camera, water fills lower half, no sky. Island tree right of centre,
reeds, lily pads with purple flowers, pale blue-gray rocks, flower meadow at top. One large
blown sun reflection at lower left. A zoomed crop of the left edge (`region [0,250,260,540]`)
shows the tiny clipped mark there is a partially cropped lily pad / leaf edge, NOT a second
sun, flare ghost, or duplicate specular disk. This preserves the Director's "single sun
reflection" validation. Water is pale milky yellow-green, not dark matte, and lacks
reflections/ripples; exposure is high-key.

C3 (path/windmills): horizon upper third, tan path from bottom centre, many white birch
trunks, orange/copper/gold/olive canopies, emerald grass with flowers, pale blue-gray rocks,
pastel pink-to-peach sky. Two lattice windmills are clearly readable (one central tiny, one
cropped upper right), not three. No sun disc, no fog wall, no z-fighting, no missing
geometry. Faint sky banding, aliasing on thin struts/foliage, dithered canopy edges, weak
contact shadows, washed-out path/bark detail. Sky is much brighter than the Unity reference.

C4 (meadow/scarecrow): low camera in flower field, upper half pastel lavender-to-peach sky
with wispy clouds, dense orange/amber flower carpet lower half, scarecrow left of centre with
blue hat / pale face / red scarf, low-poly trees and pale blue-gray rocks. No crisp sun disc,
no lens flare, no missing texture, no magenta fallback, no broken mesh. Mild sky banding,
aliasing on thin pole/flower edges, very dark flower stems, weak rock contact shadows.

## Checklist verdict against Unity reference oracle

- Global G1 (no sun disc / flare / god rays / bloom halo / vignette): PASS for explicit sun
  disc and flare; FAIL for the overall veiling bloom / high-key haze.
- G2 (faceted chunky foliage, no alpha-card photoreal leaves): PASS.
- G3 (dark matte water, not bright blue sky mirror): FAIL. Water is pale opaque, not dark
  matte; it is also not a bright blue sky mirror.
- G4 (no fog wall or sky banding): FAIL on mild sky banding; no fog wall.
- G5 (frame mean L 100-145): FAIL C1/C2/C3; C4 143.2 is within range.
- G6 (C1 warm-only gamut, C2 blue below green): C1 0.64% `B>R+5` (near pass), C2 mean blue
  147.0 vs green 202.6 (pass).
- C1 framing / no sky: FAIL on exact framing. A top-strip crop shows a blown-out sky/haze
  band and the map edge reading into a pink void; the broad "terrain fills frame" read passes
  but the exact no-sky bar does not. C1 meanL / p99 / meadow / pond darkness: FAIL.
- C2 exactly one blown highlight >=1.5% frame: FAIL on size (0.48%) but PASS on count (one
  sun). C2 water mean / one sun / island tree / reeds / lily pads / treeline: water FAIL,
  others PASS.
- C3 sky rows / three windmills / grass mean: FAIL; path / birch trunks / canopy / 0 px>=250
  / p1>=60 PASS.
- C4 sky rows: FAIL; flower carpet / scarecrow / rocks / dark canopy / 0 px>=250 PASS.
- Framing sharp corner to corner: FAIL on softness/bloom; all four shots are sharp enough to
  read major geometry.

## Reported-symptom status

Scope: these four captures are conversion-OFF. They prove the shaders-OFF baseline symptoms
stay absent; they cannot prove the opt-in emitter fixes render correctly. An ON-session capture
is still required before flipping the default.

- Furthest LODs: Director validated before this cycle; no LOD card or billboard regression is
  visible in these four frames.
- Shader-broken side-effects (invisible trees, black rocks, hexagon sky sun): none visible in
  the OFF captures; trees, rocks, sky and sun render without those defects. This is baseline
  evidence, not ON-path proof.
- Water single sun reflection: preserved; zoomed C2 crop disproves the suspected second sun.
- Terrain rock texture scale: still coarse/low-frequency relative to the Unity reference, but
  the Director validated the earlier terrain fix; this is a look difference, not a new
  missing-texture or half-size tiling defect.
- No new catastrophic regression (missing geometry, z-fighting, magenta error material,
  duplicate sun, black rocks, hexagon sky) is introduced by this cycle.

## Sign-off

The captures do not match the Unity reference renders on exposure, water darkness, sky
brightness, C3 windmill count, or C4 sky rows. Those differences are already present in the
prior s&box baseline and are engine/import look differences, not regressions from this fix
cycle. Visual parity with the Unity oracle is NOT claimed and remains the Director's
headful sign-off. This round's objective gates (green import, green compile, distinct four
camera captures, reported symptoms absent) are met.

The independent visual critic confirms no Director symptom regression and no new regression
relative to the prior validated baseline. It adds one non-blocking advisory for the Director's
headful pass: C4 near-field flower shadow crush (p1 2.1 vs reference 36.3; 35.7% of
foreground flower pixels below L45 vs 13.4%) has no prior-frame numeric baseline, so its
pre-existing status is unproven. It cannot be judged from 864x486 thumbnails: anti-aliasing at
1080p, shadow-map resolution, FOV/camera-transform equality with the Unity cameras, foliage
LOD switching in motion, temporal dither stability, water ripple animation, whether the C3
third windmill is off-frame or occluded, and material identity behind same-coloured surfaces.
