# 01 Plan draft — research carried over (not the gate-3 plan)

Written 2026-12-03 before the Director's answers. This is the evidence pack and a plan skeleton so the
gate-3 `01-plan.md` does not re-research anything. No production code was edited.

## Re-measured corpus (SyntyForest, 2026-12-03)

Project: `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest`, Unity 6000.7.0b11, URP 17.7.0.
`Assets/**/*.cs` = 20 files / 5,256 lines. Runtime MonoBehaviours (6):

| Script | GUID | Class | Attach sites | Note |
|---|---|---|---|---|
| `Assets/Scripts/CameraHotkeySwitch.cs` | `c92cd68df5eee47419e7a4a9a399166e` | `CameraHotkeySwitch` | 7 (Demo.unity) | `m_Hotkey` 1,5,7,4,6,2,3; 7 `m_Cameras` entries each |
| `Assets/Synty/PNB_Core/Scripts/WeatherControl.cs` | `4b71dd5fcc6358f439205acf154ba17d` | `WeatherControl` | 1 scene + 1 prefab | scene 0.172/0.344, prefab 1/0 |
| `Assets/Synty/PolygonGeneric/Scripts/Generic_SimpleRotate.cs` | `e44ec31bdb8f41c4c95c829379ce3b6a` | `Generic_SimpleRotate` | 0 | rotX/Y/Z + speeds |
| `.../Generic_SimpleTranslate.cs` | `0c4c6015e0d876947938b75428e3cad6` | `Generic_SimpleTranslate` | 0 | moveX/Y/Z + speeds |
| `.../Generic_WaterBob.cs` | `3ca21135911583c46856103ad4a8ee18` | `Generic_WaterBob` | 0 | bobbingHeight/Speed, rotationAmount, randomOffset, randomRange |
| `Assets/Synty/PNB_Core/Scripts/HeightMapAssigner.cs` | `3fc4a1c7f57aac9488ad800d897ecfc4` | `HeightmapAssigner` | 0 | `[ExecuteAlways]`, terrain tooling; not convertible |

Editor-only (13): `ReplaceShaders` (`09881555…`), five `*_customGUI` under `PNB_Core/Shaders/InterfaceOverrides/Editor`,
four `Polygon*GUI/UI`, `SyntyPackageHelper`/`Config`, `TutorialInfo/ReadmeEditor`. Excluded folder: `Assets/TutorialInfo/`
(also holds the only runtime ScriptableObject, `Readme`, `fcf7219b…`).

`m_Script` blocks in `.prefab`+`.unity`: 24 over 5 GUIDs.
`a79441f348de89743a2939f4d699eac1` ×9 + `474bcb49853aa07438625e644c072ee6` ×4 = URP
(the URP camera and light script GUIDs); `172515602e62fb746b5d573b38a5fe58` (Volume) ×2;
project-owned = `c92cd68d…` ×7 + `4b71dd5f…` ×2 = **9 blocks / 2 GUIDs**. Task 45's 18/4 is stale.

Blob shapes: `m_Script: {fileID: 11500000, guid: <g>, type: 3}`; `m_EditorClassIdentifier: Assembly-CSharp::CameraHotkeySwitch`
(present) or empty (`WeatherControl`); `m_Hotkey: n`; `m_Cameras:` a `- {fileID: …}` list (folded refs must be read
through `Reference()`, not a one-line regex); `windIntensity:`/`weatherIntensity:` plain floats.

## Importer anchors (current bytes)

- `Editor/Core/UnityArchive.cs:13` kinds enum (no `Code`); `:141` `ReadDirectory` enumerates `Assets/` only;
  `:158` `Classify`; `:172-187` `SafePath` roots everything at `Assets/`; `:162` `Selected` default.
- `Editor/Core/ImportPlan.cs:172` `CreatePlan` explicit set; `:188` ordering (models last — code must go first);
  `:128-141` prefab dependency loop; `:143-159` scene loop.
- `Editor/Core/UnityImport.cs:12-20` `ImportOptions` + `Auto`; `:449-460` `PrepareFiles` (`prefix = "Imported/"`);
  `:656-661` `Output()` staging writer (`+.iup`, path must stay under stage); `:477` `GeneratedAssetFiles`;
  `:1322` prefab output; `:1338` scene output; `:1521` result/report assembly.
- `Editor/Core/ImportMerge.cs:37` `Destination = ImportedDirectory(assets)`; `:144-151` `Target()` = the single root
  that must become multi-root before any `Code/` write.
- `Editor/Core/UnityPrefabExport.cs:1506` `Node()`; `:1539-1566` renderer pre-pass; `:1568+` component emission loop
  (type "20" camera, "108" light, "215" probe, "218" terrain…); `:1379-1380` `MonoBehaviour (script)` blanket count;
  `:846-940` `UrpComponents`/`HdComponents` are the model for a `ScriptComponents` dictionary keyed by script GUID.
- `Editor/Core/UnitySceneExport.cs:790-808` scene unconverted census; `:1046-1052` `ComponentName` ("114" →
  HDRP name or `MonoBehaviour (script)`).
- `Editor/UnityPackageWindow.cs` Advanced block ~`:104-112` (checkbox + the "scripts are not reproduced" label);
  `Editor/UnityAssetTree.cs:88-120` tree rows.

## Engine facts (the two that change task 45)

1. Game code compiles from `<project>/Code` only — `Project.Compiling.cs:96-102` → `GetCodePath()`;
   `Project.cs:362` `GetProjectFolder("Code")`; `Compiler.SyntaxTree.cs:90-117` recursive walk skipping
   `editor`/`unittest`/`obj`. `Assets/imported/code/` is invisible to the compiler → root is `Code/imported/`.
2. `__type` is `TypeDescription.SerializedName` = `TargetType.FullName` (`Component.Serialize.cs:40`,
   `TypeDescription.cs:133`), so namespaced generated components resolve by full name; no GUID rewrite is needed
   on the scene side (the Unity GUID map is importer-side identity only).

## Plan skeleton (gate 3)

1. `Editor/Core/UnityCode.cs` — `.cs` kind + `UnityCodeRole` {Runtime, EditorOnly, External, Excluded}; parse
   namespace/class/base types/`[CustomEditor]`/serialized fields; `m_EditorClassIdentifier` cross-check.
2. `Editor/Core/UnityScriptPort.cs` — GUID-keyed registry: GUID, class, namespace, emitted template, field map
   (unity field → s&box property), lifecycle map. Ports: CameraHotkeySwitch, WeatherControl, SimpleRotate,
   SimpleTranslate, WaterBob; HeightmapAssigner named not-convertible.
3. Options/report: `ImportOptions.Code` default false, `CodeExcludedFolders`; report section
   (runtime/ported/not-ported/editor-only/excluded/external); `code-*` issue codes.
4. Multi-root output: `ImportFileChoice.Root` + `Target()` switch; `Code/` root gated on `.sbproj`/`Code` sibling;
   `Code/imported/code-manifest.json` with SHA-256 per file.
5. Emission: `ScriptComponents` keyed by script GUID in `UnityPrefabExport`; scene census skips resolved ports;
   `__type`, stable `__guid`, `__enabled`, `[Property]` values from the YAML body (not the C# body).
6. Gates: harness import report (0 `code-*` errors, 9 blocks resolved, 15 external), 7 camera components in the
   generated Demo scene with hotkeys 1-7, offline `dotnet build` of `Code/` (with `TMPDIR=TMP=TEMP` fix),
   `verify_output.py`, then `dev_loop.py full --execute` with a play capture.
