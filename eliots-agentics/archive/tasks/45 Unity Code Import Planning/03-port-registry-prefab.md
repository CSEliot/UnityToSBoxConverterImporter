# Slice 3: Port Registry and Prefab Rebinding

Status: NOT STARTED

## Goal
Emit the first authored component port and rebind a prefab `m_Script` block to it.

## Anchors
- New `Editor/Core/UnityScriptPort.cs`
- `Editor/Core/UnityPrefabExport.cs:931-932`, `:1506`, `:1532`, `:1568-1582`, `:1379-1380`
- `Editor/Core/ImportPlan.cs:128-141`, `:188`, `:193-197`
- `Editor/Core/UnityImport.cs:82-88`, `:307-315`, `:316-355`

## Work
- Add a GUID-keyed port registry of hand-authored templates; no generic translator.
- Add `ScriptComponents` to prefab export and one emission branch at the shared component site.
- Add a Code dependency edge and order code before prefabs/scenes.
- First template: `Generic_SimpleRotate`; `WeatherControl` remains report-only.
- Emit `__type`, stable `__guid`, `__enabled`, and mapped properties from YAML values; report unmapped fields.

## Gate
- A prefab carrying the rotate GUID emits exactly one component whose `__type` resolves and whose `.cs` exists at the manifest path.
- Generated file contains no `UnityEngine` token and passes the offline compile gate.
- `WeatherControl` still reports not converted; a URP script emits nothing and reports `code-external`.
- Unchanged reimport writes nothing.
