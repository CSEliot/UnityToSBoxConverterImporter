# Slice 2: Options and Manifest (no ports)

Status: NOT STARTED

## Goal
Add the code-import option and a deterministic census manifest without emitting C# ports.

## Anchors
- `Editor/Core/UnityImport.cs:12-18`, `:17`, `:307-315`, `:1087-1102`
- `Editor/Core/ImportPlan.cs:172`, `:182`
- `Editor/UnityPackageWindow.cs:52`, `:104-109`, `:112`

## Work
- `ImportOptions.Code` default false; `CodeExcludedFolders` default `["Assets/TutorialInfo/"]`.
- `Auto(...)` gains an optional code argument; update window and harness callers.
- Write `code-manifest.json` through the normal stage path: 20 scripts, 5 references, sorted by GUID, no timestamps/absolute paths, SHA-256 per file.
- Add `CodeConversions` report and grouped counts; add `code-*` issue codes.
- Write manifest only when `Code=true`; default-off must reproduce the old report byte-for-byte.

## Gate
- Manifest has 20 `Scripts` + 5 `References` (3 External).
- `Assets/TutorialInfo` scripts reported excluded and absent from manifest.
- Two runs produce a byte-identical manifest.
- `Code=false` output matches pre-change report.
