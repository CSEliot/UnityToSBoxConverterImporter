# Task 36: Per-LOD card material from the Unity LODGroup

## Description
Director (2026-11-27 06:33): "The final lod for MOST of the trees, like SM_Env_Tree_Fruit_01 ... are TOO 'decimated' or whatever. Not matching Unity version." Clarified 06:37: "it's their final LOD that is too decimated, the furtherst one. Other LODs are fine."

VERIFIED ROOT CAUSE (parent, primary source, 06:48):
- SyntyForest Prefabs/SM_Env_Tree_Fruit_01.prefab has a !u!205 LODGroup with 3 renderers: LOD0 (6962542459512288726) and LOD1 (5944899567380154093) use Tree_Mat_01 guid 78b7eb44ddfcb014f9f01e543c2a9151; LOD2 / furthest (3920303087830386076, screenRelativeHeight 0.0059148613) uses Card_Tree_Fruit_01 guid d4b1f2133be4e1444a40f0170e369294. Both guids resolved by their .mat.meta.
- Models/SM_Env_Tree_Fruit_01.fbx contains only material lambert2054 plus LOD0/1/2 mesh node names; NO .tga/.png texture strings, NO card material.
- Generated models/sm_env_tree_fruit_01.vmdl has EXACTLY ONE remap: lambert2054.vmat -> materials/plants/tree_mat_01.vmat, shared by all 3 LODs. Generated materials/lod_cards/treefruit_01.vmat exists and references textures/lod_cards/treefruit_01.tga but is UNUSED.
- ccc1113 CANNOT fix this: no FBX diffuse link (UnityImport.cs:491 cannot resolve), and lambert2054 is declared by all LODs, so lowerOnlySlots excludes it (UnityImport.cs:480/:488).

## Required work
1. Write FAILING ASSERTIONS FIRST that read the generated .vmdl and assert the FINAL LOD's material resolves to the card vmat, not LOD0's tree vmat. Show they FAIL on the current generated output. Do NOT regenerate Assets/imported.
2. Parse Unity !u!205 LODGroup blocks: m_LODs[].screenRelativeHeight and renderers[].renderer fileIDs; resolve each MeshRenderer's m_Materials[0].guid to its .mat; build a LOD-index -> material map. Prefabs without a LODGroup must produce byte-identical output.
3. When the furthest LOD's material differs from LOD0's, give that LOD's mesh a DISTINCT material slot in the generated .vmdl and remap it to the generated card vmat. FIRST verify what the s&box ModelDoc schema actually supports for per-mesh material remaps (grep engine-authored .vmdl / engine/Definitions/modeldoc/ModelDocApp.def). If the schema has no per-mesh material group, use a synthetic slot name plus a binary FBX rewrite of that LOD node's material connection through the existing UnityFbxRewrite path; label any invented identifier as a SYNTHETIC slot, never as recovered Unity data. If neither path is viable, report a plain blocker with the schema evidence instead of shipping a guess.
4. No change to building.unitypackage / city--1.unitypackage output. No NEW MAPPING. Report prefabs whose card material cannot be resolved instead of guessing.
5. Static evidence only: compile gate, source greps, generated-file reads. NO importer CLI, no harness import runs, no verify_output.py, no byte-identity diffs, no Assets/imported regeneration, no editor launch. Director 05:54 order.
6. Keep Editor/Core/*.cs BOM-less with their existing line endings. LEAVE IT COMPILING. No new tooling, no new checker scripts.

## Clarification Q&A
### Q: Is the final LOD also the wrong MESH node, or only the wrong material?
A: RESOLVED 2026-11-27 06:50 by deleg_c51f5353 (40 calls, complete): MATERIAL DEFECT ONLY, mesh selection is correct. SM_Env_Tree_Fruit_01.fbx: LOD0 39,066 verts / 15,108 indices, LOD1 19,980 / 8,226, LOD2 60 verts / 24 indices (6 quads, billboard card); only ONE FBX material lambert2054. Generated .vmdl exception lists match all three FBX node names exactly. Prefab LOD2 MeshFilter.m_Mesh = fileID -8690901931517563349 in the SAME FBX (guid 4e8aaaaf188060f48bc35472a587077f), not a separate card asset. Card_Tree_Fruit_01.mat:68-71 _Leaf_Texture guid 830613e727dfa2344816278ade4ac30e. Generated card vmats treefruit_01/02/03.vmat, treebirch_*.vmat, treemeadow_*.vmat all exist with their own .tga. Fruit_02/03 LOD2 card guids 88d559b45b187b04ba53cf7ca18a3337 / 95d68304de9d05943906b7ee3fecb2e9; Tree_Meadow_02 LOD3 card guid 8622936458b2b404fbb345a957376143. Tree_Birch_01/02/03 and Tree_Meadow_01/02 FBXes have 6-7 LOD nodes including _Branches_LOD* and a final _LOD3 card but are emitted as SEPARATE per-mesh .vmdl files with no consolidated LODGroup - cover that shape or scope it out explicitly. New code lead: UnityImport.cs:991-998 judges split conflicts only on LOD0; :415-419 inherits lower-LOD slots from LOD0; :465-495 recovers card textures only for lower-only slot names. So the fix is per-LOD MATERIAL assignment, NOT mesh selection.

### Q: May you fabricate a mapping?
A: No. Source-recovered data (LODGroup renderer material guids) only. Any invented slot name is a SYNTHETIC identifier, explicitly labelled, not recovered Unity data.

## Post-Task Follow Ups
Open: Director re-imports SyntyForest from fixed HEAD and does the in-editor final-LOD look check. Generated Assets/imported is stale by design; no deliverable may claim it or the Director's view already shows the fix.

### Work Review
2026-11-27 07:11 - Verdict: changes required
Tree: (git hash-object --path=PATH PATH, snapshot before this review edit; task.md hash is the pre-append state)
- ee659b5aec03f3ba2b3ef2a7eaa81292d75545be Editor/Core/UnityImport.cs
- ab6ef3327d19967bf5865b3311bdace8530bd71f Editor/Core/UnityLod.cs
- ea39c4a46902df0fac3f136361cf1e19c717932b Editor/Core/UnityModel.cs
- 03c9c6da127812ddab3e37c7d99fb54526daaeac Editor/Core/UnityPrefabBindings.cs
- d1e581bef43db6aa186266944df3963bb1d7f561 Editor/Core/UnityFbxRewrite.cs
- 7d67d41089a46f740415bf59039332dbf63e60cd task36/status.md
- c9b885e2f324bdf39838529f0c648a884fe5bf38 task36/task.md (pre-append)
- bb0a812ecb48f99eae4204f3bac4b5b3d5b89a77 task36/task_journal/01-failing-assertions.md
- 1be1c7851336e64f75d2d11bf3a5ba0a8fb2f284 task36/task_journal/02-implementation.md

1. [High] Editor/Core/UnityFbxRewrite.cs:285-287 — the OO link predicate has child/parent reversed. `Rename()` at :197-198 already defines `(Child = Properties[1], Parent = Properties[2])`. A bounded static byte read of `Assets/Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Models/SM_Env_Tree_Fruit_01.fbx` (v7500) shows material `0x237308a5c20` (`lambert2054\0\1Material`) as **child** of LOD2 Model `0x237184e2f00`; all three LOD models have that material as child. `connected` is therefore empty, :287 throws, UnityImport.cs:305-309 catches it and emits `lod-card-unresolved`: no staged FBX and no card remap on the pinned fixture. Fix: match `Integer(Properties[2]) == meshId && materials.ContainsKey(Integer(Properties[1]))` in both :285 and the template lookup at :300; keep :303's child assignment.
2. [High] Editor/Core/UnityFbxRewrite.cs:299-313 — the change ADDS an extra OO link and then copies the original material's other OO links, instead of retargeting the one target link. The pinned spec §2 requires "retarget each OO link ... from the original material ID to the clone ID" and "assert the original slot remains linked to every other LOD". With the fixture's three material-child links, the copy loop re-attaches the clone to LOD0/LOD1 too, so the slot is not furthest-LOD-only even after finding 1, and the mesh declares two material slots. Fix: mutate the single template link's `Properties[1]` to the fresh ID, do not add a second link, and copy only Document/Texture links (`Properties[2] == materialId`) after the direction fix.
3. [Medium] Editor/Core/UnityPrefabBindings.cs:264 — `LodMaterialGuids[last.Mesh] = last.Material` is last-write-wins across all `!u!205` prefabs that reference one model; no conflict is recorded. This contradicts the journal's "Ambiguity is reported, never guessed" claim (02-implementation.md:14). Fix: if the key already holds a different guid, append a `LodCardIssue` naming both prefabs/guids and keep the first instead of overwriting.
4. [Medium] task36/02-implementation.md:28-41 and task.md:15-18 — the 0-warning `dotnet build` gate is presented beside the five seams as evidence for a binary FBX rewrite. A compile gate proves only syntax/types; it cannot observe the reversed child/parent predicate or link duplication above, and A1-A3 still fail against stale `Assets/imported`. Fix: state explicitly that the rewrite is UNVERIFIED until the Director re-imports; do not let the compile output stand in for FBX correctness.
5. [Low] Editor/Core/UnityFbxRewrite.cs:306-313 — the comment claims document **and texture** connections are carried, but the predicate `Integer(Properties[1]) == materialId` only finds links where the material is the child (document); texture links have the material as parent (`Properties[2] == materialId`). Fix: copy parent-side links after fixing finding 1, or narrow the comment to what is actually copied.
6. [Low] pinned spec §1/§2 oracle — the narrow conclusion (no named ModelDoc material-group key selectable per mesh/LOD) is supported by ModelDocApp.def:318-346, but "no per-mesh material remap exists" is too broad: `CModelMesh.AddFaceGroup(string)` at :179-182 is a per-face-group material on a loaded mesh. The pins are otherwise sound; the real failure is that the diff does not implement the spec's own retarget mechanism (findings 1-2), not that the schema route was wrong.

#### Re-check 2026-11-27 07:17
Verdict: no further changes (all five pinned fixes landed; no new regression found in scoped reads).
1. FBX rewrite: landed — `UnityFbxRewrite.cs:285-302` uses child/parent-correct predicates and retargets the single link in place; no `slotLink` remains; `:305-310` duplicates parent-side links with `Properties[2]` set to the clone. LOD0/LOD1 links are untouched in source order.
2. Formula/viewport: landed — `UnityLod.cs:32-38,54-74` has no viewport knob, validates only FOV/multiplier, documents H cancellation, and uses `size / (2*c*tan(fov/2)) * multiplier`; `UnityImport.cs:696` report names FOV/multiplier only; zero `ViewportHeightPixels` hits in Editor/Core.
3. Conflicting LOD guid: landed — `UnityPrefabBindings.cs:266-277` compares the existing value, keeps equal values unchanged, and appends a `LodCardIssue` + skips on conflict.
4. Prefab binding: landed — `UnityImport.cs:208-229` collects candidates, ranks exact-name above single-ref, emits `lod-group-ambiguous` and skips on ties/disagreement; no bare `TryAdd` first-wins.
5. Evidence: landed — numstat + diff in both 37/38 `02-implementation.md`; compile-only/seam-presence/stale-output caveats in all three journals; oracle narrowed to `.vmdl` with `AddFaceGroup` caveat; `task_journal/03-review-fixes.md` has all five dispositions.
New-regression checks: parent compile 0W/0E accepted, not re-run; BOM-less with preserved per-file EOL (UnityImport LF 1333/0 CR, other four CRLF counts equal); no Dummy/TODO/STUB; no deleted call sites; only the five Core files changed in `Editor/Core`; no importer CLI/editor/report runs by this review.
Tree: (fresh `git hash-object --path=...` at 07:17; task.md changes again when this subsection is appended)
- 57ff460793b008967eabad943f412e19aa7d2a8a Editor/Core/UnityImport.cs
- 22f8b57bbbb0a02b7540c31102672c39f7970645 Editor/Core/UnityLod.cs
- ea39c4a46902df0fac3f136361cf1e19c717932b Editor/Core/UnityModel.cs
- 44474fe204e74e8232f82696635bcb40378f29ae Editor/Core/UnityPrefabBindings.cs
- 4bac1687ce5237d971ebeec412e2140993e76268 Editor/Core/UnityFbxRewrite.cs
- aeead3ba8078edd2b559e07d0ad47d9b81b23648 task36/status.md
- 900879914ad956891a3e4caa9d3eb880e3c52d41 task36/task.md (pre-append)
- bb0a812ecb48f99eae4204f3bac4b5b3d5b89a77 task36/task_journal/01-failing-assertions.md
- 46105fadf742a228a3d1df2207a8f919d516ac00 task36/task_journal/02-implementation.md
- 7dfbf7b2c8535ddc5894e741bbba72b13ea30baf task36/task_journal/03-review-fixes.md (shared fix log)

## Open Checks

Open: Director's final check has TWO parts: (a) re-import SyntyForest from the fixed HEAD so generated Assets/imported is regenerated from the new code (no agent importer CLI was run under the 2026-11-27 05:54 order), and (b) an in-editor look check on the furthest LOD of SM_Env_Tree_Fruit_01 and the other trees confirming it uses the LOD card material instead of LOD0's tree material. A compile gate proves COMPILATION ONLY; it does NOT prove the binary FBX rewrite produces a valid FBX. Only the Director's re-import proves that. No claim is made that the stale generated artifact or the Director's view already shows the fix.
