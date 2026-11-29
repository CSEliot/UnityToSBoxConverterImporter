
# Task 36/38 — review-fix log (2026-11-27)

## Finding 1 (HIGH, ACCEPTED) — FBX OO direction reversed / clone re-attached to LOD0-1

Before:
```csharp
var connected = links.Where( c => Text( c.Properties[0] ) == "OO" && Integer( c.Properties[1] ) == meshId && materials.ContainsKey( Integer( c.Properties[2] ) ) )
    .Select( c => Integer( c.Properties[2] ) ).Distinct().ToArray();
var template = links.First( c => Text( c.Properties[0] ) == "OO" && Integer( c.Properties[1] ) == meshId && Integer( c.Properties[2] ) == materialId );
var slotLink = new Node { Name = "C", Terminated = template.Terminated };
... connections.Children.Add( slotLink );
foreach ( var link in links.Where( c => Integer( c.Properties[1] ) == materialId && !( OO ... ) ) ) { ... extra.Properties[1] = LongProperty( fresh ); ... }
```
After:
```csharp
var connected = links.Where( c => Text( c.Properties[0] ) == "OO" && Integer( c.Properties[2] ) == meshId && materials.ContainsKey( Integer( c.Properties[1] ) ) )
    .Select( c => Integer( c.Properties[1] ) ).Distinct().ToArray();
var template = links.First( c => Text( c.Properties[0] ) == "OO" && Integer( c.Properties[2] ) == meshId && Integer( c.Properties[1] ) == materialId );
template.Properties[1] = LongProperty( fresh );
foreach ( var link in links.Where( c => Integer( c.Properties[2] ) == materialId ) ) { ... extra.Properties[2] = LongProperty( fresh ); ... }
```
Disposition: fixed exactly as specified; whole function re-read afterwards. LOD0/LOD1 links still point
at the original material ID; only the furthest LOD's link points at the clone. Guard, fresh-ID allocation,
SYNTHETIC name and changes line retained. No importer run: validity of the serialized FBX remains unproven.

## Finding 2 (HIGH, ACCEPTED) — viewport pixel height incorrectly in distance formula

Before: `d = size * ViewportHeightPixels / (2 * c * tan(fov/2)) * multiplier`, with a `ViewportHeightPixels = 1080` property, its validation, and a report line naming "1080 px viewport".
After: `d = size / (2 * c * tan(fov/2)) * multiplier`; property and validation removed; doc comment states
`c = h/H = S/(2 d tan(fov/2))` so H cancels and no viewport knob is needed; report line keeps FOV and the
global multiplier only. `grep -rn ViewportHeightPixels Editor/Core` returns no references.

## Finding 3 (MEDIUM, ACCEPTED) — last-write-wins across prefabs

Before: `models[last.Model].ModelInfo.LodMaterialGuids[last.Mesh] = last.Material;`
After: read existing value; equal => keep unchanged; different => append `LodCardIssue(prefab, mesh, guid,
"Conflicting furthest-LOD material guid '...' was already recorded; no value was overwritten.")` and skip.

## Finding 4 (MEDIUM, ACCEPTED) — arbitrary first prefab binding

Before: `var guid = named ?? (refs.Length == 1 ? refs[0] : null); if (guid != null) prefabLodGroups.TryAdd(guid, ...);`
After: collect all candidates into `lodBindings`; an exact-name prefab/model candidate outranks a
single-ref candidate; with no exact match exactly one candidate is required; several candidates at the
winning rank or disagreeing size/heights emit `lod-group-ambiguous` issues and skip. Comment documents
the deterministic rule.

## Finding 5 (EVIDENCE, ACCEPTED)

Verbatim `git diff --numstat` and `git diff` for `Editor/Core/UnityImport.cs` and `Editor/Core/UnityLod.cs`
appended to tasks 37 and 38 `02-implementation.md`. Honesty caveat appended to all three journals and
restated below. Oracle claim in task 36 journal narrowed to the generated `.vmdl` schema; `AddFaceGroup`
is a procedural-mesh API. This file records all five dispositions.

## Compile gate (final, verbatim)

```
Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:01.97
BUILD_EXIT=0
```

## Honesty caveats

Compilation only: no proof of valid binary FBX, no proof of generated-output correctness, no importer CLI
under the 05:54 Director order. Task 36's four passing assertions are seam-presence (self-referential);
three generated-output assertions still fail because `Assets/imported/` is stale by design. Only the
Director's re-import and in-editor look check can prove the visible result.
