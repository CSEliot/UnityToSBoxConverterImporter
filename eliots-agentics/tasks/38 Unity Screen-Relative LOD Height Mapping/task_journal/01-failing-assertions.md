# 2026-11-27 — Task 38 failing assertions FIRST (static reads only)

Run against HEAD ccc1113 / current stale generated output, before any source edit.
Command: inline `python -c` from the repo root (no checker script written to the repo).

## Assertions

1. `Editor/Core/*.cs` must parse Unity `!u!205` LODGroup `screenRelativeHeight` / `m_Size` when present.
2. Generated `.vmdl` switch_threshold for a prefab with a LODGroup must be derived from those source heights, not the hardcoded 0/50 step.
3. Observation only: `Prefabs/SM_Env_Tree_Fruit_01.prefab` carries heights 0.25 / 0.0435579 / 0.0059148613 with m_Size 6.1516786; the generated `.vmdl` carries 0.0 / 50.0 / 100.0.

## Observed output (current code/output)

```
T38-A prefab heights: ['0.25', '0.0435579', '0.0059148613'] m_Size: 6.1516786
T38-B generated thresholds: ['0.0', '50.0', '100.0']
T38-ASSERT screenRelativeHeight parsed in Editor/Core: False => MUST be True
T38-ASSERT emitted threshold from source height (not 0/50/100): False => MUST be True
T38-RESULT: FAIL
```

FAIL confirmed on current source/output before implementing. This assertion does NOT claim the derived distances fix the Director's final-LOD symptom (task 36 owns that symptom). Generated `Assets/imported` is stale/Director-owned.
