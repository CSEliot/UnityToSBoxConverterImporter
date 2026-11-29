# Task 26 - implementation notes

Scope honored: only `Editor/Core/UnityUrp.cs` and `Editor/Core/UnityImport.cs` were edited. No editor
launch, no git writes, no other task folder or role file touched. Baseline copies of both owned files
before edits: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp26/UnityUrp.cs.baseline`
and `.../UnityImport.cs.baseline`.

## What was added

- `UnityUrp.cs`:
  - `ShaderGraphMaterial(Graph, GraphPath, SourcePath, VmatPath)` record; grouping is by graph asset
    path and materials dedupe by asset path.
  - Developer-tweakable `MappedGraphClassification`, `ReportOnlyGraphClassification` labels and
    `RequireGraphVmatOnDisk` assertion switch. No new numeric default or fabricated value.
  - `SsrReport`: URP SSR overrides are report-only; generated SSR components are camera-template
    parity, not conversions. No SSR emission code was added (read-only inspection of
    `UnitySceneExport.cs:CameraPostEffects` vs `UrpEffects` proves it).
  - `ShaderGraphReport(...)`: one line per graph with material count, classification, count of exact
    generated `.vmat` paths verified on disk, primary_white fallback count, and one exact generated
    path. It never translates graph code.
- `UnityImport.cs`:
  - Reuses the existing `.shadergraph.meta` guid collection (`:159-164`); records guid -> graph asset
    path alongside the guid set. No fixture guid is hardcoded.
  - Collects graph materials in the existing material parse loop (`planned.Vmat` branch), storing the
    exact final generated `.vmat` reference (`imported/...`) from `MaterialOutputPaths`.
  - Emits the census, the SSR parity note and the single terrain-layer summary AFTER documents are
    written, so the on-disk assertion checks a real staged `.vmat` file, all behind the existing
    project-level URP gate `urpMaterialPaths.Count > 0`. Standard/HDRP paths are untouched.
  - Throws `InvalidDataException` when `RequireGraphVmatOnDisk` is true and a graph material's path is
    missing or resolves to `materials/dev/primary_white.vmat`.

## Gating rationale

Shader Graph materials are deliberately `Pipeline == Unknown` (`UnityMaterial.cs:50`: their guid is not
in the URP shader table). The project-level URP gate `urpMaterialPaths.Count > 0` is the existing gate
for all per-import URP reporting; scene-level rules still use `UnityVolume.ScenePipeline == Urp`. No
second pipeline detector was added. Building/city--1 have no URP materials, so no new line is emitted
for them.

## Field lines (task 25, verified, NOT duplicated)

`UnityUrp.ReportUnmapped` already emits the URP-only field lines. The task 25 report
(`scratch/urp25/after2-report.json`) contains 202 such lines: `m_LightLayerMask` 4,
`m_RenderingLayers` 4 exact, `m_RenderingLayersMask` 1 distinct (Demo.unity:893187),
`m_UsePipelineSettings` 4, `m_CustomShadowLayers` 4, plus the camera/light/TAA fields. The plan's "5"
counts included the deleted `Demo_02_BIRP.unity`; only four remain in scope. No duplicate field line
was added.

## Fix/evidence round (2026-11-27)

- **Baseline-provenance correction:** the earlier `diff -rq` against `scratch/urp23/base-building` and
  `scratch/urp23/base-city` was NOT a regression. Those baselines are CRLF text (e.g.
  `sm_bld_officeround_02.vmdl` 1891 bytes, 64 CRLF) while the current harness writes LF (1827 bytes,
  0 CRLF), so `diff -r` reports every line changed. They are SUPERSEDED as comparison targets; the
  correct HEAD-157fc88 baselines for this tree are `scratch/urp25/base-building-r2` and
  `base-city-r2`. `diff -r --strip-trailing-cr` against those two is exit 0 / 0 lines on both sides
  (24 and 1166 files). Neither baseline tree was modified. Full commands and numbers are in
  `03-verification.md`; the old `diff-building.txt`/`diff-city.txt` are retained only as the record of
  the EOL mismatch.
- **Correction to the gating rationale above:** building/city--1 DO contain URP materials (3 and 27),
  so the new SSR parity line is emitted in their report JSON (Information +1 each, as expected in task
  25's `after2-report.json` baseline comparison terms). Their generated **file trees** remain
  byte-identical to the r2 baselines; per-code Unresolved stays 0 / 3.
- This round changed no `Editor/Core` code; the final `--no-incremental` rebuild at
  2026-11-26T22:24:26Z–22:24:28Z ended 0 warnings / 0 errors on the same bytes.
