# Task 45 Research Journal

## 2026-11-30: three independent streams

1. Unity inventory: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/code-import-unity-inventory.md`
2. s&box target: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/code-import-sbox-target.md`
3. Importer architecture: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/code-import-architecture.md`

Streams 1 and 2 hit the subagent iteration cap before writing their files; the Master recorded
their verified findings and re-checked the load-bearing counts. Stream 3 completed its full report.

## Count reconciliation

- 20 `.cs`, 5,256 LOC, 0 asmdef: verified by Master.
- 6 runtime MonoBehaviours, 13 editor-only, 2 template: consistent across streams.
- 5 GUIDs / 18 prefab+scene blocks; 2 project GUIDs / 6 blocks; 3 package GUIDs / 12 blocks:
  verified from `m_Script` YAML.
- The 125 refs / 45 GUIDs figure is an all-asset scan including 49 orphan convex refs; it is not the
  prefab/scene attachment count. Plan scopes attachments to prefabs/scenes and reports orphan asset
  data separately.

## Deliverable

`code-import-plan.md` plus slices `01`-`05`. Planning only; no importer code changed.
