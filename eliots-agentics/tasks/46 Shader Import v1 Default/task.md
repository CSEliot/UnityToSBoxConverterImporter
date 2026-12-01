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

## 2026-12-01 Director rejection (reopened)

"Everything except terrain is fucked. Offer a "import shaders" toggle so we can test. ... Cant see trees. Rocks are black. Sky has weird hexagon sun shader thing."

Action: shader conversion defaults to OFF; experimental import becomes opt-in via editor "Import shaders" checkbox and harness `--import-shaders`. Ten parallel subagents are investigating trees, black rocks, hexagon sky, broad material regression, and runtime shader errors. Task 48 was moved aside; this task and Task 47 are reopened instead.

Additional Director correction: the named symptoms are NOT the only issues. `Documentation/export-report-synty-forest-5.json` contains 268 `Completion.Errors`: 256 compiled-resource dependency timeouts (30 s) and 12 resources that never compiled (4 generated sky-gradient `.vtex`, 8 vmats). All live subagents were steered to include this export, and two additional error-focused subagents were dispatched. Root cause is not yet claimed.

## Clarification Q&A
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
