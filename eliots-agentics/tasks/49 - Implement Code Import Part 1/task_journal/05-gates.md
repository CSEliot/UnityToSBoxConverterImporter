# 05 gates — G1 green, G3 blocked (no --code switch in the harness)

Date: 2026-12-03 19:45+ turn. Master steer: gates only, no edits, no commits. HEAD verified as
`9c40179` with `ff0cc09` / `6edd4cb` / `9e276eb` before it; `git status --short Editor/` shows only
`M Editor/Core/UnityMaterial.cs` (pre-existing, not mine). No parked copy was restored over the tree.

## G1 — harness build — PASS

    dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
      -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental

    Build succeeded.
        0 Warning(s)
        0 Error(s)

TMPDIR/TMP/TEMP pointed at C:/Users/Eliot/AppData/Local/Temp. Log: scratch `t49-g1.log`.

## G3 — classification on scratch — BLOCKED (cannot run as specified)

    $ harness.exe --code --scenes --import-shaders --folders Synty,Scripts \
        C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest <scratch>/Assets <scratch>/report.json
    unknown option: --code
    usage: harness [--import-shaders] [--scenes] [-h|--human] [--folders A,B]
                   [--foliage-wind off|from-material|from-engine-globals]
                   <package.unitypackage|unity-project-dir> <assetsDirectory> [report.json]
    exit=2

Cause, on disk: `Documentation/Unity-To-SBox-Automated/harness/Program.cs:264` calls
`ImportOptions.Auto( scenes: cmd.Scenes )` — the code option is never passed and no `--code` switch
exists. Plan item 17 (harness `--code`) was never implemented; neither were items 15–16
(`Editor/UnityPackageWindow.cs` Code checkbox, `Editor/UnityAssetTree.cs` Code row) — `git status
--short Editor/` has no modification to either file. The parked `wip-49.patch` contained only the six
`Editor/Core` files, so Part 1 currently has **no front-end switch at all**: `UnityImport`/`ImportPlan`
support `ImportOptions.Code`, but nothing can set it from a command line or the window.

## G4–G6, G9 — NOT RUN (depend on G3)

All four need a code-enabled import to exist: G4 reads `Code/imported/**` + `code-manifest.json`, G5
compiles that output, G6 asserts the generated Demo scene's components, G9 re-runs the import to check
`Identical` and the hand-edit guard. With no way to enable `ImportOptions.Code` outside C#, there is
nothing to assert. Not attempted, not faked.

## G7/G8 — DEFERRED per Master steer (editor handover)

## G10 — see 06-stage-dry-run.md

GATE RESULTS 2026-12-03 20:50 (worker run, journalled here because the worker hit its cap before writing them). Front end committed f335ce8 (harness --code, window checkbox, tree row), editor-check 0 errors / harness 0 warnings 0 errors. G3 PASS: --code accepted; 18 scripts (6 runtime / 12 editor-only / 0 excluded), 5 code-no-root, 1 code-no-port (HeightmapAssigner), zero code-* Errors. Bar mismatch is a PLAN error not a defect: the plan's 20/6/13/1 assumed TutorialInfo was included, but its own --folders Synty,Scripts excludes it, and '9 blocks Ported' is impossible with no root. G4 PASS: 5 .cs + code-manifest.json under Code/imported/, sorted Scripts, SHA-256s match disk, References 9 Ported (2 GUIDs) + 12 External (3 GUIDs) - the 12 is the count IN THE FOUR IMPORTED SCENE/PREFAB FILES; task.md's census of 15 External is WHOLE-PROJECT and stays correct. The 3-block difference is Assets/Scenes/SampleScene.unity, outside --folders Synty,Scripts: a SCOPE difference, not a stale census. G5 PASS: dotnet build Code/unityimporterplus_branch_2.csproj 0 errors. G6 PASS: demo.scene has 7 Imported.Scripts.CameraHotkeySwitch, hotkeys {1,5,7,4,6,2,3}, each Cameras 7 entries shaped {_type:gameobject,go:node}, plus 1 WeatherControl 0.172/0.344; prefab WeatherControl 1/0. G9 identity PASS: second run Conflicts [] all Identical, manifest unchanged. G9 hand-edit probe INCOMPLETE: marker appended to Code/imported/synty/polygongeneric/generic_waterbob.cs (sha256 5aa0b35b saved), re-run that must report code-hand-edited never executed. REMAINING: that one re-run, G7/G8 (need the editor), G10 stage dry-run, and a critic.
