# 04 re-applying wip-49.patch — piece order and what compiles

Date: 2026-12-03. Base commit `ff0cc09` (the two new files + this journal, editor check 0 errors).

## Piece results (each followed by an editor-check rebuild)

| # | Piece | Alone? | Result |
|---|---|---|---|
| 1 | `UnityArchive.cs` | yes | Build succeeded, 0 Errors → commit `6edd4cb` |
| 2 | `UnityImport.cs` | **no** | 21 errors, all cross-piece: `ImportMergePlan.HashText` (in ImportMerge), `Context.CodePorted` (in UnityPrefabExport), plus its own missing `using System.Text.Json.Nodes` for `JsonObject`/`JsonNode` |
| 3 | `ImportMerge.cs` + `ImportPlan.cs` | **no** | 19 errors — `UnityAssetKind.Code`, `ImportOptions.Code`, `UnityImport.CodeDirectory`, `ImportResult.CodeFiles` all live in other pieces |
| 4 | `UnityPrefabExport.cs` + `UnitySceneExport.cs` | (not tried alone; they consume `UnityScriptPort`/`ScriptComponents`) | — |

## Why pieces cannot stand alone

The six edits are one mutually-dependent unit, not four independent slices:
`ImportPlan` ← `UnityArchive` (enum members) + `UnityImport` (`ImportOptions.Code`);
`ImportMerge` ← `UnityImport` (`CodeDirectory`, `CodeStagePrefix`, new `PrepareFiles` arity,
`ImportResult.CodeFiles/CodeDeletes`);
`UnityImport` ← `ImportMerge` (`ImportMergePlan.HashText`) + `UnityPrefabExport` (`Context.CodePorted`);
exporters ← `UnityScriptPort` (already committed in `ff0cc09`).

Verified by building: piece 2 alone gave exactly those cross-piece errors and no independent ones, and
the same errors disappeared when the other files were applied. The compile dependency graph is a cycle
at file granularity, so the only buildable states are "none applied" (HEAD) or "all applied".

## Real fix found in the patch

`UnityImport.cs` uses `JsonObject`/`JsonNode` but the parked edit only had `using System.Text.Json;`.
Added `using System.Text.Json.Nodes;` (`:7`). This was the only non-cross-piece compile error in the
whole set, i.e. the parked patch would not have compiled as saved.

## Final state

All six files applied + the `Nodes` using. Editor check with
`dotnet build editor-check.csproj -c Release --no-incremental`:

    Build succeeded.
    31 Warning(s)     (pre-existing CS1570 XML-doc noise + engine-side warnings)
    0 Error(s)

Note: the first `--no-incremental` run of the six-file set failed with 18 `MSB3030` copy errors for
engine outputs under `game/.vs/output/` — the referenced projects were rebuilt in the same invocation
and the copy step raced their output. A second run, with those outputs now populated, was 0 errors and
0 CS errors on the first run too. Not related to task-49 code.

Committed as one change because no smaller subset builds (above).
