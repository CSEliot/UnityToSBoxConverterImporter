## Status: STARTED? YES! CLARIFIED? YES! HISTORY? YES! REVIEWED? NO! DONE? NO! WORKER: MASTER OTHER: importer and emitter gates landed, 10-step dev_loop and screenshot evidence recorded 2026-12-01 16:42; Review Critic and commit pending. Default stays OFF.

## Task
Make Shader Graph import v1.0 work by default for the SyntyForest import.

### Description
Director instruction (2026-11-30, verbatim): "Given this feedback, it is clear we need to see v1.0 of the shader import. So that needs to be implemented by default."

Task 44 S1-S3 built and reviewed the engine-free converter: parser/IR, emitter/manifest, 25-node table, and subgraph inlining. S4 is the importer integration that makes generated shaders affect imported materials. This task owns S4 plus the v1.0 default policy.

### Required work
- Follow `tasks/44 Unity ShaderGraph to SBox VFX Shader Conversion/task_journal/01-plan.md` section 4 exactly: cache graph text/subgraph GUIDs in `UnityImport`; attach converted graphs to `UnityMaterial`; emit one generated `.shader` per graph; point generated `.vmat` shader lines at it; surface diagnostics; grouped report line; `UnityUrp` classification.
- Emit generated shaders beside generated vmats under the importer output. Do not hand-patch `Assets/imported`.
- Make v1.0 the default for this project: `ShaderGraphSettings.ConversionEnabled = true` and `ReplaceHandPorts = true` for SyntyForest imports, with documented developer knobs and a clean way to disable. Keep existing hand ports for graphs that fail conversion; report, never silently fall back after an attempted conversion.
- Gate: harness full import of SyntyForest writes generated `.shader` files and `.vmat` references resolve; `verify_output.py` 0 problems; headless ShaderCompiler compiles each generated shader (or reports unsupported stubs); a clean live reimport in the Dev client shows the generated shaders bound; no generated shader is written on `sg-parse-error`.
- Do not edit generated `Assets/imported` by hand. Use the Dev client for live verification.

### Work Review

2026-12-01 17:00 - Verdict: no further changes (importer/report gates and the OFF/ON import matrix accepted; two Low advisories, neither moves a gate number)

Scope judged: `ImportPlan.cs`, `UnityImport.cs`, `UnitySceneExport.cs`, `ImportAssetPreparation.cs`, `UnityPackageWindow.cs` and the Task 46 evidence (`05-fix-plan.md`, `06-importer-gates.md`, `08-devloop-evidence.md`). The emitter half is in the Task 44 entry, the captures in the Task 47 entry.

Independently re-run or re-read on disk:
- OFF (default) import: 3020 files, 1706 converted, `ShaderGraphConversion {false,false,0}`, `Unresolved` 43 with exactly the HEAD four codes (17 unassigned-material, 13 missing-texture, 12 ambiguous-material, 1 prefab-material-assignment), `Warnings` 134, `Information` 10224 (56 of them the type-10 RLE notes). No new category, no count growth against the same-HEAD baseline.
- ON (`--import-shaders`): 3033 files, `{true,true,13}`, 13 generated `.shader`, 137 `.vmat` shader refs, 0 `water_sg.shader*`, 28 `.tmat`, 0 `*.tga.vtex`, `Unresolved` 44 = the same 43 + one Warning-severity `sg-conversion-skipped` for the deliberate water skip.
- `verify_output.py`: `checked 1634 files, 0 problems`, exit 0, on both the OFF and the ON tree.
- Live tree after the 16:42 loop: 0 generated shaders, 28 `.tmat`, 0 `*.tga.vtex`, 4 `*_iup_sky_gradient.tga`, `verify_output.py` 1634/0. TMAT is now terrain-only in the plan (`ImportOptions` has no Tmat term and the Advanced checkbox is gone), so the old 217 non-terrain `.tmat` cannot come back.
- `sbox-dev.log`: 16:41:40 `1661 compiles, 1 failed, 3 blocked, ... 1664 described, 0 unsupported`, `0 describe misses`; 16:42:33 `4 compiles, 0 adopted, 0 failed, 0 blocked, 0 removed`. The single first-pass failure is the engine-side `Path is too long, 264 > MAX_PATH (260)` on the native staging write (log line 1758), reported in the journal, not hidden; the three kites it blocked now have `sm_prop_kite_0*.vmdl_c` at 16:42.
- The 268 `Completion.Errors` from `export-report-synty-forest-5.json` do not survive this session: `grep -c "did not become ready"` = 0, `"no compiled resource became available"` = 0, `"describe failed"` = 0. So the 256 dependency timeouts, the 8 vmat and 4 sky-`.vtex` non-compiles are absent on disk, not merely claimed fixed.
- `editor_status` after capture: `LastCompileErrors 0`, `SceneHasUnsavedChanges false`, `IsPlaying false`, 12/12 compilers `Success=true`.
- Default OFF holds: `ShaderGraphSettings.conversionEnabled = false` and `replaceHandPorts = false`; only the editor checkbox or `--import-shaders` calls `Enable()`.

1. [Low] The deliberate water skip is reported as a failure. `UnityShaderGraphConverter.Convert` throws the hand-port message, `UnityImport.ConvertGraph` files it as `sg-conversion-skipped` with `Message` prefixed `"Shader Graph conversion failed; every material of this graph keeps the hand-written route: ..."` (`on-report.json`), severity Warning. Nothing failed — the graph was skipped by design. Fix: keep the code and severity but drop the `"conversion failed"` prefix on the hand-port path (or add an Information-severity `sg-conversion-hand-port`), so nobody chases a non-failure. Not blocking: ON is opt-in, OFF is unaffected, and the skip is reported rather than silent.
2. [Low] `08-devloop-evidence.md` § Content compile states no new failure class appears, but the same log carries two `[engine/Vfx] Error masking unused parts` / `VfxReadAndPrepForCrc(1176)` pairs (16:37:10 and 16:37:24) naming `Assets/shaders/foliage_synty.shader_c` and `Assets/shaders/water_surface.shader_c`. Checked against the older logs: the same error is raised for every compiled shader in the project, including all 13 generated `_sg.shader_c` from the earlier ON session, so it is pre-existing engine-side noise on compiled shader text, not a regression from the rename — the unchanged `water_surface.shader_c` reproduces it identically. Fix: one line in that section recording it as known engine noise, so the "no new error line" statement is exact rather than selective; no code change.

Not claimed: that ON rendering is correct (Task 47's captures are conversion-OFF), and the declined-compile deferral is still only compile-proven plus live-log-clean, not unit-proven.

Tree: 88fe7b280255f3821bdd51262ef136fdedcf8c57 Editor/Core/ImportPlan.cs
Tree: daf8c722c5373e1b19288e5ee7183883bc997ba4 Editor/Core/UnityImport.cs
Tree: db368ee1f761427cadb61410456536795eb67b2f Editor/Core/UnitySceneExport.cs
Tree: 821ef184c88d602f1d9350959f83cc60182ffde1 Editor/ImportAssetPreparation.cs
Tree: c79408a47dd4771508fe0fb9a96d66719251ab2a Editor/UnityPackageWindow.cs
Tree: b5855230e9216b829c43a0aa3ab532729e88a726 Assets/shaders/foliage.vmat
Tree: 6cd572b9dd41c50e084484047bd614af0c1e0a44 Assets/shaders/foliage_synty.shader

#### Code Review 2026-12-02

2026-12-02 - Verdict: changes required

Scope judged: the shaders-ON fix round at HEAD e2eb2e7, importer half - `Editor/Core/UnityImport.cs` (warnings census/policy), `Editor/Core/UnityMaterial.cs` (generated-shader triplanar route), `Assets/shaders/water_surface.shader` + its rebuilt `.shader_c`, and the `ShaderGraphManifest.cs` skip. Full reasoning, evidence and the other two folders' findings: `eliots-agentics/review-critic-shaders-on-code.md`.

- [High] The fog ring is not fixed anywhere in the diff: `Assets/imported/shadergraph/generic_particlesunlit_sg.shader:118-123` still multiplies opacity by the synthesized `i.vMeshColor.w`, and both journals record it as open. The symptom cannot be reported as addressed.
- [Medium] `Editor/Core/UnityMaterial.cs:489-534` - the rock fix routes around the emitter defect (triplanar flags 0, Side face on mesh UVs, `g_vBaseTiling [1 1]` against an effective triplanar scale of 0.2). It does reach the mechanism (`Assets/imported/shadergraph/polygonshader_sg.shader:154`, `:227-234`), but the generated transcription is still emitted for every other graph of that shape and the long-term fix is a real triplanar node handler.
- [Medium] `Assets/shaders/water_surface.shader_c` - shipped md5 `babce85a58e573148b74bd2c5d046728` (231,437 B) is not the gated `d4e6ce89...` (231,335 B) at `task_journal/12-water-direction.md:101`; rewritten 2026-12-01 23:56 with no journal entry. Re-record the shipped hashes.
- [Medium] The claimed editor-compile gate has no log for the current bytes: `cache/scratch/fog-sky/editor-check.stdout` holds only the csproj write, `cache/scratch/wind-weather/editor-check/` holds bin/obj/csproj, and the only editor-check log on disk (15:44, `cache/scratch/worker-gates/editor-check.log`) reports 28 warnings, not 23. Capture the log and diff it against a HEAD baseline.
- [Low] `Assets/shaders/water_surface.shader:125-131` - the comment derives Unity's offset as `(+d, -d)` but the code applies `(0.7071d, -0.7071d)`, so direction now matches and the rate does not. Use `float2( 1.0, -1.0 )` or state the normalisation.
- Passes verified: the warnings census reproduces exactly from `cache/scratch/sg-on-feedback/critic-on/report.json` (Warnings 7, Unresolved 44 with only the five expected codes, Information 10324) and the six real `SM_Env_Tree_Fruit_03` renderer skips stay Warnings; the water axis derivation is source-traced and matches the mapping at `Editor/Core/UnityWater.cs:437`; the rock vmat carries the new bindings on disk; `ConversionEnabled` still false; `git diff --check` clean.

Hash form used for every line below: `git hash-object --path=Editor/Core/UnityImport.cs Editor/Core/UnityImport.cs`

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

#### Master note 2026-12-02 - falsified water tiling claim, do not repeat

The "water normal-tiling 5x" seam is a false alarm. Unity's RemapNode 5ba97b8d lerps without clamping (InMinMax 0,1 to OutMinMax 0,0.04), so _Normal_Tiling=5 maps to 0.2, exactly UnityWater.cs:229 (5 * 0.04) and water_lake.vmat g_flNormalTiling 0.200. The claim in 12-water-direction.md:158-161 that Remap "clamps 5 to 0.04" is WRONG. No emitter change is warranted; correct the comment. Full record: archive/sessions/192-fix-round-2-zero-code-findings.md.

#### Master note 2026-12-02 04:05 - contradicted finding, do not re-raise

Finding 9 of the 2026-12-02 code review ("Editor/Core/UnitySceneExport.cs is CRLF on all 1352 lines") is CONTRADICTED by the Task Master's own on-disk check: a carriage-return count over that file returns 0 across 1352 lines, so it is LF. The evidence auditor's whole-directory count (15 LF / 21 CRLF across 36 Editor/Core files) is a different scope and does not support this finding. Do NOT normalise it and do NOT re-raise it in the next review. Full record: eliots-agentics/review-critic-shaders-on-code-transcript.md and the 04:00 note in session-latest.md.

### Work Review 2026-12-03 (round 3, shaders-ON)

2026-12-03 02:15 - Verdict: no further changes

Scope judged: the uncommitted working tree at HEAD e2eb2e7 - `Editor/Core/UnityImport.cs`, `ShaderGraphManifest.cs`, `ShaderGraphEmitter.cs`, `ShaderGraphModel.cs`, `UnityMaterial.cs`, `UnitySceneExport.cs`, `UnityShaderGraphConverter.cs`, `ShaderGraphDocument.cs`, `ShaderGraphSubgraphResolver.cs`, `UnityPrefabExport.cs`, `Documentation/Unity-To-SBox-Automated/dev_loop.py` with its fixture goldens, and `Assets/shaders/{foliage_synty,water_surface}.shader` plus their `_c`.

Re-confirmed on disk this pass:
- `UnityImport.cs` blob `cb0c4041fca3d03583451e1be163f086c59ea236` - identical to the blob the previous critic pass gated; the `:1784-1786` `meshes.Length > 1` multi-mesh `RenderMeshFile` split is present.
- `ShaderGraphManifest.cs` blob `21c6d0901848d7abd4a8629a121b119b6c969bbf` - identical; `var channels = normalMap ? "RGB" : "RGBA";` at `:124`.
- `.vmdl` corpus: 677 files, 857 `_class = "RenderMeshFile"` blocks - the same 677/857 the previous pass counted.
- Fixture goldens: hashes below; both key blobs unchanged, so the previous pass's green fixture gate (s1/s2/s3-cycle/s3-subgraph/unsupported-node `cmp` SAME against the tracked goldens) still holds for these bytes - no harness re-run.
- Cited from the interrupted pass on these same bytes: run-7 import report `{ConversionEnabled:true, ReplaceHandPorts:true, GeneratedShaders:13}`, Warnings 7, Unresolved 44; `verify_output.py` 1636 files / 0 problems; `dev_loop.py --import-shaders` passthrough with the compile-restart guard and default 1200 s compile timeout; conversion default still OFF in `ShaderGraphSettings`.

1. [Low] `Editor/Core/UnityImport.cs:761-762` - the by-design water skip is filed as `sg-conversion-skipped` with a `"Shader Graph conversion failed; ..."` prefix. Nothing failed. Fix: drop the "conversion failed" wording on the hand-port path, or add an Information `sg-conversion-hand-port`. Not blocking; the skip is reported, not silent.
2. [Low] `Editor/Core/UnityImport.cs:1784` - the `lodGroups.Length > 0` term in the multi-mesh condition is dead (`lodGroups` is never populated on this path); `bodyGroups.Count > 0 || meshes.Length > 1` carry the behaviour. Fix: delete the term or populate it.
3. [Low] latent - the one-block-per-mesh split is driven by counts, not a validated name list, so duplicate or blank mesh names and a single visible mesh on a skinned model would still take the wrong branch. No current asset trips it (0 duplicate block names across the 857 blocks). Fix: validate names before splitting; defer.
4. [Low] `Editor/Core/ShaderGraphManifest.cs` `UniformName` fallback - a synthesised name when no sampler is declared could key two same-typed textures to one uniform. No current fixture hits it. Defer.

Not claimed: that ON rendering is visually correct (Task 47 owns the captures); the four Low items are recorded as non-blocking advisories, not fixes.

Tree (current):
Tree: cb0c4041fca3d03583451e1be163f086c59ea236 Editor/Core/UnityImport.cs
Tree: 21c6d0901848d7abd4a8629a121b119b6c969bbf Editor/Core/ShaderGraphManifest.cs
Tree: 052697be921f26b064671cb6de39bc6b7ee38958 Editor/Core/ShaderGraphEmitter.cs
Tree: 69a4e5179a5015af364a7a70afb41f796ce3d3ec Editor/Core/ShaderGraphModel.cs
Tree: 8b9da2192f581ddde229360b42a994d75f57f3e1 Editor/Core/ShaderGraphDocument.cs
Tree: ee87707bbd5743062ae7a084bcf03adabea30998 Editor/Core/ShaderGraphSubgraphResolver.cs
Tree: b0e11ec7077c8260a0f468ca25eaa07bb18f373e Editor/Core/UnityMaterial.cs
Tree: 65ac3da1efb9a4aa360aa97b78ce15f857c17692 Editor/Core/UnitySceneExport.cs
Tree: 9d1baa55f444811a4f439ca848f71d6e77528714 Editor/Core/UnityShaderGraphConverter.cs
Tree: 2ba3e6c312257f7d2ca31a2bbb276bd4b3002be2 Editor/Core/UnityPrefabExport.cs
Tree: f820025573757f4463fdfdfe25a65ec4e74d7907 Documentation/Unity-To-SBox-Automated/dev_loop.py
Tree: 93bd9acb7fb53fd8b39572be24dc0a0a06c6a94c Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: aebaee196f5386509efa0b4066688a9e2ca3fa25 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.manifest.json
Tree: ce2365f50e6bac9216cf2ee85703d0c71de49984 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: 059364d6db0494def4d7c6a625b25333a5326cba Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.manifest.json
Tree: 6e56b78a7d7ffe0a5a5026b4c406f294e0162a57 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.diagnostics.json
Tree: 3bb04549187c332529fffcd794bd7c868ae41fbc Assets/shaders/foliage_synty.shader
Tree: 62a2131f64e0646c41fc345b71c8c266024789aa Assets/shaders/foliage_synty.shader_c
Tree: abaaca0577d79f023d779a2c9de16dc628bb46f5 Assets/shaders/water_surface.shader
Tree: f993418f9bee2170a4af7c51c8eb4aeba76cf820 Assets/shaders/water_surface.shader_c

Hash form: `git hash-object --path=<path> <path>`. `REVIEWED? YES!` set; `DONE? NO!` held for the Director.

## 2026-12-01 Director rejection (reopened)

"Everything except terrain is fucked. Offer a "import shaders" toggle so we can test. ... Cant see trees. Rocks are black. Sky has weird hexagon sun shader thing."

Action: shader conversion defaults to OFF; experimental import becomes opt-in via editor "Import shaders" checkbox and harness `--import-shaders`. Ten parallel subagents are investigating trees, black rocks, hexagon sky, broad material regression, and runtime shader errors. Task 48 was moved aside; this task and Task 47 are reopened instead.

Additional Director correction: the named symptoms are NOT the only issues. `Documentation/export-report-synty-forest-5.json` contains 268 `Completion.Errors`: 256 compiled-resource dependency timeouts (30 s) and 12 resources that never compiled (4 generated sky-gradient `.vtex`, 8 vmats). All live subagents were steered to include this export, and two additional error-focused subagents were dispatched. Root cause is not yet claimed.

## Clarification Q&A
- Answered (Director, 2026-12-02, CLI chat, verbatim "1A, 2B, 3A"): 1A = hold DONE? NO! until blocking fixes land and a fresh critic says no further changes, then close DONE? YES! with an Open: line for the follow-up in-editor look; 2B = fix all six shaders-ON seams now; 3A = full editor validation round after fixes, NTFY doorbell and 4A conditions before start. Full batch: archive/sessions/191-clarification-qa-2026-12-02-1042.md.
- 2026-11-30 Director (verbatim): "Given this feedback, it is clear we need to see v1.0 of the shader import. So that needs to be implemented by default."
  Answered: S4 integration plus default-on conversion; v1.0 includes generated shader binding, not full visual parity (S5).
- An (Director 2026-12-01 15:11): "Fixes validated: Furthest LODs are correct. All shader broken side-effects gone because import-shaders is off by default. ... Water only shows a single sun reflection. ... Ok, begin fixes and code implementation."
  Answered: baseline accepted; fixes begin with default OFF kept. Use 10-step dev_loop.py full, Master role, screenshot validation against Documentation references, NTFY on completion. MAX_PATH question answered in session-latest.md and 05-fix-plan.md.

## Relevant History
- Task 44 S1-S3 committed (`7535f77`, `a9ab1e3`); S4-S5 remain.
- Plan section 4 lists the exact integration points in `UnityMaterial.cs`, `UnityImport.cs`, `UnityUrp.cs`, and harness.
- Current generated shader output is harness-only; imported materials still use hand ports / `complex.shader`.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
