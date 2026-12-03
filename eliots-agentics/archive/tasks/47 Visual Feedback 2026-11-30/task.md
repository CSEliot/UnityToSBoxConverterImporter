## Status: STARTED? YES! CLARIFIED? YES! HISTORY? YES! REVIEWED? YES! DONE? NO! WORKER: MASTER OTHER: 2026-12-03 02:15 critic round verdict no further changes; DONE? held for Director sign-off. (Header reconciled to status.md 2026-12-03.)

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

#### Code Review 2026-12-02

2026-12-02 - Verdict: changes required

Scope judged: the shaders-ON fix round at HEAD e2eb2e7, visual/sky half - `Editor/Core/UnitySceneExport.cs` (sky gradient resolution and ramp), against the fog ring and the sky/skybox split reported at 21:26/21:30. Full reasoning, evidence and the other two folders' findings: `eliots-agentics/review-critic-shaders-on-code.md`.

- [High] `Editor/Core/UnitySceneExport.cs:76-95` and `:273-320` claim the Director's "sky/skybox is cut in half, white and blue" was the 2D gradient's banding. The visible sky is the Synty skydome mesh, whose generated shader reads a horizontal axis as height (`Assets/imported/shadergraph/skydome_sg.shader:77`), and the same worker's own note says that axis remap is the actual cause and is still open (`task_journal/05-fog-sky.md:12-46,178-184`). The gradient change is real (max adjacent step 2 levels, 27 distinct upper rows) but fixes the background skybox only; the comment must stop claiming the reported frame.
- [High] Fog ring absent: no change in the diff touches the opacity chain at `Assets/imported/shadergraph/generic_particlesunlit_sg.shader:118-123`, and `05-fog-sky.md:110-112,182-183` leaves it open. The symptom is unaddressed.
- [High] No post-fix ON frame exists. The only ON captures are `cache/scratch/sg-on-feedback/capture/shot-01..04`, written 21:38, before every fix; the pre-fix frame shows the vertical white/blue seam and no ring, and nothing after the fixes does. Capture the same four cameras with shaders ON before any symptom is closed.
- [Low] `Editor/Core/UnitySceneExport.cs` is CRLF on all 1352 lines while the HEAD blob is LF; the standing constraint is LF. No committed-bytes effect under `core.autocrlf=true`, but normalise before commit - `git diff --check` cannot catch it.
- [Low] The round's oracle cannot falsify these items: the symptoms are verbatim quotes with no pass/fail check and `task.md` accepts "fixed or recorded with evidence", so a visual item can close on prose. Give each symptom one measurable line tied to a capture.
- Passes verified: the emitted gradient on disk (128x64, 32,786 B, zenith 158/215/255, horizon 181/213/221, ground 176/153/107) matches the claimed after-table; the 2D skybox and the two skydome instances are both present in the generated scene; `ConversionEnabled` still false; `git diff --check` clean.

Hash form used for every line below: `git hash-object --path=Editor/Core/UnitySceneExport.cs Editor/Core/UnitySceneExport.cs`

Tree: 89eb6cf1f0b0c47c582094fe3e9457479f2b9d47 Assets/shaders/foliage_synty.shader
Tree: 96e23df4fa3b63e7c730e4e50ebd6843c54ea252 Assets/shaders/water_surface.shader
Tree: bf383abe0659f680534df3ed18b8cc943b28a4df Assets/shaders/foliage_synty.shader_c
Tree: 6c4d728f6ad298e4823344b0f640a20a89d5a411 Assets/shaders/water_surface.shader_c
Tree: 7ba95d72761030bb604a45641ab20b7ce677914b Editor/Core/ShaderGraphManifest.cs
Tree: 1765ce7d9ecac60a0f7c3ec0fc9a4e4336ac43f2 Editor/Core/ShaderGraphModel.cs
Tree: 80b85662b91b329b643a8b62bb06aa2d8ef25a76 Editor/Core/UnityImport.cs
Tree: e152503d5f11b1fa9e37e6c66bc29f9f8c745f32 Editor/Core/UnityMaterial.cs
Tree: 65ac3da1efb9a4aa360aa97b78ce15f857c17692 Editor/Core/UnitySceneExport.cs
Tree: ad21ad54bf454248a53c9f79e6944298abd9693f Editor/Core/UnityShaderGraphConverter.cs

Not marked REVIEWED; `status.md` untouched by this review.

#### Review Critic 2026-12-03 - records round

2026-12-03 02:15 - Verdict: no further changes

Scope judged: the documentation-only pass answering the previous round's two "missing record" findings. No code or `Assets/` byte was changed by it: the four files that round faulted now hash to the values the Master claims (`UnityImport.cs` cb0c4041…, `ShaderGraphManifest.cs` 21c6d090…, `UnityMaterial.cs` b0e11ec7…, `UnityShaderGraphConverter.cs` 9d1baa55…), and every `Tree:` line below was recomputed from the current working tree, so this list is authoritative regardless of the stale block above. Records read: `status.md`, `task_journal/12` (02:15 grain numeric addendum and the fog/wind open-item addendum), `task_journal/11` blast-radius correction, task 44 journal 26.

Visual evidence observed, not inferred from JSON: `shot-07-camera-7.png` from `dev-loop-on6c-2026-12-03`, read with `vision_analyze` - standing stones render (flat blue-grey/periwinkle trilithons, one rune-marked stone), river is an opaque flat white ribbon with no reflections, ground is green with no golden grain band, no fog ring anywhere, no vertical white/blue sky seam. That matches what `status.md` and journal 12 claim for camera 7.

1. [Low] Fog ring and wind remain unfixed and are now recorded open and unclaimed (`status.md` items 5 and 6; `task_journal/12:69-78`). Verified on disk: `Assets/shaders/foliage_synty.shader:64-65` still ships `Default( 0 )` / `Default( 0.0 )`; the generated `Assets/imported/shadergraph/foliage_sg.shader` declares no wind uniform, so `MainVs` is a passthrough; no capture in cameras 1-7 frames `sm_env_fog_ring_01`, and it is not in the Unity reference. Close conditions are already in the record - a COLOR0 answer (journal 06) plus a Director-chosen camera that frames the ring; a Director decision accepting moved OFF baseline frames before wind is enabled. Not regressions of this round and not to be re-raised as missing records.
2. [Low] `task_journal/12:4` says "compile 2004 `_c`" while task 44 journal 26 line 14 records 2022 `_c` files on disk after the same compile. Fix: label 2004 as the compile-time count and keep 2022 as the post-compile total.
3. [Low] The 2026-12-02 Tree block above (`:74-79`) still carries the superseded 80b85662 / 7ba95d72 / e152503d / ad21ad54 values. Fix: read the block below as current; leave the old block as history.

Hash form used for every line below: `git hash-object --path="<path>" "<path>"`, recomputed 2026-12-03 02:15.

Tree: 3bb04549187c332529fffcd794bd7c868ae41fbc Assets/shaders/foliage_synty.shader
Tree: abaaca0577d79f023d779a2c9de16dc628bb46f5 Assets/shaders/water_surface.shader
Tree: 62a2131f64e0646c41fc345b71c8c266024789aa Assets/shaders/foliage_synty.shader_c
Tree: f993418f9bee2170a4af7c51c8eb4aeba76cf820 Assets/shaders/water_surface.shader_c
Tree: 21c6d0901848d7abd4a8629a121b119b6c969bbf Editor/Core/ShaderGraphManifest.cs
Tree: 69a4e5179a5015af364a7a70afb41f796ce3d3ec Editor/Core/ShaderGraphModel.cs
Tree: cb0c4041fca3d03583451e1be163f086c59ea236 Editor/Core/UnityImport.cs
Tree: b0e11ec7077c8260a0f468ca25eaa07bb18f373e Editor/Core/UnityMaterial.cs
Tree: 65ac3da1efb9a4aa360aa97b78ce15f857c17692 Editor/Core/UnitySceneExport.cs
Tree: 9d1baa55f444811a4f439ca848f71d6e77528714 Editor/Core/UnityShaderGraphConverter.cs

REVIEWED? YES! DONE? NO! WORKER: MASTER.

#### Master note 2026-12-02 - falsified critic mechanism, do not repeat

The critic's fog-ring finding (vMeshColor.w "synthesized", Unity graph never reads it) is FALSIFIED by an on-disk trace of Assets/Synty/PolygonGeneric/Shaders/Generic_ParticlesUnlit.shadergraph: the Alpha block is fed through MultiplyNode, SplitNode.out4 named 'A', then VertexColorNode.out0, so the generated t37.w is faithful to Unity. Do NOT drop that term. The real defect is a missing COLOR stream on sm_env_fog_ring_01; what s&box supplies for a missing COLOR0 is UNPROVEN. Full record: archive/sessions/192-fix-round-2-zero-code-findings.md.

#### Master note 2026-12-02 04:05 - contradicted finding, do not re-raise

Finding 9 of the 2026-12-02 code review ("Editor/Core/UnitySceneExport.cs is CRLF on all 1352 lines") is CONTRADICTED by the Task Master's own on-disk check: a carriage-return count over that file returns 0 across 1352 lines, so it is LF. The evidence auditor's whole-directory count (15 LF / 21 CRLF across 36 Editor/Core files) is a different scope and does not support this finding. Do NOT normalise it and do NOT re-raise it in the next review. Full record: eliots-agentics/review-critic-shaders-on-code-transcript.md and the 04:00 note in session-latest.md.

## 2026-12-01 Director feedback (reopened)

"Everything except terrain is fucked. ... Cant see trees. Rocks are black. Sky has weird hexagon sun shader thing."

Terrain UV scale is the only passing item. Trees, rocks, and sky regressed with shader v1 ON; default OFF and an Import shaders toggle are pending. Ten parallel subagents are investigating the same failures from independent angles.

## Clarification Q&A
- Answered (Director, 2026-12-02, CLI chat, verbatim "1A, 2B, 3A"): 1A = hold DONE? NO! until blocking fixes land and a fresh critic says no further changes, then close DONE? YES! with an Open: line for the follow-up in-editor look; 2B = fix all six shaders-ON seams now; 3A = full editor validation round after fixes, NTFY doorbell and 4A conditions before start. Full batch: archive/sessions/191-clarification-qa-2026-12-02-1042.md.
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
