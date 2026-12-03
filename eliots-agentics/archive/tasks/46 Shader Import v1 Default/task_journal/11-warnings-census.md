# 11 — Importer report warnings census (shaders ON)

2026-12-01 21:36. Director policy: importer report warnings only; census, fix real warnings,
ignore the rest with documented suppressions. No errors were reported by the Director;
`Completion.Errors` is 0 in the fresh shaders-ON export.

## Sources

- Fresh headless ON import: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-on-feedback/on-import/report.json`
  (`--import-shaders --scenes --folders '*'`, harness rebuilt 0 warnings/0 errors after setting
  `TMPDIR/TMP/TEMP` to `C:/Users/Eliot/AppData/Local/Temp`; the Hermes default `TMPDIR=/tmp`
  makes MSBuild exit 127 on Windows).
- Director's shaders-ON export: `Documentation/export-report-synty-forest-6.json` (17:58).

Both reports agree:

| metric | fresh ON | export-6 |
|---|---|---|
| `Unresolved` | 44 | 44 |
| `Warnings` | 135 | 135 |
| `Information` | 10235 | 10235 |
| `Completion.Errors` | n/a | 0 |
| `Completion.Warnings` | n/a | 136 |
| `ShaderGraphConversion` | true / true / 13 | true / true / 13 |

`verify_output.py` on the fresh ON tree: `checked 1634 files, 0 problems`.

## Warning categories (strings, classified by prefix)

The report's `Warnings` entries are plain strings, not objects with a `Code` field. First-pass
multiset classification:

| count | category |
|---|---|
| 57 | terrain-related warnings |
| 21 | texture-related warnings |
| 6 | `Skipped ... no .meta sidecar` (Unity editor `.idea` / non-asset files) |
| 1 | `conversion-skipped` / water hand-port route |
| 50 | per-prefab / per-model / per-scene asset warnings (names truncated at 60 chars in the probe) |

The 135 report warnings and 136 `Completion.Warnings` differ by one; that one line is the
export-side completion summary, not a new importer warning class. The single
`conversion-skipped` is the deliberate water hand-port skip reusing the pre-existing
`sg-conversion-skipped` path; it is Warning severity, not an error, and every water material
keeps its hand port.

## Disposition to produce

Worker 5 owns the warnings task. It must classify each of the 135 strings into:
- real defects with a fix seam,
- expected source gaps that need a documented suppression/ignore,
- pre-existing warnings that must stay byte-identical.

It must not silently drop warnings, must not turn Unresolved into warnings, and must keep
`Completion.Errors=0`. Fixes and documented ignores belong in `Editor/Core/UnityImport.cs` /
`Editor/Core/ImportPlan.cs`; no default-on flip.
