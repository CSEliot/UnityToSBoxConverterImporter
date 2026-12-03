# Slice 1: Code Census (zero writes)

Status: NOT STARTED

## Goal
Make the importer see and classify SyntyForest C# without writing any code or changing output.

## Anchors
- `Editor/Core/UnityArchive.cs:13`, `:141`, `:158-162`, `:189-198`
- New `Editor/Core/UnityCode.cs` ownership/class parser
- `Editor/Core/ImportPlan.cs:18-27`, `:57`
- `Editor/Core/UnityImport.cs:82-88`, `:1082-1083`
- `Editor/Core/UnityAssetTree.cs:88`, `:117`, `:119-120`

## Work
- Add `Code` and `CodeSupport` kinds; `.cs` -> Code, `.asmdef` -> CodeSupport.
- Parse namespace, class name, base types, `[CustomEditor]`, and serialized field surface; never infer class from filename.
- Classify `Excluded`, `EditorOnly`, `External`, `Runtime`; report every class with counts.
- Add tree row/icon and a code census line; no generated files.
- Probe: place a 5-line `.cs` under `Assets/imported/code/`, compile in Dev editor, then remove it. This decides whether the generated root can stay under `Assets/`.

## Gate
- Report: 20 scripts, 6 runtime, 13 editor-only, 2 excluded; 3 external GUIDs / 12 blocks; 2 project GUIDs / 6 blocks.
- `Assets/imported` unchanged; `git status` clean.
- Probe `.cs` compiles, then removed.
- No `Packages/` or `Library/` path appears in any output.
