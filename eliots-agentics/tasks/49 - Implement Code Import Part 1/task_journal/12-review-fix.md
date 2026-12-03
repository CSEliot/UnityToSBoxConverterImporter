# 12-review-fix

Review round 1 close-out (worker run 2). Findings 2, 3, 5, 6 fixed on disk; 4 documented in code; 1 (G7/G8) still blocked on the editor, which belongs to 48.3. No new analysis in this run: verify, rebuild, refresh fixtures, journal, reply, commit.

## Findings, as verified against the working tree

**2 [Medium] double header - FIXED.** `UnityScriptPort.Render` is now `=> port.Template` (`Editor/Core/UnityScriptPort.cs:453-458`), and every `Template = FileText("""...""")` (`:52, :103, :143, :184, :225`) stores the body with the header already applied once by `FileText` (`:447-451`: `Header + "\n\n" + text + "\n"`). The `Template` doc comment now says "header, body, LF endings and exactly one trailing newline" and `Render`'s comment states that rendering again would repeat the header. Proof is the fixture, not the diff: all 5 refreshed files have exactly one `// Copyright (c) KiteLion Games, LLC.` line and it is line 1 (`close-g4.log`, table below).

**3 [Medium] orphan deletion trusted manifest paths - FIXED.** `UnityImport.cs:781-797`: the orphan loop now resolves `Path.GetFullPath(DiskPath(codeRoot, orphan.File))` and compares it against `Path.GetFullPath(DiskPath(codeRoot, "imported")) + Path.DirectorySeparatorChar` (base + separator, case-insensitive - the same test `ImportMerge.Target()` uses). A path outside that root is reported `code-orphan` and `continue`s before `codeDeletes.Add`. Re-proved live this run, not cited from the earlier log:

    UNRESOLVED Warning code-orphan ../outside-probe.txt: its manifest path does not resolve under Code/imported; the entry was not deleted.

Crafted manifest (`scratch/t49-close/craft.py`): one entry `File: "../outside-probe.txt"` with the real hash of a file written at `<project>/outside-probe.txt`, one entry `File: "imported/probe-stale.txt"` with the real hash of a stale generated file. After the import: `outside-probe.txt` still on disk (18 bytes, survived), `probe-stale.txt` gone (legitimate orphan still deleted), exactly one `code-orphan` line. Log `logs/close-g3-probe.log:2136`. The earlier run's `scratch/t49-reviewfix/g3-probe.log` carries the identical line and `probe-stale.txt` was also gone there, but the project-root probe file was no longer on disk when this run started; rather than explain the gap, the probe was re-crafted and re-run. Fixture restored afterwards with one clean import (below), and the probe file removed.

**4 [Low] pre-fix manifest shape - DOCUMENTED (accepted, not fixed).** The accepted gaps are now stated where the behaviour lives, `UnityImport.cs:735-741`, directly above the `edited` test, and they name this note: an edit recorded by the pre-fix build as `File:null/Sha256:null` has no entry `CodeManifest.Read` accepts and can be overwritten once; a hand-edited file with no prior entry at all is adopted as ours. Both only affect manifests written by a build that was never pushed. `CodeManifest.Read` still requires Guid/File/Sha256, so old `Ported` entries keep working unchanged.

**5 [Low] mislabelled census divergence - RESTATED.** `task_journal/05-gates.md` gate-results paragraph now reads: the 12 External blocks are "the count IN THE FOUR IMPORTED SCENE/PREFAB FILES; task.md's census of 15 External is WHOLE-PROJECT and stays correct", and the 3-block difference is `Assets/Scenes/SampleScene.unity`, outside `--folders Synty,Scripts` - a SCOPE difference, not a stale census. Confirmed still on disk in this run; the numbers below reproduce it (External 3 GUIDs / 12 blocks).

**6 [Low] report contract drift - FIXED.** `UnityImport.cs:718-721`: a `Runtime` script with no port now reports status `NotConvertible` (the label the plan promises) while the issue code stays `code-no-port`, so the cause is still named. The report's `NotConvertible` and the summary line now share one expression (`:836-838`), which counts `NotConvertible` roles plus runtime scripts with no port. Result: `NotConvertible: 1` (HeightmapAssigner) where the review saw `0`. `UnityPrefabExport.Result` gained `Issues` (`:665-667`) and the identity-mismatch site now emits `code-identity-mismatch` (`:1680-1686`) instead of an anonymous warning; `UnitySceneExport.Result` carries the list through (`:154, :861`) and `UnityImport.cs:1522, :1555` files each entry through `Issue()`, which keeps the warning line *and* adds the coded Unresolved entry - so nothing that was visible before disappeared.

**1 [High] G7/G8 unrun - STILL BLOCKED.** The single editor belongs to task 48.3; not run here, and not re-attempted. The task stays open on this finding alone.

## G4 (fresh, fixture refreshed by this run)

`harness.exe --code --scenes --import-shaders --folders Synty,Scripts C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest C:/cseliot/1-Development/1-SBox/2-Projects/t49gatesproj-49/Assets <report>` from `Documentation/Unity-To-SBox-Automated/harness/bin/Release/net10.0/`. Exit 1 is the harness's documented "issues unresolved" exit, not a failure.

    INFO Code: 18 script(s) found - 5 ported, 1 not convertible, 12 editor-only, 0 excluded.
    INFO Code: 9 script component block(s) bound to a generated type, 12 name 3 script(s) the archive does not contain (reported, not emitted).

Report JSON: `Found 18, Runtime 6, Ported 5, NotConvertible 1, EditorOnly 12, Excluded 0, External {Guids 3, Blocks 12}, Blocks {Ported 9, NotPorted 0, External 12}`.

Generated files (all 5, each ONE header line, manifest SHA-256 = disk):

| file | sha256 (12) | headers |
| --- | --- | --- |
| imported/scripts/CameraHotkeySwitch.cs | c51322ff3eda | 1 |
| imported/synty/pnb_core/WeatherControl.cs | fd3bc3ff2524 | 1 |
| imported/synty/polygongeneric/Generic_SimpleRotate.cs | 2863afef8d2f | 1 |
| imported/synty/polygongeneric/Generic_SimpleTranslate.cs | 3d5fb18f4863 | 1 |
| imported/synty/polygongeneric/Generic_WaterBob.cs | 5333c316853b | 1 |

The hashes differ from the pre-fix values (`5368307a...` for WaterBob) because the header is now applied once - expected, and the reason the fixtures had to be regenerated rather than trusted.

Clean re-import after the probe: same 18/5/1/12/0 line, code manifest had no conflict (`code-manifest.json` `Identical`); the only conflicts were 3 water `.vmat` `Keep existing` entries from 48.3's water route, outside this task. Fixture left clean (5 `Ported`, hashes above).

## G5 - build of the generated Code project

    dotnet build Code/unityimporterplus_branch_2.csproj -c Release --no-incremental
    Build succeeded. 1 Warning(s) 0 Error(s)

**The 1 warning is not our output.** It is `CS0618: 'GameTransform.Position' is obsolete` in `t49gatesproj-49/Libraries/based.pathtool/Code/Path.cs(96,80)` - an engine library shipped in the project's `Libraries/`, pulled into the compile. No warning names any file under `Code/imported/`; the generated 5 files contribute 0 warnings. Round 1 recorded "0 errors 0 warnings" for this same build against the pre-header-fix fixture; the appearance of this one library warning is a difference in the library's own state, not a regression from the code-import output. Stated explicitly because the two numbers will otherwise be read as a regression.

## Builds (TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp)

    dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
      -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental
    Build succeeded. 0 Warning(s) 0 Error(s)                     -> logs/close-harness-build.log

    python Documentation/Unity-To-SBox-Automated/make_editor_check.py . \
      C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game \
      .../cache/scratch/t49-close-editorcheck                      -> logs/close-editorcheck-gen.log
    dotnet build editor-check.csproj -c Release --no-incremental
    Build succeeded. 0 Error(s), 30 Warning(s)                  -> logs/close-editorcheck-build.log

The editor check is the one the previous run owed and did not run; 0 errors is the gate and it is met. The 8 warnings that name the four touched files are all pre-existing `CS1570` ("Reference to undefined entity 'box'") XML-doc warnings, unchanged by this diff; the total moved 31 -> 30 between runs because the engine sub-projects in `sbox-public/game` are counted differently per invocation (MSB3061/CS1573 in the engine, never in `Editor/Core`).

## Files changed

`Editor/Core/UnityScriptPort.cs`, `Editor/Core/UnityImport.cs`, `Editor/Core/UnityPrefabExport.cs`, `Editor/Core/UnitySceneExport.cs`; this note and `task_journal/logs/close-*.log`. Not touched: `Editor/Core/UnityWater.cs` (48.3), `Editor/Core/UnityMaterial.cs` + `harness/Program.cs --foliage-wind` (48.2), `Assets/shaders/foliage_*` (48.2).

## Not done on purpose

G7/G8 - editor owned by 48.3. Nothing else in this task's scope is outstanding.
