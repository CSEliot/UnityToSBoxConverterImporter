# Task 37: Duplicate .vmat basenames silently dropped in the lower-LOD fallback

## Description
Director (2026-11-27 06:33): "SM_Env_Wildflowers_Patch_03 (6) is also broken on it's LOD 1 (the final LOD). It just shows the entire texture.png (which, btw, almost all teh assets used. you never want to see this texture)."

VERIFIED (parent, 06:48): generated models/sm_env_wildflowers_patch_03.vmdl remaps BOTH lambert2062.vmat and lambert2063.vmat to materials/plants/polygonnaturebiomes_meadow_texture_01.vmat (the shared atlas). ccc1113 (Editor/Core/UnityImport.cs:477-495) recovers a lower-only slot's own vmat from info.MaterialAlbedoFiles BEFORE InheritLowerLodSlots(). Wildflowers' FBX carries BOTH WildFlowers_03.tga and PolygonAncientWorlds_Texture_01.png; generated materials/plants/wildflowers_03.vmat is unique and references textures/plants/wildflowers_03.tga, so the fallback should fire after re-import.

CONFIRMED DEFECT: TWO generated files share the basename polygonnaturebiomes_meadow_texture_01.vmat (materials/ and materials/plants/). UnityImport.cs:484 `.Where( g => g.Count() == 1 )` silently drops BOTH duplicates, so any slot whose albedo is the atlas PNG is unrecoverable by the fallback. A silent skip with no report line.

## Required work
1. Write FAILING ASSERTIONS FIRST: a static read of the generated .vmdl plus the generated vmat list showing the duplicate basename is dropped with no report. Show it FAILS on current code/output.
2. Replace the silent unique-only filter with a deterministic, source-grounded disambiguation (prefer the vmat whose directory matches the albedo texture's directory, then the shortest/most-specific path; if genuinely ambiguous, keep the skip but emit a report line). Do NOT pick arbitrarily and do NOT widen the rule to Unknown-pipeline materials beyond what ccc1113 already does.
3. Keep the ccc1113 block's gating and ordering intact: it must still run BEFORE InheritLowerLodSlots(), and the block body other than the disambiguation stays byte-identical.
4. Verify wildflowers_patch_03 coverage statically: trace the FBX diffuse link to a unique generated vmat, and state whether ccc1113 would fire after re-import. Do NOT claim the generated artifact or the Director's view shows the fix.
5. No change to building.unitypackage / city--1.unitypackage output. Static evidence only: compile gate, source greps, generated-file reads. NO importer CLI, no harness import runs, no verify_output.py, no byte-identity diffs, no Assets/imported regeneration, no editor launch.
6. Keep Editor/Core/UnityImport.cs BOM-less pure LF. LEAVE IT COMPILING. No new tooling.

## Clarification Q&A
### Q: Is this a NEW MAPPING?
A: No. It is a bug fix to existing source-recovered data lookup (ccc1113). Do not add a developer-tweakable knob or a Pipeline == Urp gate.

## Post-Task Follow Ups
Open: Director re-imports from fixed HEAD and does the in-editor wildflowers / lillies LOD1 look check. Generated Assets/imported is stale by design.

### Work Review
2026-11-27 07:11 - Verdict: changes required
Tree: (git hash-object --path=PATH PATH, snapshot before this review edit; task.md hash is the pre-append state)
- ee659b5aec03f3ba2b3ef2a7eaa81292d75545be Editor/Core/UnityImport.cs
- ab6ef3327d19967bf5865b3311bdace8530bd71f Editor/Core/UnityLod.cs
- ea39c4a46902df0fac3f136361cf1e19c717932b Editor/Core/UnityModel.cs
- 03c9c6da127812ddab3e37c7d99fb54526daaeac Editor/Core/UnityPrefabBindings.cs
- d1e581bef43db6aa186266944df3963bb1d7f561 Editor/Core/UnityFbxRewrite.cs
- 7d67d41089a46f740415bf59039332dbf63e60cd task37/status.md
- 7930b8ac5c9c3d7cec57b3e2193b56c4534bf779 task37/task.md (pre-append)
- abdb10adb5b0b90bb6afa0e8a3150c83bea2586b task37/task_journal/01-failing-assertions.md
- d7d9e282cf6cc403fb400f1130ab89d1339efbb6 task37/task_journal/02-implementation.md

1. [Medium] task37/task_journal/01-failing-assertions.md:8-10,20 — assertions 1-3 are source-shape checks (a literal string absent/present), not behavioral assertions; `T37-RESULT: FAIL` proves only that the old source text was there. No assertion can check which `.vmat` the new ranking selects without regeneration, which the 05:54 order forbids. Fix: label these as source-shape checks and mark runtime verification as Director-reimport-gated; do not present them as acceptance of the symptom.
2. [Low] task37/task_journal/02-implementation.md:3-5 — the journal states the exact `git diff` "is appended verbatim below" but no diff is present. Fix: append the exact diff (available in `eliots-agentics/session-latest.md` 06:59 note) or remove the claim; non-blocking documentation defect.
3. [Low] Editor/Core/UnityImport.cs:582-595 — the equal-rank `information` line fires only when candidates share both length and directory-match status; duplicates of different length are resolved by the shortest path with no report line at all. That is deterministic, but the "no report" cases are not distinguished from the old silent skip in the report. Fix: add a brief information line whenever `candidates.Length > 1`, naming the rejected candidates, even when ranking resolves them.
Code assessment: the ccc1113 gate at :560, its position before `InheritLowerLodSlots()` at :599, the declared-slot filter at :574 and the removal of the silent `.Where(g => g.Count() == 1)` are all intact; no non-URP/building/city gate was widened. No claim was found that generated `Assets/imported` or the Director's view already shows the fix.

#### Re-check 2026-11-27 07:17
Verdict: no further changes (all five pinned fixes landed; no new regression found in scoped reads).
1. FBX rewrite: landed — `UnityFbxRewrite.cs:285-302` direction-correct `connected`/template, in-place retarget of the single furthest-LOD link, no added `slotLink`; `:305-310` copies parent-side links with `Properties[2]` = clone. Other LOD links untouched.
2. Formula/viewport: landed — `UnityLod.cs` viewport property/validation/report reference removed, H-cancellation documented, formula `size / (2*c*tan(fov/2)) * multiplier`; `UnityImport.cs:696` report has no pixel height; zero `ViewportHeightPixels` hits.
3. Conflicting LOD guid: landed — `UnityPrefabBindings.cs:266-277` keeps equal values, reports conflicting guid via `LodCardIssue`, skips without overwrite.
4. Prefab binding: landed — `UnityImport.cs:208-229` exact-name preference, single-ref fallback, `lod-group-ambiguous` + skip otherwise, documented rule; no bare `TryAdd`.
5. Evidence: landed — verbatim numstat + diff appended here; compile-only/seam-presence/stale-output caveat in this journal; oracle narrowed in task 36 journal; shared `03-review-fixes.md` records all five dispositions.
New-regression checks: compile 0W/0E accepted (not re-run), BOM-less with preserved EOL, no Dummy/TODO/STUB, no deleted call sites, no other Core file touched, no importer CLI/editor/report runs by this review.
Tree: (fresh `git hash-object --path=...` at 07:17; task.md changes again when this subsection is appended)
- 57ff460793b008967eabad943f412e19aa7d2a8a Editor/Core/UnityImport.cs
- 22f8b57bbbb0a02b7540c31102672c39f7970645 Editor/Core/UnityLod.cs
- ea39c4a46902df0fac3f136361cf1e19c717932b Editor/Core/UnityModel.cs
- 44474fe204e74e8232f82696635bcb40378f29ae Editor/Core/UnityPrefabBindings.cs
- 4bac1687ce5237d971ebeec412e2140993e76268 Editor/Core/UnityFbxRewrite.cs
- 7020be2c66f6bc8fcebffac0b5f3438c00c1d2aa task37/status.md
- d63fe3d55cf1d1af2c33629c5053e989d77ea1e4 task37/task.md (pre-append)
- abdb10adb5b0b90bb6afa0e8a3150c83bea2586b task37/task_journal/01-failing-assertions.md
- ef4cb694ce91a2960ff6a348cfef34043fb4f712 task37/task_journal/02-implementation.md
- 7dfbf7b2c8535ddc5894e741bbba72b13ea30baf task36/task_journal/03-review-fixes.md (shared fix log)

## Open Checks

Open: Director's final check has TWO parts: (a) re-import SyntyForest from the fixed HEAD, and (b) in-editor LOD1 look checks on sm_env_lillies_03 and SM_Env_Wildflowers_Patch_03 confirming they no longer show the whole meadow atlas texture. Generated Assets/imported is stale by design; no claim is made that the artifact or the Director's view already shows the fix.
