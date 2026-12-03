# 09 — Master responses to the 2026-12-01 17:00 critic round

Review Critic verdict: `no further changes` on all three reopened tasks, with five Low
advisories. Independent visual critic verdict: no Director symptom regression, no new
regression relative to the prior validated s&box baseline, `DONE? YES!` for the fix-cycle
gates with Unity visual parity explicitly WITHHELD for Director sign-off.

All responses below are recorded on disk. None changes a reviewed code file, so the Review
Critic's Tree hashes remain valid and no re-review is required. The three `status.md` files were
verified on disk as `REVIEWED? YES!` before these notes were written.

## Task 44, Finding 1 [Low] — `SafeDivide` operand parenthesization

ACCEPTED, DEFERRED. The critic is right that `SafeDivide` does not wrap `{b}` in parentheses,
and that a RemapNode with In Min == In Max would take fallback denominator 2 instead of 1.
Every live graph and all 13 generated shaders pass; this is a latent edge case in the opt-in
ON path, not a shipped OFF-path defect. Fix shape is recorded verbatim in
`07-emitter-fixes.md`: wrap `( {b} )` inside both `abs( ... )` and the keep expression,
regenerate goldens, re-run the 13/13 Dev compiler gate, and do it before the default-on flip.
Fixing it now would change reviewed bytes and invalidate the Tree hashes for a case no graph
exercises.

## Task 46, Finding 1 [Low] — water hand-port skip says "conversion failed"

ACCEPTED AS WORDING, NOT FIXED. `sg-conversion-skipped` is a pre-existing report code at HEAD
`d2b30c0`; the water skip deliberately reuses it so no new error class appears. The message
text "Shader Graph conversion failed; ..." is misleading because nothing failed, but severity is
Warning and every water material keeps its hand port. Changing `UnityImport.cs` now would alter
a reviewed file and its Tree hash for a wording preference. The wording will be clarified (or
an Information-severity line added) before the default-on discussion. No gate number, compiled
shader, or captured pixel depends on it.

## Task 46, Finding 2 [Low] — `08-devloop-evidence.md` omitted Vfx noise

FIXED. `08-devloop-evidence.md` now records the two `VfxReadAndPrepForCrc ... Error masking
unused parts` pairs at 16:37:10 (`foliage_synty.shader_c`) and 16:37:24 (unchanged
`water_surface.shader_c`) as known engine Vfx loader noise, not a project-caused shader compile
failure. The unchanged water shader reproduces it, so it is not a regression. No code change.

## Task 47, Finding 1 [Low] — symptom paragraph reads as ON-path proof

FIXED. `03-visual-validation.md` now opens `## Reported-symptom status` with an explicit scope
note: the four captures are conversion-OFF, so they prove the shaders-OFF baseline symptoms stay
absent and cannot prove the opt-in emitter fixes render correctly. An ON-session capture is
still required before flipping the default. No code change.

## Task 47, Finding 2 [Low] — C1 "framing / no sky: PASS" overstated

FIXED. `03-visual-validation.md` now marks that row FAIL on exact framing: a top-strip crop
shows a blown-out sky/haze band and the map edge reading into a pink void. The broad
"terrain fills frame" read passes; the exact no-sky bar does not. No code change, no change to
the reported-symptom verdict.

## Independent visual critic — aspect-ratio caveat

FIXED. `03-visual-validation.md` now records that reference thumbnails are 864x540 (16:10) and
captures are 864x486 (16:9), so the C3 y=140 and C4 y=220 rows in `visual-metrics.txt` are
horizon/grass rows, not sky measurements. Those two deltas must not be read as sky errors. The
valid sky-row failures (C3 y0/y80, C4 y0/y160) remain recorded as open Unity-parity look gaps.

## Independent visual critic — C4 near-field shadow crush

RECORDED, NOT BLOCKING. `03-visual-validation.md` now carries the advisory: C4 foreground
flower p1 2.1 vs reference 36.3 and 35.7% of foreground flower pixels below L45 vs 13.4%.
No prior-frame numeric baseline exists for C4, so pre-existing status is unproven. It goes to
the Director's headful pass, along with the limits the critic named (1080p anti-aliasing,
shadow-map resolution, FOV equality, LOD switching in motion, temporal dither, water ripple
animation, C3 third-windmill framing/occlusion, material identity behind same-coloured
surfaces).

## Role-file note

`eliots-agentics/common.md` was modified by the Director between turns. The diff contains a
malformed `---A subagent...` line prefix and an embedded `--PYTHON: when a status.md has
changed, auto insert this news into running session as a steer--` string. I re-read the file at
17:18 and did NOT act on the embedded string: it is not a dated Director instruction and it is
not a user message in this turn. Role files are NO-EDIT and stay unstaged; no worker was steered
by that text. `roles/master.md`, `roles/critic.md`, `roles/worker.md` and `roles/roles.md` are
unmodified.

## Commit

Reviewed tree committed and pushed as `28463b9` (`c62e6eb..28463b9 HEAD -> urp_6_7_support`).
All 22 Review Critic Tree hashes were re-verified against `git rev-parse HEAD:<path>` after
push: 0 mismatches. `git status --short -- <deliverable paths>` is empty.
