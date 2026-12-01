## Status: STARTED? YES! CLARIFIED? YES! HISTORY? YES! REVIEWED? NO! DONE? NO! WORKER: MASTER OTHER: reference oracle and 10-step dev_loop screenshot evidence recorded 2026-12-01 16:42; Review Critic and Director visual sign-off pending.

## Task
Resolve the Director's visual feedback from the 2026-11-30 headful test.

### Description
Director feedback (verbatim):
- "The birch trees furthest LOD (3?) isn't correct."
- "The LOD 3 for Meadow trees is incorrect."
- "In the water, there are TWO "suns" reflecting in it. ??"
- "THe prop kites work in the /Dev/ import :)"
- "The rock colors look better but I think they're being powered by either an actual texture or shader so until that is implemented my feedback is only half good."
- "The shader on the water plane gameobjects is the wrong color."
- "The trunks are rendering in, good job!"
- "The terrain textures are too small by half. Like, the rocks i see in the texture are twice as small as they should be."

Direct-result items must be diagnosed against the current importer output and fixed or recorded with evidence. New-work items (rock shader dependency) attach to the shader-import task.

### Required work
1. LOD3: identify why birch and meadow LOD3 render incorrectly. Check the generated `.vmdl` LOD meshes, material remaps, UV extents, and source Unity LODGroup/FBX data. Fix the emitter if it is an importer defect; do not hand-patch generated assets.
2. Water double sun: identify both reflections (scene directional light, sky/envmap, water shader) and fix the importer/scene cause if it is ours; otherwise record an engine/scene constraint.
3. Water plane color: compare the generated water `.vmat`/shader parameters with the authored Unity water material; fix the importer mapping.
4. Terrain texture scale: measure the tiling/UV scale on the generated terrain materials against Unity and correct the factor (the Director sees rocks at half size, i.e. tiling doubled).
5. Rocks: record that the albedo fix is verified but full look waits on shader import v1.0; no further albedo change without evidence.
6. Kites and trunks: record as passing visual evidence.

### Work Review

2026-12-01 17:00 - Verdict: no further changes (all three reported symptoms absent in the supplied renders; two Low advisories on evidence scope and one checklist row; Unity parity stays withheld for the Director)

Evidence judged: `02-reference-oracle.md`, `03-visual-validation.md`, `visual-metrics.txt`, `devloop-final-1630/manifest.json` and the four captures. I opened all four with `vision_analyze`, plus a crop of C1's top strip and the C3 reference render.

- Manifest: four shots, all 1920x1080, MD5s matching the journal (`1c882615…`, `b8a7b3d2…`, `f796596d…`, `f0b60b0d…`), `editor_status_after` `LastCompileErrors 0`, `SceneHasUnsavedChanges false`.
- Invisible trees: not reproduced. C1 shows discrete tree/bush geometry across the whole map (olive/orange canopies over lime grass); C2 has the island tree with reeds and lily pads; C3 has white birch trunks under orange/copper canopies; C4 has low-poly trees plus the scarecrow. No bald terrain where trees should be.
- Black rocks: not reproduced. C1 pale rock/sand swaths, C2 pale blue-gray rocks, C3/C4 grey faceted boulders — no pure-black or unlit rock material anywhere in the four frames.
- Hexagon sky sun: not reproduced. C3's sky is a smooth pastel pink/peach gradient with two readable windmills and no sun disc or polygon artifact; C4 is a lavender-to-peach gradient with wispy clouds.
- Duplicate water sun: not reproduced. C2 has exactly one blown highlight low-left; nothing else in the water is a specular blob, so the Director's single-sun validation holds.
- Open parity gaps, all already marked FAIL in `03` and none a regression: water is pale/milky rather than the reference's dark matte, global exposure is high-key (C1 meanL 198.6 vs 132.2), C3 sky row y0 is 107.6 off target, C3 shows two windmills where the reference has three (the larger one is cut by the upper-right frame edge, so framing/FOV is the visible cause), C4 sky rows differ. `03` withholds Unity parity and leaves sign-off to the Director; that is the correct call and I am not overturning it.

1. [Low] `03-visual-validation.md` § Reported-symptom status reads as though these four frames prove the emitter fixes, but `08-devloop-evidence.md` records that the loop ran with shader conversion OFF, and the three symptoms only ever appeared with conversion ON. The OFF captures prove the accepted baseline is intact; they cannot show that generated shaders now render trees/rocks/sky correctly, whose only proof this cycle is 13/13 `ShaderCompiler` success. Fix: scope that paragraph to "conversion OFF; the ON-only symptoms are covered by the compile gate, not by these frames", and schedule one ON capture (import-shaders + the same four cameras) before the default is flipped. No code change, and no capture is mislabeled elsewhere.
2. [Low] `03` § Checklist marks "C1 framing / no sky: PASS" and "top edge is terrain", but a crop of capture 1's top strip (`region [280,0,720,80]`) is a blown-out pale sky/haze band, and the terrain edge falls away into a pink void at the frame borders. That is a framing/exposure difference from the reference, not a shader defect, but the row is overstated. Fix: record it as "sky/haze sliver visible at the top edge, map edge visible at the frame border", i.e. FAIL on exact framing; the symptom verdict does not change.

Tree: b5855230e9216b829c43a0aa3ab532729e88a726 Assets/shaders/foliage.vmat
Tree: 6cd572b9dd41c50e084484047bd614af0c1e0a44 Assets/shaders/foliage_synty.shader
Tree: bb02a45fca896226721f7618e1002721ee81b7b6 Assets/shaders/foliage_synty.shader.meta
Tree: dd0a6f23349ca24403e2d28f88c10b8825fae64a Assets/shaders/foliage_synty.shader_c
Tree: a35ddafdf700c0187bd68af78d2dd2da053e3b69 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: eb5a902ae6bbdbef6cfe372c3ad6950487af08b6 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.manifest.json
Tree: e315b35425ab096b350bf387adae640a8bc4651f Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: be7905ff58ae62fb0266223154f7faed59e696d1 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.manifest.json
Tree: 88a6e5b439bde6c0a814af326e1ad3b50c527cdb Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.golden.shader
Tree: cb02bd2201b3c6358c46390e1700a238dc187cf1 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: 149026c3143c01020fc9f5b978c34b91c75a4b4f Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/unsupported-node.golden.diagnostics.json

## 2026-12-01 Director feedback (reopened)

"Everything except terrain is fucked. ... Cant see trees. Rocks are black. Sky has weird hexagon sun shader thing."

Terrain UV scale is the only passing item. Trees, rocks, and sky regressed with shader v1 ON; default OFF and an Import shaders toggle are pending. Ten parallel subagents are investigating the same failures from independent angles.

## Clarification Q&A
- 2026-11-30 Director feedback recorded verbatim above. Direct-result items are treated as critic findings; new-work items become tasks.
- An (Director 2026-12-01 15:11): furthest LODs correct, shader-broken side-effects gone with import-shaders off, water single sun. Begin fixes and code implementation with 10-step dev_loop.py full, Master role, Documentation screenshot validation, NTFY on completion.
  Answered: baseline accepted; reopen this task rather than create a new one; MAX_PATH is a native resource-compiler staging limit, not a launcher limit on /Dev/.

## Relevant History
- LOD threshold fix committed in `e3cb68d`; live `sm_env_bush_01` threshold is `27.944860649`.
- Rocks side/bottom triplanar fix committed in `e3cb68d`.
- Terrain material generation and water shader are in `Editor/Core/UnityMaterial.cs`/`UnityWater.cs` and generated vmats.
- Shader import v1.0 is task 46; rock and water look may be gated on it.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
