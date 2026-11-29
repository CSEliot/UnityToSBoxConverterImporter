# Task 38: Map Unity LODGroup screen-relative heights to s&box switch_threshold

## Description
VERIFIED (parent, 06:48): every generated .vmdl LODGroup uses switch_threshold 0.0 / 50.0 / 100.0 / 150.0 (census: 59x 0.0, 59x 50.0, 38x 100.0, 5x 150.0). Editor/Core/UnityLod.cs:18 FirstSwitchDistance = 0.0, :24 SwitchDistanceStep = 50.0, :38 SwitchDistance(level) = step*level; Editor/Core/UnityImport.cs:1084-1085 emits it; LOD levels come from mesh-name digits only. ZERO hits in Editor/Core for screenRelativeHeight or lODScreenPercentages. UnityImport.cs:560, :1074, :1096 already label this a NEW MAPPING.

Unity DOES carry real per-prefab data: Prefabs/SM_Env_Tree_Fruit_01.prefab !u!205 LODGroup m_LODs screenRelativeHeight 0.25 / 0.0435579 / 0.0059148613 with m_Size 6.1516786; SM_Env_Lillies_03.prefab 0.25 / 0.01 (m_Size 4.352551); SM_Env_Wildflowers_Patch_03.prefab 0.4970928 / 0.049122527 (m_Size 18.604984). Census of 695 SyntyForest .fbx.meta: 644 empty lODScreenPercentages, 25 x [0.25,0.125,0.01], 21 x [0.25,0.01], 5 x [0.25,0.125,0.0625,0.01].

IMPORTANT: the Director clarified 06:37 that the OTHER LODs are fine and only the FINAL LOD is too decimated. So this task is NOT authorized to claim the thresholds cause his symptom. It is a separate correctness issue: a hardcoded default is used where Unity source data exists.

## Required work
1. Write FAILING ASSERTIONS FIRST: read the Unity prefab LODGroup and the generated .vmdl and assert the emitted switch_threshold is derived from source data rather than the hardcoded 50-step. Show it FAILS.
2. Parse the Unity !u!205 LODGroup's m_LODs[].screenRelativeHeight and m_Size when present. Derive a distance with an EXPLICIT, DOCUMENTED convention (FOV degrees, viewport height in pixels, object size) and expose FOV / viewport / a global multiplier as developer-tweakable properties. Keep the result clearly labelled NEW MAPPING in comments AND in the import report - a faithful screen-coverage -> distance conversion is not uniquely determined from this corpus.
3. Fall back to the existing 0/50-step behaviour when no LODGroup data exists, so prefabs without LODGroups and the building/city--1 fixtures stay byte-identical. Do not change LOD level detection or mesh-name parsing.
4. Keep UnityLod.FirstSwitchDistance / SwitchDistanceStep developer-tweakable; do not delete them. Every new knob must have a documented default. Emit a report line naming the source heights used and the derived distances.
5. Static evidence only: compile gate, source greps, generated-file reads. NO importer CLI, no harness import runs, no verify_output.py, no byte-identity diffs, no Assets/imported regeneration, no editor launch.
6. Keep Editor/Core/*.cs BOM-less with existing line endings. LEAVE IT COMPILING. No new tooling.

## Clarification Q&A
### Q: Is a faithful mapping possible?
A: No. It needs a chosen FOV, viewport height and object-size convention. Any derived distance is a labelled NEW MAPPING, never recovered Unity data. Say so in the report; do not present it as fidelity.

### Q: Does this fix the Director's "final LOD too decimated" observation?
A: NOT CLAIMED. His clarification says other LODs are fine. Task 36 owns that symptom. Do not write an acceptance line claiming a visual fix.

## Post-Task Follow Ups
Open: Director re-imports from fixed HEAD and judges whether the derived distances look right in-editor; a compile gate proves compilation only.

### Work Review
2026-11-27 07:11 - Verdict: changes required
Tree: (git hash-object --path=PATH PATH, snapshot before this review edit; task.md hash is the pre-append state)
- ee659b5aec03f3ba2b3ef2a7eaa81292d75545be Editor/Core/UnityImport.cs
- ab6ef3327d19967bf5865b3311bdace8530bd71f Editor/Core/UnityLod.cs
- ea39c4a46902df0fac3f136361cf1e19c717932b Editor/Core/UnityModel.cs
- 03c9c6da127812ddab3e37c7d99fb54526daaeac Editor/Core/UnityPrefabBindings.cs
- d1e581bef43db6aa186266944df3963bb1d7f561 Editor/Core/UnityFbxRewrite.cs
- 7d67d41089a46f740415bf59039332dbf63e60cd task38/status.md
- d583f67b71f9c58219ec6519c7d8b80e3d495225 task38/task.md (pre-append)
- f34d03159482af8e41f20c7f6e5cde86b0815b8d task38/task_journal/01-failing-assertions.md
- 6211a9ba39f771814680924f5f1ceccbe6e2e508 task38/task_journal/02-implementation.md

1. [High] Editor/Core/UnityLod.cs:63-79 — the implemented formula contradicts its own documented derivation. The doc says `h = H*S/(2*d*tan(fov/2))` and `coverage = h/H`, so `H` cancels and `d = S/(2*coverage*tan(fov/2))`; the code multiplies by `ViewportHeightPixels` anyway. Static evaluation: SM_Env_Tree_Fruit_01 LOD1 gets 23,014.8 m instead of 21.31 m (LOD2 132,093 m instead of 122.31 m); Lillies LOD1 16,283.9 m instead of 15.08 m. Every prefab with a LODGroup gets unreachable thresholds. Fix: remove the `* ViewportHeightPixels` factor at :79 and either drop the knob or redefine coverage in pixels (updating the doc and report accordingly). `ViewportHeightPixels` is used, not dead — the defect is the extra factor, not an unused property.
2. [Medium] Editor/Core/UnityImport.cs:241-246 — prefab→model binding is `TryAdd` on a per-prefab `named ?? single` result. A nameless prefab processed earlier can claim the model guid before the exact-name-match prefab is examined, and no ambiguity is reported. Fix: gather all candidate prefabs for a guid first, prefer the name match, and report >1 remaining candidate instead of silently taking the first.
3. [Low] task38/task_journal/01-failing-assertions.md:11,18 — assertion 2 (emitted threshold derived from source) cannot pass under the static-only order because `Assets/imported` must not be regenerated; assertion 1 is a source-presence check. Fix: label both as source-shape checks and mark the generated-output assertion permanently blocked for this round, not merely FAIL.
4. [Low] task38/task_journal/02-implementation.md:3-5 — claims the exact `git diff` is appended verbatim; it is not present. Fix: append it from `eliots-agentics/session-latest.md` 06:59 or delete the claim (non-blocking doc gap).
Checked and clean: all three knobs (`FieldOfViewDegrees`, `ViewportHeightPixels`, `ScreenCoverageMultiplier`) have documented defaults at UnityLod.cs:27-44; `SwitchDistance(level, heights, size)` returns null on missing/invalid data and :431 falls back to the legacy 0/50 step; no report or journal claims this fixes the Director's "final LOD too decimated" symptom.

#### Re-check 2026-11-27 07:17
Verdict: no further changes (all five pinned fixes landed; no new regression found in scoped reads).
1. FBX rewrite: landed — `UnityFbxRewrite.cs:285-302` direction-correct `connected`/template, in-place single-link retarget, no added `slotLink`; `:305-310` copies only parent-side links with `Properties[2]` = clone.
2. Formula/viewport: landed — `UnityLod.cs:32-38,54-74` viewport property/validation gone, H cancellation documented, formula `size / (2*c*tan(fov/2)) * multiplier`; `UnityImport.cs:696` report has no pixel height; zero `ViewportHeightPixels` hits in Editor/Core.
3. Conflicting LOD guid: landed — `UnityPrefabBindings.cs:266-277` equal values unchanged, conflicting guid reported + skipped.
4. Prefab binding: landed — `UnityImport.cs:208-229` exact-name wins at its rank, single-ref fallback, `lod-group-ambiguous` + skip on ties/disagreement, documented; no bare `TryAdd`. [Low, non-blocking] the disagreement check at :223 scans all `bindings`, so an exact-name match can still be skipped when another prefab disagrees; narrower comparison to `winners` would make "exact wins" unconditional. Not a new fixture regression; Master's call.
5. Evidence: landed — verbatim numstat + diff appended here; compile-only/seam-presence/stale-output caveat in this journal; oracle narrowed in task 36 journal; shared `03-review-fixes.md` records all five dispositions.
New-regression checks: compile 0W/0E accepted (not re-run), BOM-less with preserved EOL, no Dummy/TODO/STUB, no deleted call sites, no other Core file touched, no importer CLI/editor/report runs by this review.
Tree: (fresh `git hash-object --path=...` at 07:17; task.md changes again when this subsection is appended)
- 57ff460793b008967eabad943f412e19aa7d2a8a Editor/Core/UnityImport.cs
- 22f8b57bbbb0a02b7540c31102672c39f7970645 Editor/Core/UnityLod.cs
- ea39c4a46902df0fac3f136361cf1e19c717932b Editor/Core/UnityModel.cs
- 44474fe204e74e8232f82696635bcb40378f29ae Editor/Core/UnityPrefabBindings.cs
- 4bac1687ce5237d971ebeec412e2140993e76268 Editor/Core/UnityFbxRewrite.cs
- b22f13d77de2092a1b63d15b206742293009c9ae task38/status.md
- cfb39c24d3d56eba2bc503b84a90c214ec7f8c7e task38/task.md (pre-append)
- f34d03159482af8e41f20c7f6e5cde86b0815b8d task38/task_journal/01-failing-assertions.md
- 389318cfc250b7e2f6ce7605ce90a62b4e658ac3 task38/task_journal/02-implementation.md
- 7dfbf7b2c8535ddc5894e741bbba72b13ea30baf task36/task_journal/03-review-fixes.md (shared fix log)

## Open Checks

Open: Director's final check has TWO parts: (a) re-import SyntyForest from the fixed HEAD, and (b) an in-editor judgement of whether the derived LOD switch distances look right. A faithful screen-coverage-to-distance conversion is NOT uniquely determined (FOV/viewport/size convention), so the derived distances are a labelled NEW MAPPING exposed as developer-tweakable UnityLod properties, not recovered Unity data. This task does NOT claim to fix the "final LOD too decimated" symptom (task 36 owns it). A compile gate proves compilation only.

Flagged, not applied (critic 07:17, verdict no further changes): [Low, non-blocking] the LODGroup ambiguity check scans all bindings, so an exact-name match can still be skipped if another prefab disagrees. Correcting it would change a reviewed Tree hash; recorded here as an open item for a later authorised round.
