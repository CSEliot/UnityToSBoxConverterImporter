# 03-editor-compile-fix

EDITOR COMPILE BREAK (blocking 48.3) - FIXED AND VERIFIED.

WHAT BROKE. The s&box editor's editor assembly would not compile, so PID 60692 reported "Compile Failed" and sbox-cli --list returned []. Two defects, both in files this task created:
1. Editor/Core/UnityScriptPort.cs - CS0102: the type already contains a definition for 'Template'. A property 'public string Template { get; init; }' (line 39) and a static helper 'static string Template( string body )' shared one name.
2. Editor/Core/UnityCode.cs lines 69/245 - CS0103: 'InvalidDataException' does not exist in the current context. The file caught InvalidDataException in two try/catch filters but its using block was System, Collections.Generic, Globalization, Linq, Text.RegularExpressions - no System.IO.

WHY. The static helper was added late (it wraps a template body in the repo header and normalizes to LF) and its name collided with the pre-existing property the registry stores the file text in. The InvalidDataException catches came from the parse path without the matching using; the harness-only build never surfaced either because the editor check is the only compile that includes these files.

THE FIX.
- UnityScriptPort.cs: renamed the STATIC METHOD Template(...) to FileText(...) and its six call sites (52, 103, 143, 184, 225, 454); the 'Template' property name is unchanged, and Render() now calls FileText( port.Template ).
- UnityCode.cs: added 'using System.IO;' above System.Linq.

BUILD EVIDENCE. python Documentation/Unity-To-SBox-Automated/make_editor_check.py . C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/editor-check-49, then dotnet build editor-check.csproj -c Release --no-incremental with TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp: 'Build succeeded', 0 Error(s), 30 Warning(s). All 30 are pre-existing: 27 CS1570 malformed XML doc comments ('box' entity) in tracked Core files, 1 MSB3539 BaseIntermediateOutputPath notice from the generated check csproj, 1 MSB9008 for the absent ../Libraries/based.pathtool/Editor/pathtool.editor.csproj reference. CS0102 and CS0103 are gone, and this run hit neither the ImportMerge.cs CS1503 nor the UnityImport.cs CodePorted/JsonNode artefacts the 48.3 worker saw offline, because the editor-check project carries the engine reference the plain harness build lacks.

PARTIAL MULTI-ROOT EDITS: REVERTED. The half-applied multi-root change that made the editor assembly depend on new APIs was rolled back to HEAD before this build - ImportMerge.cs, ImportPlan.cs, UnityArchive.cs, UnityImport.cs, UnityPrefabExport.cs and UnitySceneExport.cs are clean at HEAD (git status shows only unrelated pre-existing churn on UnityMaterial.cs and the harness Program.cs). UnityCode.cs and UnityScriptPort.cs are the only new files, they compile standalone, nothing calls them yet, so the editor loads with no half-wired import path. The multi-root/code-emission work is re-applied next in plan order (section 5, steps 2-4) and gated by G1/G5 before anything writes into Code/imported.

COMMITTED: Editor/Core/UnityCode.cs, Editor/Core/UnityScriptPort.cs and this note only - no Asset, no shader, no sibling-task file.
