## Status: STARTED? YES! CLARIFIED? YES! HISTORY? YES! REVIEWED? YES! DONE? YES! WORKER: MASTER OTHER: Plan and slices 01-05 written; counts re-verified 2026-11-30. (Header reconciled to status.md 2026-12-03; task.md line had gone stale.)

## Task
Plan Unity C# code import for unityimporterplus, with priority on importing only the code that belongs to the SyntyForest project.

### Description
Director instruction (2026-11-30, verbatim): "We need to start importing Unity Project code. So, Task 45(or whichever is next) is -PLANNING-CODE-IMPORT-. Have 3 subagents independely investigate this, w priority into having our importer code be able to import only code in our SyntyForest project."

This is a planning task. Do not implement importer code in this task. Three independent research streams must cover:
1. Unity-side inventory and serialization: SyntyForest `Assets/` C# scripts, asmdefs, namespaces, package dependencies, editor/runtime split, MonoBehaviour/ScriptableObject serialization, `.meta` GUIDs, prefab/scene script references, and which code is genuinely SyntyForest-owned versus package/Unity/third-party.
2. s&box-side target: C# component model, GameObject/Component lifecycle, serialization, assembly/project structure, editor vs game code, hotload, allowed APIs, source generators, naming/namespace mapping, and what cannot be translated.
3. Importer architecture: how the existing `Editor/Core` pipeline reads Unity assets, where code assets and script GUIDs would enter, how prefab/scene MonoBehaviour references would be rebound, options/report/conflict handling, idempotence, and a concrete design that imports only SyntyForest code.

Each stream writes a scratch report under `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/`; the Master synthesises `code-import-plan.md` and numbered task files under this folder.

### Required work (this task)
- Collect the three independent reports, reconcile contradictions, and verify at least one load-bearing count per report against the source.
- Write `code-import-plan.md`: scope boundary (SyntyForest-only), asset classification, dependency handling, serialization mapping, generated-code layout, diagnostics, options, and slices with acceptance gates.
- Create numbered task files for the implementation slices.
- Do not edit `Editor/Core`, `Assets/`, or run an import in this planning task.

### Work Review

## Clarification Q&A
- 2026-11-30 Director (verbatim): "We need to start importing Unity Project code. So, Task 45(or whichever is next) is -PLANNING-CODE-IMPORT-. Have 3 subagents independely investigate this, w priority into having our importer code be able to import only code in our SyntyForest project."
  Answered: planning only; SyntyForest-only scope is the priority; three independent research streams.

## Relevant History
- SyntyForest is at `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest`.
- The importer is `unityimporterplus_branch_2`, engine-free `Editor/Core` plus engine-facing `Editor/` UI; current scope is models, materials, prefabs and scenes, not scripts.
- Existing task 44 covers Shader Graph conversion and is separate from code import.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
