# 13-round2-fix

Review round 2 close-out, worker run 3. Findings 2 and 3 fixed on disk; finding 1 (G7/G8) is not mine and stays with 48.3. Detail and logs: task_journal/13-round2-fix.md.

**2 [Medium] .unitypackage emitted code - FIXED.** UnityImport.PrepareFiles now computes `var codeAllowed = archive.SourceDirectory != null;` at the head of the code block (the archive API comment already states that Read leaves SourceDirectory null and ReadDirectory sets the project folder). When a package carries scripts the block is skipped before any staging, and one issue is filed: `Issue( codeAssets[0].Path, "code-package-skipped", "<n> script(s) in this .unitypackage were not ported: code is emitted for project folders only." )` plus an Information line, so the skip is visible in the report, not silent. The emission condition itself became `if ( codeAssets.Length > 0 && codeAllowed )`; the whole 170-line body is untouched (no re-indent), so the diff is 12 added lines in Editor/Core/UnityImport.cs.

**3 [Low] licence follow-up - RECORDED.** task.md ## Post-Task Follow Ups now carries one line naming the Synty/KiteLion runtime-script porting/redistribution question as a Director-level item (An 4), pointing at task 45 section 6.6. update_task.py has NO follow-ups section (its table is description, history, qa, reply, work-review, closure-review), so the line was appended to the section directly; the Master should read it as already recorded rather than move it. Say so in the review reply too.

**1 [High] G7/G8 - NOT TOUCHED.** The editor belongs to 48.3; no G7/G8 was run or attempted and this task stays open on it alone.

## F2 proof: a real .unitypackage into a project that HAS .sbproj + Code

Fixture `scratch/t49-pkg/codeprobe.unitypackage` (1195 bytes, built by `scratch/t49-pkg/make_pkg.py`): a minimal Unity tar.gz with TWO assets - `Assets/Scripts/CameraHotkeySwitch.cs` under the PORTED guid `c92cd68df5eee47419e7a4a9a399166e` (copied byte-for-byte from the Unity project, so pre-fix this would have been written) and `Assets/PackageProbe/probe.png`. Target `scratch/t49-pkg/Project2` has `codeprobe.sbproj` + `Code/` beside `Assets/`, so CodeDirectory returns a real code root; the report prints `CodeDestination: ...\Project2\Code`, which is the point - the skip is caused by the package, not by "no root".

    (a) no files under Code/imported/:  find Project2/Code  ->  only the directory itself
    (b) the issue:  UNRESOLVED Warning code-package-skipped Scripts/CameraHotkeySwitch.cs: 1 script(s) in this .unitypackage were not ported: code is emitted for project folders only.
        report Unresolved = [{Asset: Scripts/CameraHotkeySwitch.cs, Code: code-package-skipped, Severity: Warning}]
    (c) non-code assets still import:  Project2/Assets/imported/packageprobe/probe.png on disk, report Files ["PackageProbe/probe.png"]

Causal control, same project root, same GUID: the folder import (`--folders Scripts` over SyntyForest) then wrote `Project2/Code/imported/scripts/camerahotkeyswitch.cs` and `code-manifest.json` with "1 script(s) found - 1 ported". So the same script that is emitted from a project folder is NOT emitted from a package. Logs: `task_journal/logs/close2-pkg-import.log`, `close2-folder-import.log`, plus the two report JSONs next to them.

## G4 / G5 / builds, re-run on the changed tree

- Harness build: 0 warnings 0 errors (the build compiles Editor/Core through IUP_ROOT, so the new gate is compiled, not just the harness shell). NOTE added by the bookkeeping run: no `close2-harness-build.log` was ever written to disk - the only harness log in `logs/` is round 1's `close-harness-build.log` - so the 0/0 claim rests on the run itself, not on a saved file. Re-log it if a reviewer needs the file.
- G4 (`--code --scenes --import-shaders --folders Synty,Scripts` into t49gatesproj-49): CodeConversions Found 18, Runtime 6, Ported 5, NotConvertible 1, EditorOnly 12, Excluded 0, External 3 GUIDs / 12 blocks, Blocks 9 Ported / 0 NotPorted / 12 External - identical to the accepted round-1 numbers. Five generated .cs, each ONE Copyright line at line 1, hashes c51322ff3eda / fd3bc3ff2524 / 2863afef8d2f / 3d5fb18f4863 / 5333c316853b - byte-identical to the previously accepted fixture, so the package gate did not perturb the folder path. Log `logs/close2-g4.log`, report `logs/close2-g4-report.json`.
- G5: `dotnet build Code/unityimporterplus_branch_2.csproj -c Release --no-incremental` -> 0 errors, 1 warning; the warning is the same Libraries/based.pathtool/Code/Path.cs(96,80) CS0618, not generated output. `logs/close2-g5-build.log`.
- Editor check: `make_editor_check.py` + `dotnet build editor-check.csproj -c Release --no-incremental` -> 0 errors, 30 warnings, all CS1570/CS1573 XML-doc - same count and classes as the accepted round-1 run. `logs/close2-editorcheck-gen.log`, `logs/close2-editorcheck-build.log`.

Not touched: UnityWater.cs (48.3), UnityMaterial.cs and harness/Program.cs (48.2), Assets/shaders/foliage_*. No G7/G8.
