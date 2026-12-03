# 01 Plan — Implement Code Import Part 1

Status: PLAN ONLY. No production code written. Gate 3 of `roles/worker.md`; awaiting PERMISSION.
Answers used are the four PROVISIONAL Task Master entries in `## Clarification Q&A` (2026-12-03 07:30):
An 1 = B for `CameraHotkeySwitch`, A for `WeatherControl`; An 2 = port `WeatherControl` now behind ONE
named bridge site; An 3 = root `Code/imported/<vendor>/`, project folders only, manifest + hash guard;
An 4 = port the Synty runtime scripts, EULA question to `## Post-Task Follow Ups`.

## 0. What "Part 1" ships

SyntyForest imports end to end with code enabled: the 5 runtime scripts are classified, ported from
hand-authored templates, emitted under `Code/imported/`, and the 9 project `m_Script` blocks in
`Demo.unity` and `WeatherControl.prefab` are rebound to the generated components. `WeatherControl`'s wind
writes go through one named seam that writes nothing until task 48. The 15 URP/Volume blocks stay
`External` and are reported, never emitted. `.unitypackage` sources emit no code (An 3).

Not in Part 1: a source translator (never), editor-only scripts, `HeightmapAssigner` (named not
convertible), terrain/terrain-heightmap bridge, conflict-UI polish beyond generated-file Replace, and any
change to task 48's shader contract.

## 1. Files created / edited (explicit)

Created:
1. `Editor/Core/UnityCode.cs` — engine-free code asset model, ownership classifier, class/field parser.
2. `Editor/Core/UnityScriptPort.cs` — GUID-keyed registry of hand-authored ports + the 5 templates.
3. `Code/imported/synty/polygongeneric/Generic_SimpleRotate.cs` (generated output)
4. `Code/imported/synty/polygongeneric/Generic_SimpleTranslate.cs`
5. `Code/imported/synty/polygongeneric/Generic_WaterBob.cs`
6. `Code/imported/synty/pnb_core/WeatherControl.cs`
7. `Code/imported/scripts/CameraHotkeySwitch.cs`
8. `Code/imported/code-manifest.json` (generated, sorted, no timestamps)
   — 3–8 are importer output, not hand-written; they are produced only when the destination Assets
   directory has a `.sbproj` sibling and a `Code/` directory.

Edited:
9. `Editor/Core/UnityArchive.cs` — `UnityAssetKind.Code`/`.CodeSupport` (enum `:13`), `.cs`→Code and
   `.asmdef`/`.asmref`→CodeSupport in `Classify` (`:189-198`), `Unsupported`→`Code` selection default.
10. `Editor/Core/ImportPlan.cs` — code-first ordering before prefabs/scenes (`:188`), `PlannedAsset.Code`
    flag and `OutputLabel` row, dependency edges from prefab/scene → code asset.
11. `Editor/Core/UnityImport.cs` — `ImportOptions.Code`/`CodeExcludedFolders`, `Auto(scenes, code)`,
    code staging inside `PrepareFiles` (`:449-661`), `CodeConversions` report section, `code-*` codes.
12. `Editor/Core/ImportMerge.cs` — multi-root targets (`ImportFileChoice.Target`, `ImportTarget()`,
    per-root `Destination`), hash recheck unchanged.
13. `Editor/Core/UnityPrefabExport.cs` — `ScriptComponents` dictionary beside `HdComponents` (`:908-940`),
    emission branch in `Node()` (`:1568+`), replace the type-114 blanket line (`:1379-1380`) with
    ported/external/not-converted counts.
14. `Editor/Core/UnitySceneExport.cs` — scene census (`:790-808`) skips resolved ports and counts them.
15. `Editor/UnityPackageWindow.cs` — `Code` checkbox in the Advanced block (~`:104-112`), corrected
    "scripts are not reproduced" label.
16. `Editor/UnityAssetTree.cs` — `Code` row/icon and the code census line (`:88-120`).
17. `Documentation/Unity-To-SBox-Automated/harness/Program.cs` — `--code` flag, `Auto(scenes, code)`
    call at `:236`, usage line `:37/:303-310`.

Not touched: `Editor/Core/ImportConflictWindow.cs` behaviour (generated files simply default to Replace),
`Assets/**` other than `Assets/imported` (importer output), and every role file.

Every new `.cs` starts with the repo's header line, verified on the two most recently added
`Editor/Core` files (`UnityTerrain.cs:1`, `UnityWater.cs:1`):
`// Copyright (c) KiteLion Games, LLC. All rights reserved.` — the same line heads each generated port.

## 2. Design

### 2.1 `UnityCode.cs` — kinds and ownership

- `UnityCode.Read(UnityAsset)` returns `{ Guid, Path, Namespace, ClassName, BaseTypes[], IsCustomEditor,
  IsExecuteAlways, Fields[] }` parsed from the declaration — never the filename. `HeightMapAssigner.cs`
  declares `HeightmapAssigner`; the model carries both and the manifest records the class, not the file stem.
- `UnityCodeRole`: `Runtime`, `EditorOnly`, `External`, `Excluded`.
  - `Excluded`: path prefix in `CodeExcludedFolders` (default `["Assets/TutorialInfo/"]`).
  - `EditorOnly`: an `Editor` path segment, or base type `Editor`/`EditorWindow`/`ShaderGUI`/
    `ScriptableWizard`, or a `[CustomEditor]` attribute.
  - `External`: only assigned to a prefab/scene `m_Script` GUID that has no `Code` asset in the archive.
  - `Runtime`: otherwise; a `ScriptableObject` is `Runtime` + `NotConvertible` (report-only).
- Field surface is read only to detect what a template must map; values always come from the YAML body.

Expected classification for SyntyForest: 20 assets = 6 runtime MonoBehaviour + 13 editor-only +
1 excluded (`TutorialInfo/Readme.cs`, a `ScriptableObject`); `TutorialInfo/ReadmeEditor.cs` counts
editor-only, matching the plan's 20/6/13/1 split.

### 2.2 `UnityScriptPort.cs` — the registry

A static table keyed by Unity script GUID, with a class-name fallback for a moved/duplicated script:

| GUID | Class | Namespace | Emitted file | Mapped fields |
|---|---|---|---|---|
| `c92cd68df5eee47419e7a4a9a399166e` | `CameraHotkeySwitch` | `Imported.Scripts` | `Code/imported/scripts/CameraHotkeySwitch.cs` | `m_Hotkey`→`Hotkey`; `m_Cameras`→`Cameras` |
| `4b71dd5fcc6358f439205acf154ba17d` | `WeatherControl` | `Imported.Synty.PnbCore` | `Code/imported/synty/pnb_core/WeatherControl.cs` | `windIntensity`→`WindIntensity`; `weatherIntensity`→`WeatherIntensity` |
| `e44ec31bdb8f41c4c95c829379ce3b6a` | `Generic_SimpleRotate` | `Imported.Synty.PolygonGeneric` | `.../Generic_SimpleRotate.cs` | `rotX/Y/Z`, `rotX/Y/YSpeed`… (6 fields) |
| `0c4c6015e0d876947938b75428e3cad6` | `Generic_SimpleTranslate` | `Imported.Synty.PolygonGeneric` | `.../Generic_SimpleTranslate.cs` | `moveX/Y/Z`, speeds (6 fields) |
| `3ca21135911583c46856103ad4a8ee18` | `Generic_WaterBob` | `Imported.Synty.PolygonGeneric` | `.../Generic_WaterBob.cs` | `bobbingHeight`, `bobbingSpeed`, `rotationAmount`, `randomOffset`, `randomRange` |
| `3fc4a1c7f57aac9488ad800d897ecfc4` | `HeightmapAssigner` | — | none | `NotConvertible`, named in the report |

Template rules (all ports): `class X : Component`, one `[Property]` per serialized member with the
source default carried as the initializer (stylistic note: named variables are exposed properties);
lifecycle `Update`→`OnUpdate`, `Start`→`OnStart`; no `UnityEngine` token anywhere.

- `CameraHotkeySwitch`: `[Property, Range(1,9)] int Hotkey`; `[Property] GameObject[] Cameras`.
  `OnUpdate` reads `Input.Pressed("Slot" + Hotkey)` — `Slot1`–`Slot9` are engine actions bound to the
  1–9 keys (`engine/Sandbox.Engine/Systems/Input/Input.Common.cs:35-42`), so no custom control scheme
  is needed. Activation sets `target.Enabled = isActive` (s&box has no separate AudioListener; the
  Camera's own listener is implied). Null/short arrays are guarded exactly like the source.
- `WeatherControl`: two `[Property, Range(0,1)]` floats and `OnUpdate` → `ApplyWind()`. `ApplyWind()`
  is the single task-48 seam: `// TASK 48 SEAM — writes nothing until generated foliage/water shaders
  expose wind uniforms` and one `// TODO(task 48)` line naming the three Unity globals it replaces
  (`_WindDirection`, `_GaleStrength`, `_WindIntensity`). No `Shader.SetGlobal*` call is faked.
- `Generic_WaterBob`: `OnStart` captures `WorldPosition`/`WorldRotation`; `OnUpdate` rebuilds position
  from `MathF.Sin(Time.Now * speed) * height` and applies `Rotation.FromYawPitchRoll`-free incremental
  rotation via `WorldRotation = startRotation * incremental`. `Game.Random.Float(min,max)` replaces
  `UnityEngine.Random.Range`. One `code-field-unmapped` note if `randomOffset` is authored true, because
  per-instance randomness cannot be reproduced deterministically from YAML — it will be implemented as
  runtime randomness, which is the same behaviour.

A port is emitted **only** when (a) its template resolves, (b) the code asset is in the same plan, and
(c) the output root resolves (2.3). Any miss is `code-no-port`/`code-no-root` + no file, so no
`__type` can dangle.

### 2.3 `ImportMerge` multi-root — `ImportTarget()`

`ImportMergePlan` gains a second root and the code path never touches `SafePath`'s assumption:

- `enum ImportTarget { Imported, Code }`; `ImportFileChoice.Target` (default `Imported`).
- `ImportMergePlan` computes `ImportedRoot = UnityImport.ImportedDirectory(assets)` (unchanged) and
  `CodeRoot = UnityImport.CodeDirectory(assets)`: project root = `Path.GetDirectoryName(assets)`,
  accepted only when `Directory.Exists(Path.Combine(projectRoot, "Code"))` **and**
  `Directory.EnumerateFiles(projectRoot, "*.sbproj").Any()`. Otherwise `CodeRoot = null` and every code
  asset reports `code-no-root` (Warning) with nothing written — this is what keeps a `.unitypackage`
  import into a scratch folder from creating a stray `Code/` tree.
- `ImportTarget(ImportTarget root, string relative)` replaces `Target(string)`:
  1. `UnityArchive.SafePath("Assets/" + relative)` still validates the relative text (no `..`, no
     reserved names, no `:` etc.).
  2. For `Code`: reject any segment equal to `editor`, `unittest`, `obj` (the compiler skips those, so a
     file there would silently never build) — `InvalidDataException` naming the path.
  3. Resolve against the root, then require the result to start with `root + separator`
     (OrdinalIgnoreCase) and re-run `UnityImport.CheckDirectory`.
  4. `Directory.Exists(target)` still throws.
- Staging stays one tree: `PrepareFiles` writes `stage/<Imported|Code>/<relative>.iup`; `Prepare()`
  hashes and lists both roots' files as today, so conflict detection, `Identical`, `ChangedFiles`,
  the pre-write hash recheck and the per-file rename are unchanged code paths.
- `ImportResult.Files` keeps importing-root paths and gains `CodeFiles` (absolute), so a caller can tell
  game code from assets.

### 2.4 Generated layout, manifest, containment

- Layout: `Code/imported/<vendor path>/<ClassName>.cs`; `<vendor path>` is the Unity folder path below
  `Assets/` with the `Scripts`/`Script` leaf folded in, lowercased (`Assets/Synty/PolygonGeneric/Scripts`
  → `synty/polygongeneric`), and the file stem is the parsed class name. Lowercase directories follow
  the importer's `DiskPath` casing rule; the compiler itself is case-insensitive.
- `Code/imported/code-manifest.json`, written through the same stage → SHA-256 → merge path:
  `{ "Scripts": [ { "Guid", "Source", "Assembly", "Class", "Namespace", "Role", "Status",
  "EmittedType", "File", "Sha256" } ], "References": [ { "Guid", "Blocks", "Resolution" } ] }`,
  sorted by GUID, `WriteIndented`, no timestamps or absolute paths. `References` counts every attach
  site: 9 project blocks `Ported`, 15 package blocks `External`.
- Containment of the compile blast radius (one bad generated file breaks the whole game assembly):
  1. generated code is fixed templates compiled by the offline gate (G5) **before** any import writes it;
  2. nothing is emitted for a template that does not resolve, so a half-port cannot land;
  3. the pre-write hash recheck plus per-file rename means no partial file is ever visible to the compiler;
  4. `code-manifest.json` is the importer's ownership list: the next run knows which `Code/imported`
     files it wrote. A file listed there whose source script is gone and whose hash still matches is
     pruned (deleted) so a stale component never keeps compiling; a hand-edited orphan is kept and
     reported `code-hand-edited`, never deleted;
  5. second run must report `Identical` for every code file and an empty `ChangedFiles`.
- A hand edit of a generated file: hash differs from manifest → `code-hand-edited` (Warning), file kept,
  never overwritten by default; the conflict row says so.

### 2.5 Prefab/scene emission (`ScriptComponents`)

- Built once per file in `UnityPrefabExport.Converter`, like `HdComponents`: `Dictionary<long,
  List<Block>>` for type `"114"` whose `Field(b, "m_Script")` GUID is a registered port. Keyed by the
  owning GameObject id.
- Identity: `UnityScriptPort.Resolve(GuidOf(Field(b,"m_Script")))`, cross-checked against
  `m_EditorClassIdentifier` (`Assembly-CSharp::CameraHotkeySwitch`) — a disagreement is
  `code-identity-mismatch` and the port is not emitted. `__type` is the namespace-qualified
  `TypeDescription.SerializedName` = `Type.FullName` (`Component.Serialize.cs:40`,
  `TypeDescription.cs:133`), e.g. `"Imported.Scripts.CameraHotkeySwitch"`.
- Component JSON at the shared emission site: `{ "__type": port.EmittedType, "__guid":
  StableGuid($"{Key}:{block.Id}"), "__enabled": m_Enabled != "0" }` plus mapped properties from the YAML
  body, in sorted-key order. `m_Hotkey` → `"Hotkey": 1`. `m_Cameras` → `"Cameras": [ { "_type":
  "gameobject", "go": "<node guid>" }, … ]` — a GameObject *reference*, NOT `{ "__guid": … }`, which is
  how a node declares its own identity (see `02-plan-defect-gameobject-refs.md`; engine
  `GameObject.Reference.cs:15,47,53` and shipped `basic_example.scene:250-253`) — resolved through a new
  `Context.ObjectGuidFor(long unityGameObjectId)` delegate so the
  exporter's own `StableGuid($"{Key}:{objectId}")` node identity is the single source (never a second
  GUID scheme). An unresolvable entry is dropped and reported `code-field-unmapped` once per component;
  a wholly unresolvable reference list leaves the property at its template default.
- Scene side: the census loop (`UnitySceneExport.cs:790-808`) asks the same registry; a resolved port is
  counted as `Ported` and **not** added to the `MonoBehaviour (script)` list; unresolved/external stays a
  named report line. `ComponentName` (`:1046-1052`) gains the ported type name for readability.
- Do not route this through `UnityPrefabBindings` and do not touch the model/LOD paths.

### 2.6 Options and report

- `ImportOptions.Code` (default **false**), `CodeExcludedFolders` (default `["Assets/TutorialInfo/"]`),
  `Auto(scenes, code = false)`. Default-off output must stay byte-identical.
- Window: one `Code` checkbox in the Advanced block + the corrected label; harness: `--code`.
- Report: a `CodeConversions` object
  (`{ "Found": 20, "Runtime": 6, "Ported": 5, "NotConvertible": 1, "EditorOnly": 13, "Excluded": 1,
  "External": { "Guids": 3, "Blocks": 15 }, "Blocks": { "Ported": 9, "External": 15 } }`) plus one
  grouped `Information` line per category. Issue codes: `code-external`, `code-editor-only`,
  `code-excluded`, `code-no-port`, `code-no-root`, `code-field-unmapped`, `code-orphan`,
  `code-hand-edited`, `code-identity-mismatch`. None is `conversion-skipped`, so none is an Error.

## 3. Gates (each gate's pass line)

- **G1 build, Editor/Core:** `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj
  -c Release -p:IUP_ROOT=<project> --no-incremental` with `TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp`;
  pass = `Build succeeded`, 0 errors / 0 warnings.
- **G2 build, Editor/:** `python Documentation/Unity-To-SBox-Automated/make_editor_check.py`;
  pass = 0 errors (the ~21 warnings are pre-existing). Proves the window/tree edits compile only.
- **G3 classification, scratch (no writes to the project):** `harness --code --scenes --import-shaders
  --folders Synty,Scripts C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest
  <scratch>/Assets <scratch>/report.json`. Pass = report has 20 code assets (6/13/1), 2 project GUIDs /
  9 blocks `Ported`, 3 GUIDs / 15 blocks `External`, zero `code-*` Errors, and every code file reports
  `code-no-root` (scratch has no `.sbproj`). Also `git status --short` shows nothing new in the project.
- **G4 generated output, in project:** the dev-loop import (G7) writes `Code/imported/**` plus
  `code-manifest.json`; pass = 5 `.cs` + the manifest exist, manifest `Scripts` sorted and hashed,
  `References` 9 Ported / 15 External.
- **G5 code compile (blast-radius gate, must precede G7):**
  `TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp dotnet build Code/unityimporterplus_branch_2.csproj
  -c Release`; pass = 0 errors with the 5 generated files present, and a deliberate broken-copy control
  in scratch proving the gate fails on a syntax error (probe only, never in the tree).
- **G6 binding assertion:** a bounded, uncommitted probe parses the generated Demo scene and prints
  per node: 7 `Imported.Scripts.CameraHotkeySwitch` components with `Hotkey` = {1,5,7,4,6,2,3} and each
  `Cameras` array 7 entries, every entry shaped `{"_type":"gameobject","go":"<guid>"}` (NOT `{"__guid"}` —
  see `02-plan-defect-gameobject-refs.md`) whose `go` equals the `__guid` of an existing node in the same
  file; and
  1 `Imported.Synty.PnbCore.WeatherControl` with `WindIntensity` 0.172 / `WeatherIntensity` 0.344. Also
  asserts the prefab `WeatherControl.prefab` carries one component with 1 / 0. Pass = all counts exact.
- **G7 full loop:** `dev_loop.py full --execute --import-shaders --width 1920 --height 1080 --out-dir
  <scratch> --project <project> --engine <Dev engine> --unity-src <SyntyForest>`, detached with a
  completion notice after confirming no Director-owned editor is open. Pass = `import-report.json` with
  `ConversionEnabled: true`, `verify_output.py <outRoot> <outRoot>/imported` prints `checked N files,
  0 problems`, compile stage 0 errors, capture stage writes distinct frames (`md5sum` all different).
- **G8 scene load / camera behaviour:** open `imported/synty/polygonnaturebiomes/pnb_meadow_forest/
  scene/demo.scene` (the `.sbproj` StartupScene) in the Dev editor; pass = no console exception on load,
  and play-mode captures after pressing 1 and 2 show different cameras (two distinct frames).
- **G9 idempotence + hand edit:** re-run G7; pass = every `Code/imported` file and the manifest report
  `Identical`, `ChangedFiles` empty. Then hand-edit one generated file in scratch-by-copy (or the real
  tree, restored after), re-run, and confirm `code-hand-edited` + file kept.
- **G10 hygiene:** `git status --short`, `git diff --cached --check` over the staged set; stage explicit
  paths only — `Editor/Core/{UnityCode,UnityScriptPort,UnityArchive,ImportPlan,UnityImport,ImportMerge,
  UnityPrefabExport,UnitySceneExport}.cs`, `Editor/{UnityPackageWindow,UnityAssetTree}.cs`,
  `Documentation/Unity-To-SBox-Automated/harness/Program.cs`, `Code/imported/**`, and the task folder.
  No `git add -A`/`git add .`; `Assets/imported/**` stays unstaged (generated, gitignored); role files
  and unrelated churn stay unstaged.

## 4. Risks and how each is handled

1. **One bad generated file breaks the game assembly.** Fixed templates + G5 before G7 + hash guard +
   manifest prune rule (2.4). The editor is never opened between a template edit and G5.
2. **`m_Cameras` ordering.** The generated array must preserve Unity's list order (index 0 = key 1), not
   sort by GUID; G6 asserts 7 entries per block and the activation order.
3. **Two hotkey blocks may share one camera** — the source disables every camera not at `index`, so the
   port keeps the whole array per component, exactly as authored.
4. **`Input.Pressed("SlotN")` needs the actions enabled in play mode**; if the project's control scheme
   blocks them, G8 fails and the fallback is `Input.Keyboard.Pressed(KeyCode)` in the same template —
   one site, no scene change.
5. **Stale task-45 numbers.** Gates use the re-measured 24/5/9/15 census, not 18/4/12.
6. **Code emission into a non-project Assets dir.** Impossible by construction: `CodeRoot` is null
   without a `.sbproj` + `Code` sibling, and the run then reports `code-no-root`.

## 5. Work order after PERMISSION

1. `UnityCode.cs` + kinds + classifier, G1/G3 (classification only, code option off by default).
2. `ImportMerge` multi-root + `UnityImport` code staging/manifest, G1/G4.
3. `UnityScriptPort.cs` templates, G5 first on a scratch copy, then in-tree.
4. `ScriptComponents` in prefab + scene census, G6.
5. Options/window/tree/harness flag, G1/G2/G3.
6. G7 → G8 → G9 → G10, then report for review.
