# 2026-11-27 — Task 37 failing assertions FIRST (static reads only)

Run against HEAD ccc1113 / current stale generated output, before any source edit.
Command: inline `python -c` from the repo root (no checker script written to the repo).

## Assertions

1. Generated vmat basename `polygonnaturebiomes_meadow_texture_01.vmat` must not have two candidates with no disambiguation in `Editor/Core/UnityImport.cs`.
2. `UnityImport.cs` must not contain the silent `.Where( g => g.Count() == 1 )` filter in the ccc1113 fallback block.
3. A deterministic, source-grounded disambiguation helper must exist in the Editor/Core source.
4. The generated `sm_env_wildflowers_patch_03.vmdl` currently maps BOTH lower-LOD slots to the atlas vmat (observed defect, not claimed fixed).

## Observed output (current code/output)

```
T37-A duplicate basename files: ['materials\\polygonnaturebiomes_meadow_texture_01.vmat', 'materials\\plants\\polygonnaturebiomes_meadow_texture_01.vmat'] => observed
T37-B wildflowers remaps: [('lambert2062', 'imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/plants/polygonnaturebiomes_meadow_texture_01.vmat'), ('lambert2063', 'imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/plants/polygonnaturebiomes_meadow_texture_01.vmat')]
T37-ASSERT unique-only silent filter present: True => MUST be False
T37-ASSERT disambiguation helper present: False => MUST be True
T37-RESULT: FAIL
```

FAIL confirmed on current source/output before implementing. Generated `Assets/imported` is stale/Director-owned; these reads describe it, not a post-fix result.
