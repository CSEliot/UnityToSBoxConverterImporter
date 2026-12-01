## Status: STARTED? YES! CLARIFIED? YES! HISTORY? YES! REVIEWED? NO! DONE? NO! WORKER: MASTER OTHER: v1.0 importer integration scoped 2026-11-30; worker dispatch pending.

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

## 2026-12-01 Director rejection (reopened)

"Everything except terrain is fucked. Offer a "import shaders" toggle so we can test. ... Cant see trees. Rocks are black. Sky has weird hexagon sun shader thing."

Action: shader conversion defaults to OFF; experimental import becomes opt-in via editor "Import shaders" checkbox and harness `--import-shaders`. Ten parallel subagents are investigating trees, black rocks, hexagon sky, broad material regression, and runtime shader errors. Task 48 was moved aside; this task and Task 47 are reopened instead.

Additional Director correction: the named symptoms are NOT the only issues. `Documentation/export-report-synty-forest-5.json` contains 268 `Completion.Errors`: 256 compiled-resource dependency timeouts (30 s) and 12 resources that never compiled (4 generated sky-gradient `.vtex`, 8 vmats). All live subagents were steered to include this export, and two additional error-focused subagents were dispatched. Root cause is not yet claimed.

## Clarification Q&A
- 2026-11-30 Director (verbatim): "Given this feedback, it is clear we need to see v1.0 of the shader import. So that needs to be implemented by default."
  Answered: S4 integration plus default-on conversion; v1.0 includes generated shader binding, not full visual parity (S5).

## Relevant History
- Task 44 S1-S3 committed (`7535f77`, `a9ab1e3`); S4-S5 remain.
- Plan section 4 lists the exact integration points in `UnityMaterial.cs`, `UnityImport.cs`, `UnityUrp.cs`, and harness.
- Current generated shader output is harness-only; imported materials still use hand ports / `complex.shader`.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
