# 11-guard-fix

FIX 2026-12-03 (task worker run). The G9 hand-edit defect from `10-g9-guard-defect.md` is fixed in one file, `Editor/Core/UnityImport.cs`, and proven with five consecutive imports against the existing scratch gate project. Harness and editor check both rebuild clean. One code file plus this note; no other file touched, no gate re-run.

## What was wrong (confirmed in source, not restated from the brief)

`UnityImport.cs` `:732` decided `edited` only when the previous manifest had an entry for the GUID, and the edited branch neither wrote the file nor added the GUID to `emittedGuids`, so `:748`'s `ported` was false and the entry was written `File: null, Sha256: null`. `CodeManifest.Read` skipped entries without a 32-char GUID, a non-empty File and a 64-char Sha256, so the next run had no `previous` entry for that GUID, `edited` was false by construction, and the render overwrote the hand edit silently. The entry is also absent from `previous`, so the orphan rule could not see it.

## The fix

A kept hand edit now stays in the manifest as a first-class entry:

- `CodeManifest.Entry` gains `bool HandEdited = false`, read from an optional `"HandEdited": true` field on the script object (`Read` still requires Guid/File/Sha256, so an old manifest keeps working unchanged).
- The per-script loop hoists `onDisk` and adds `var handEdited = false`. The edited test is now
  `onDisk != null && onDisk != sha && previous != null && previous.TryGetValue(...)` `&& (known.HandEdited || onDisk != known.Sha256)`.
- On `edited` the loop sets `handEdited = true` and still raises `code-hand-edited`; the file is not written and the GUID is still not in `emittedGuids` (it is not an emission).
- The manifest entry is built into a local `entry` and written with `Status: "HandEdited"`, `File` = the generated relative path, `Sha256` = the **on-disk** hash, plus `"HandEdited": true`. `EmittedType` stays null; `Status`/`File`/`Sha256` for a normal port are exactly as before.
- Orphan rule: `if ( hash == orphan.Sha256 && !orphan.HandEdited )` delete, else keep and report; the re-emitted orphan entry now also carries `HandEdited: true`, which is what makes that branch survive a second orphan run (it previously re-wrote `Sha256` = the disk hash and the next run deleted the hand-edited orphan).

Why the flag and not "record the generated hash in Sha256": recording the render's hash under `Sha256` would have fixed detection with a two-line change, but it makes the manifest say the importer owns content it never wrote, and it leaves the orphan branch still mis-recording the disk hash. `Sha256` stays "the hash of the file as the importer last knew it" (true on disk either way), and the flag carries the one bit that is otherwise lost. The comparison `onDisk != known.Sha256` still identifies the edit on its own, so an old manifest without the flag behaves as before and only the flag makes the state sticky.

Unchanged on purpose: a hand-edited script is still not `emittedGuids`, so `Ported` counts only files actually written (4 instead of 5 while the edit is kept) and `References` blocks bound to that script remain `NotPorted` - the same as the first import always did. This gate is about the file surviving, not about binding a kept file.

## Proof (fixture, three imports, then the un-edit)

Fixture `C:/cseliot/1-Development/1-SBox/2-Projects/t49gatesproj-49`, file `Code/imported/synty/polygongeneric/Generic_WaterBob.cs` (marker re-appended after the previous run, sha256 `665b1e2f10fef2fe0862ce6f4ff8214a9a63d78f2afc008eb56aba25c9176bb4`), scratch `.../hermes-sbox/cache/scratch/t49-frontend`.

    harness.exe --code --scenes --import-shaders --folders Synty,Scripts \
      C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest \
      C:/cseliot/1-Development/1-SBox/2-Projects/t49gatesproj-49/Assets <report>

(Run from `Documentation/Unity-To-SBox-Automated/harness/bin/Release/net10.0/`; each run used a native `C:/...` report path. Every run reports `issues: unresolved=...` and therefore exits 1 - that is the harness's documented exit for unresolved issues, `Program.cs:349`, not a failure of the import. Logs: `g9fix-run1.log` .. `g9fix-run5.log`, reports `g9fix-runN-report.json`.)

| run | code-hand-edited for generic_waterbob | file sha256 after | manifest entry | Conflicts |
| --- | --- | --- | --- | --- |
| 1 | yes, line 2128 | `665b1e2f...6bb4` | Status HandEdited, File set, Sha256 `665b1e2f...`, HandEdited true | `[code-manifest.json Replace]` |
| 2 | yes, line 2128 | `665b1e2f...6bb4` | identical to run 1 | `[]` |
| 3 | yes, line 2128 | `665b1e2f...6bb4` | identical to run 1 | `[]` |

Verbatim, identical in all three logs:

    UNRESOLVED Warning code-hand-edited Synty/PolygonGeneric/Scripts/Generic_WaterBob.cs: imported/synty/polygongeneric/Generic_WaterBob.cs was edited by hand since the last import; it was kept and not overwritten.
    INFO Code: 18 script(s) found - 4 ported, 0 not convertible, 12 editor-only, 0 excluded.
    INFO Code: 9 script component block(s) bound to a generated type, 12 name 3 script(s) the archive does not contain (reported, not emitted).

`grep -c code-hand-edited` = 1 in each log. The edit survived three imports, the manifest kept the entry (`File` and `Sha256` both populated, so `CodeManifest.Read` returns it), and runs 2 and 3 staged no conflict at all - the manifest they wrote was byte-identical to the one on disk. That is the property the defect destroyed.

### Normal operation unaffected (un-edit)

Copied the pristine render back over the file (`g9-run2-overwritten.cs`, sha256 verified `5368307ad6d9c14ff053062f3d3c51780fdcecfb85f514b13e2a23e92ef0354b`, which is the generated hash the manifest used before this fix), then imported twice:

- run 4: `grep -c code-hand-edited` = 0, `INFO Code: 18 script(s) found - 5 ported, ...`, manifest entry back to `Status: Ported`, `EmittedType: Imported.Synty.PolygonGeneric.Generic_WaterBob`, `Sha256: 5368307a...`, no `HandEdited` field. `Conflicts: [code-manifest.json Replace]` - the entry legitimately changed from HandEdited to Ported.
- run 5: `Conflicts: []`, 5 ported, file sha256 still `5368307a...`, manifest byte-identical. Fully `Identical`.

So the guard releases the file as soon as its content matches the render again, and a clean import is byte-for-byte the import it was before this change.

Fixture left CLEAN (generated content, manifest `Ported`, run 5 `[]`) so the next gate run's identity check passes; the hand-edit probe re-marks its own file.

## Builds (TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp)

    dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
      -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental
    Build succeeded. 0 Warning(s) 0 Error(s)                     -> g9fix-harness-build.log

    python Documentation/Unity-To-SBox-Automated/make_editor_check.py . \
      C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game \
      .../cache/scratch/t49-editorcheck
    dotnet build editor-check.csproj -c Release --no-incremental
    Build succeeded. 0 Error(s), 31 Warning(s)                   -> g9fix-editorcheck-build.log

The editor check's warning count moved 30 -> 31 between two invocations of the same tree; the delta is in the engine sub-projects pulled in by the generated project (MSB3061/CS1573 in `sbox-public/game`, listed twice for a referenced project), and no warning names `UnityImport.cs`. The 27 pre-existing CS1570 XML-doc warnings in `Editor/Core` are unchanged. 0 errors is the gate.

## Scope notes

- G7/G8 not run: the single editor belongs to task 48.3, per the brief.
- The Director's water-body answers that arrived mid-run (`mods/hermes-comms-reply.md`: prefer an s&box WaterBody over the custom water shader when the heuristics qualify, and ask what the Unity body of water exposes to code) are not this task's subject - they bear on the water replacement route (48.3/48.5), not the code-import hand-edit guard. Not applied, not forgotten.
- Files changed: `Editor/Core/UnityImport.cs` and this note.
