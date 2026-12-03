# Unity C# Code Import Plan

Task 45 planning deliverable. Three independent research streams were run on 2026-11-30:
Unity-side inventory, s&box target model, and importer architecture. This plan reconciles them.
No importer code was changed by this planning task.

## 1. Goal and scope boundary

Import only code that belongs to the SyntyForest Unity project, never Unity packages, `Library/`,
`Packages/`, third-party assemblies, or generated code.

The boundary is structural, not a filename convention:

- `UnityArchive.ReadDirectory` enumerates only `<project>/Assets` (`Editor/Core/UnityArchive.cs:141`).
- `SafePath` rejects any path not rooted at `Assets/` (`UnityArchive.cs:172-187`).
- A prefab/scene `m_Script` GUID with no `Code` asset in the archive is `External`: reported, never
  fetched from disk, never emitted.
- `Assets/TutorialInfo/` is excluded by a configured folder list.
- Editor-only scripts are classified and reported, never ported.

Synty-authored runtime scripts under `Assets/Synty/` count as project-owned content. They are not
package code. Editor-only Synty tooling is still excluded because s&box has no `ShaderGUI`,
`CustomEditor`, `EditorWindow`, or `AssetDatabase` equivalent.

## 2. Verified corpus

Counts verified directly against `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest`:

| Measure | Value |
|---|---|
| `.cs` under `Assets/` | 20 |
| Total C# lines | 5,256 |
| `.asmdef` / `.asmref` / `.dll` | 0 / 0 / 0 |
| Editor-only scripts | 13 (12 outside `TutorialInfo`, 1 inside) |
| Runtime `MonoBehaviour` | 6 |
| Runtime non-component | 1 (`TutorialInfo/Readme.cs`, ScriptableObject) |
| Prefabs / scenes | 687 / 4 |
| `m_Script` GUIDs in prefabs/scenes | 5 GUIDs, 18 blocks |
| Resolve to `Assets/*.cs.meta` | 2 GUIDs, 6 blocks (`CameraHotkeySwitch` x4, `WeatherControl` x2) |
| Resolve to package cache | 3 GUIDs, 12 blocks (URP camera x6, URP light x4, Volume x2) |

The wider YAML scan found 125 `m_Script` references over 45 distinct GUIDs across all assets,
including 49 orphan refs in Synty convex-hull `.asset` files. Those are asset-data references, not
prefab/scene attachments; they stay out of scope and are reported as unresolved asset references.

Runtime scripts:

| Script | Attach sites | Portability |
|---|---|---|
| `CameraHotkeySwitch` | 4, Demo scene | Port with s&box input mapping; only first-party user-facing script |
| `WeatherControl` | 2, prefab + scene | Report-only until generated foliage/water shaders expose wind uniforms |
| `Generic_SimpleRotate` | 0 | Port as the first template fixture |
| `Generic_SimpleTranslate` | 0 | Port |
| `Generic_WaterBob` | 0 | Port after time/random mapping is fixed |
| `HeightMapAssigner` | 0 | Not convertible: class is `HeightmapAssigner` (filename mismatch), terrain tooling |

Never infer a class name from a filename. Parse the class declaration and prefer
`m_EditorClassIdentifier` (`Assembly-CSharp::CameraHotkeySwitch`) when present.

## 3. Target model

The s&box target is a component, not a MonoBehaviour clone:

- `class X : Component`, one component per file.
- Serialized members become `[Property]`; Unity public-field serialization is implicit and must be
  made explicit. Static and `[JsonIgnore]` members are not serialized.
- Lifecycle: `Awake` -> `OnAwake`, `OnEnable` -> `OnEnabled`, `Start` -> `OnStart`,
  `Update` -> `OnUpdate`, `FixedUpdate` -> `OnFixedUpdate`, `OnDisable` -> `OnDisabled`,
  `OnDestroy` -> `OnDestroy`. There is no `LateUpdate`; do not fake it.
- `[ExecuteAlways]` requires `Component.ExecuteInEditor` plus explicit `Scene.IsEditor` guards.
- Editor scripts belong in the s&box `Editor/` assembly, not `Code/`.
- Component identity in scenes/prefabs is the type-name string, not a GUID. The Unity GUID map is
  therefore an importer manifest, not a rewritten scene GUID.
- `UnityEngine.*`, `UnityEngine.InputSystem`, `System.Reflection`, arbitrary `System.IO`, threading,
  coroutines, `Invoke`/`SendMessage`, `UnityEvent`, `ScriptableObject`, `Resources.Load`,
  `AssetDatabase`, Unity UI/Animator/Particles/Terrain/NavMesh are unsupported. A generic source
  translator is rejected: one bad file breaks the whole assembly, and compiling is not behaving.

Minimum v1 subset: `Component`, `[Property]` primitives/enums/`GameObject`/`Component`/`Vector3`
family, lifecycle hooks, `GameObject`/`Transform`/`Components`/`Scene`, `Input.Keyboard`/`Input.Down`,
and direct field access between imported components.

## 4. Importer design

### 4.1 New kind and ownership axis

Add `Code` and `CodeSupport` to `UnityAssetKind` (`UnityArchive.cs:13`); `.cs` -> `Code`,
`.asmdef` -> `CodeSupport`, `.dll` stays unsupported. `ReadDirectory` already sees every `.cs`; the
only blockers are `Classify` (`:189-198`), `Selected` (`:162`), and `IsEnabled` (`UnityImport.cs:82-88`).

Ownership is computed by a new engine-free `Editor/Core/UnityCode.cs`:

| Role | Rule | Result |
|---|---|---|
| `Excluded` | path prefix in `CodeExcludedFolders` (default `Assets/TutorialInfo/`) | report, never port |
| `EditorOnly` | path segment `Editor`, or base type `Editor`/`EditorWindow`/`ShaderGUI`/`ScriptableWizard`, or `[CustomEditor]` | report with names, never port |
| `External` | prefab/scene script GUID absent from archive `Code` assets | report, never fetch or emit |
| `Runtime` | otherwise | port candidate if a template exists |

### 4.2 Port registry, not a translator

`Editor/Core/UnityScriptPort.cs` holds hand-authored templates keyed by Unity script GUID, with a
class-name fallback. A port is emitted only when the template resolves and the code asset is in the
same plan. Otherwise report and emit nothing: a dangling `__type` makes a scene unloadable.

Property values come from the prefab/scene YAML block, not from the C# body. A serialized field with
no template mapping produces `code-field-unmapped`, never silent loss.

Namespace by Unity folder (`Imported.Synty.PolygonGeneric`, etc.) to prevent collisions between
vendor copies and user types.

### 4.3 One emission site

Prefab and scene export share `Converter.Node` (`UnityPrefabExport.cs:1506`). Components are
appended at one site (`:1532`, `:1568-1582`). Add `ScriptComponents` keyed by script GUID, built like
`HdComponents` (`:908-910`), and emit ported components there. Remove type `114` from the
"not converted" blanket at `:1379-1380` only when the port resolved. Scene census
(`UnitySceneExport.cs:590-608`) skips resolved ports and keeps `MonoBehaviour (script)` for
unresolved/external blocks.

### 4.4 Generated code location and manifest

Generated code lives under `Assets/imported/code/`, using the existing stage -> SHA-256 -> merge ->
move transaction (`UnityImport.cs:307-315`, `ImportMerge.cs:51-107`). Lowercase filenames; class
names stay PascalCase. Code is ordered first in the plan (`ImportPlan.cs:188`) because commits are
not atomic across files.

`code-manifest.json` is committed beside the code:

- sorted by GUID, indented, no timestamps or absolute paths;
- per script: GUID, source path, assembly, class, ownership, status, emitted type, file, SHA-256;
- `References`: every attach-site GUID, block count, resolution (`Ported`/`External`/`NotConverted`);
- SHA-256 detects hand edits and orphaned scripts.

`Code/imported/` is the fallback root if the slice 1 compile probe proves `Assets/imported/*.cs` is
not compiled by s&box. That fallback costs a multi-root `ImportMergePlan` change; do not choose it
before the probe.

### 4.5 Options, report, conflicts

- `ImportOptions.Code` default `false`; `CodeExcludedFolders` default `Assets/TutorialInfo/`.
  Existing imports remain byte-identical when disabled.
- One checkbox in the Advanced block (`UnityPackageWindow.cs:104-109`); correct the blanket
  "scripts are not reproduced" label at `:112`.
- Grouped report: runtime found/ported/not converted, editor-only, excluded, external GUIDs/blocks.
  `ImportIssue` codes: `code-external`, `code-editor-only`, `code-excluded`, `code-no-port`,
  `code-field-unmapped`, `code-orphan`, `code-hand-edited`.
- Generated files default to Replace in the conflict window, visibly, because the importer owns
  them. Hand edits are detected by manifest SHA-256 and kept, never silently overwritten.

## 5. Slices

### Slice 1: census only, zero writes

Add `Code` kind, ownership classifier, tree/report rows, and the compile probe. No code files
written. Gate: SyntyForest reports 20 scripts (6 runtime, 13 editor-only, 2 excluded), 3 external
GUIDs / 12 blocks, 2 project GUIDs / 6 blocks; `Assets/imported` unchanged; a 5-line
`Assets/imported/code/_probe.cs` compiles in the Dev editor; no `Packages/` or `Library/` paths.

### Slice 2: options and manifest, no ports

Add `Code` option, exclusion list, manifest writer, report section. Gate: 20 script entries + 5
reference entries (3 External); `TutorialInfo` excluded; two runs byte-identical; default-off
reproduces the old report exactly.

### Slice 3: port registry and prefab rebinding

First template `Generic_SimpleRotate`; add `ScriptComponents`, dependency edge, code-first ordering,
emission. Gate: a prefab carrying its GUID emits exactly one component with stable `__guid` and a
resolvable emitted type; generated file contains no `UnityEngine`; offline compile passes; an
unported `WeatherControl` still reports; a URP script emits nothing and reports `code-external`;
unchanged reimport writes nothing.

### Slice 4: scene rebinding and attached runtime scripts

Port `CameraHotkeySwitch` with s&box `Input` mapping, `Generic_SimpleTranslate`, `Generic_WaterBob`.
`WeatherControl` is report-only unless the generated shaders expose wind uniforms. Gate: Demo scene
emits 4 camera-switch components with `m_Hotkey` 1-4 preserved; zero `MonoBehaviour (script)` lines
for project-owned scripts; package blocks still report once; `HeightMapAssigner` named as not
convertible.

### Slice 5: conflict and idempotence

Add generated-file conflict handling and manifest checks. Gate: second run `Identical` for all code;
hand-edited file reports `code-hand-edited` and is kept; deleted Unity script reports `code-orphan`
and keeps the file; replace path passes the pre-write hash recheck.

## 6. Risks and open questions

1. Does the s&box compiler accept `.cs` under `Assets/imported/`? Slice 1 probe decides the root.
2. Exact `__type` token for a user component: read it from a saved editor prefab, do not guess.
3. `CameraHotkeySwitch` input mapping: `Input.Pressed` with a project control scheme, or report-only.
4. `WeatherControl` writes Unity global shader properties; generated foliage/water shaders need a
   bridge before it can be ported.
5. Manifest when `Code=false`: recommendation is write only when `Code=true`; pin this in slice 2.
6. Vendored Synty code under `Assets/` is EULA-encumbered; confirm the license permits porting the
   runtime scripts, not just the art.
7. Generated code is user-editable; manifest hashes are mandatory before any overwrite decision.

## 7. Research evidence

- `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/code-import-architecture.md`
- `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/code-import-unity-inventory.md`
  (stream hit its iteration cap; counts re-verified in §2)
- `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/code-import-sbox-target.md`
  (stream hit its iteration cap; mapping captured in §3)
