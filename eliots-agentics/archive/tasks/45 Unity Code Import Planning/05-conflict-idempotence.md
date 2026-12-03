# Slice 5: Conflict and Idempotence Hardening

Status: NOT STARTED

## Goal
Make generated code safe to reimport, hand-edit, and orphan.

## Anchors
- `Editor/Core/ImportMerge.cs:12-21`, `:51-70`, `:72-107`, `:100-106`
- `Editor/ImportConflictWindow.cs:36-37`, `:57`
- `Editor/Core/UnityImport.cs:1087-1102`

## Work
- Add `Generated` to `ImportFileChoice`; default generated files to Replace in the conflict UI with a visible label.
- Compare manifest SHA-256 before overwrite; hand-edited files report `code-hand-edited` and are kept.
- Removed Unity script reports `code-orphan`; never delete the generated file.
- Keep the pre-write hash recheck and staged-to-destination move unchanged.

## Gate
- Second run reports `Identical` for all code files, empty `ChangedFiles`.
- Hand edit one generated `.cs`: next run reports `code-hand-edited`, file kept.
- Delete one Unity script: next run reports `code-orphan`, file kept.
- Replace path passes the hash recheck; no partial write leaves a prefab referencing a missing type.
