# Task 47 - Multi-mesh RenderMeshFile: one block per mesh

2026-12-02 - Task Worker (subagent). Fix for the 100x/1e-6 scale loss proven by structure in
journal 10: one `RenderMeshFile` block that imports N meshes compounds `import_scale` N times
(`0.01^N`). Measured: windmill_01 (2 meshes) 0.103 m instead of 10.29 m; warpgate_01 (3 meshes)
1e-6, invisible; windmill_02 (2 meshes). Single-mesh FBXs were correct because 0.01^1 = 0.01.

## Code change

`Editor/Core/UnityImport.cs:1779-1786` (`ModelDocument`, which writes the whole `.vmdl`; the write
path for `RenderMeshFile`/`exception_list` lives here, not in UnityMaterial/UnityShaderGraph).

Before:

```csharp
var renderMeshes = lodGroups.Length > 0 || bodyGroups.Count > 0
    ? string.Join( "\n", meshes.Select( m => RenderMeshFile( m, mesh, new[] { m }, true, scale ) ) )
    : RenderMeshFile( null, mesh, meshes, meshes.Length > 0, scale );
```

After (only the condition changed; the per-mesh branch already writes one named block with a
one-name `exception_list`):

```csharp
// A single block that imports N meshes also compounds import_scale N times (0.01^N), which rendered the
// two-mesh windmill at 1e-4 and the three-mesh warpgate at 1e-6, so multi-mesh FBXs get one block per mesh.
var renderMeshes = lodGroups.Length > 0 || bodyGroups.Count > 0 || meshes.Length > 1
    ? string.Join( "\n", meshes.Select( m => RenderMeshFile( m, mesh, new[] { m }, true, scale ) ) )
    : RenderMeshFile( null, mesh, meshes, meshes.Length > 0, scale );
```

`meshes.Length > 1` reuses the shape already proven by the birch tree (named blocks, one mesh each)
and by bodygroup models, so no new serialization code was written. `meshes` is the mesh-name list
the importer already derives from the FBX node graph, which is why the windmill's two names
(`SM_Bld_Windmill_01`, `SM_Bld_Windmill_01_Blades_01`) were already in the old block's exception
list. Single-mesh FBXs keep the unnamed block and produce byte-identical vmdls.

## Build gate

```
$ dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

## Vmdl before -> after

Before (stale on disk, kept by the merge): one `RenderMeshFile`, no `name`, `exception_list` =
`SM_Bld_Windmill_01` + `SM_Bld_Windmill_01_Blades_01`. After (forced write; mtime 2026-12-03
00:29:32):

| model | FBX meshes | blocks before | blocks after | names per block |
|---|---|---|---|---|
| sm_bld_windmill_01 | 2 | 1 | 2 | 1 each |
| sm_bld_windmill_02 | 2 | 1 | 2 | 1 each |
| sm_bld_warpgate_01 | 3 | 1 | 3 | 1 each |

Each block keeps `import_scale = 0.01`, so the scale is applied once per mesh instead of N times.

## Continuation 2026-12-03: why the first re-import changed nothing

`ImportMerge.Commit` only writes `Outputs.Where( c => c.ExistingHash == null || c.Conflict && c.Replace )`,
and `Replace` defaults to false, so a bare `dev_loop.py import` **keeps every existing differing
generated file** and reports `changed=0`. The new multi-block text was generated correctly on every
run and then discarded. Evidence from a direct harness run:

```
CALLER .../Models/sm_bld_windmill_01.vmdl groupMeshes=2 rendered=2 chosen=2
MODELDOC .../sm_bld_windmill_01.fbx meshes=2 bodygroups=0
GEN sm_bld_windmill_01.fbx blocks=2 chars=1157
WRITE ...sm_bld_windmill_01.vmdl.iup blocks=2 sha=6085276568E6  (on disk sha=56b9af8b2ae4)
report Conflicts: sm_bld_windmill_01.vmdl, sm_bld_windmill_02.vmdl, sm_bld_warpgate_01.vmdl -> "Keep existing"
```

Operational consequence: a **full** run moves `Assets/imported` aside first, so everything is fresh and
the fix lands; a standalone `import` run silently keeps stale outputs from any generator change.
Delete the affected files (or set Replace) when verifying a generator change with a bare import.

Two side findings: `dev_loop.py:460-462` reprints only stdout lines starting `assets=`/`issues=`/two
  spaces, so harness stderr prints never reach a dev_loop log (instrumented runs must call the harness
  directly); and a direct harness run needs `env -u PYTHONPATH -u VIRTUAL_ENV -u PYTHONHOME` or channel
  extraction dies on the Hermes venv's Pillow.

## Correction 2026-12-03: blast radius is 26 models / 77 meshes / 51 added blocks (not three)

The earlier conclusion "only these three were multi-mesh in one block" was an undercount. Verified by
scan of the generated corpus (677 `.vmdl` under `Assets/imported`, 2026-12-03 01:34, script under the
Hermes scratch dir, re-runnable):

- 590 vmdls have one RenderMeshFile block (single-mesh models, unchanged path).
- 86 have more than one; 267 blocks in total.
- Of those 86, 60 carry `LODGroupList` or `BodyGroupList` in the vmdl text - they already took the
  per-mesh branch before this fix and are unchanged (190 blocks between them).
- The remaining **26 models** have neither LOD groups nor bodygroups and more than one mesh: they are
  the ones the old `:1784` condition sent through the single unnamed block. They now carry **77 named
  blocks**, so **51 blocks were added** by this change.
- Pre-fix arithmetic: 590 unnamed single-mesh + 26 unnamed multi-mesh + 190 named LOD/bodygroup =
  **806**, exactly the block count the original scan recorded. Post-fix: 590 + 77 + 190 = 857. The old
  scan number was right; its reading of the 26 multi-mesh unnamed blocks was wrong.
- Every one of the 267 named blocks has `exclude_by_default = true`, a one-name `exception_list` and
  `import_scale = 0.01` (0 blocks list two meshes, 0 have an empty list).

Largest compounding cases now fixed: `sm_gen_prop_keypad_01` 11 meshes (was 0.01^11), `sm_veh_steam_car_01`
8, `sm_gen_env_skyline_01` 4, plus the chests/levers/buttons/clock/pipe-valve set, the waterwheel pair,
handcart, fence gate sets, wall windows, windmill_01/_02, warpgate_01, gate_small_01. A frame comparison
must expect these props to appear or change size; they are corrections, not regressions.

Physics follow-up (critic finding 2, `UnityImport.cs:1784`): 13 of the 26 now-split models carry a
physics shape - 5 `PhysicsMeshFromRender` (windmill_01/_02, warpgate_01, gate_small_01, steam_car_01)
and 8 `PhysicsHullFromRender` with `hull_mode = HullPerMesh` (keypad_01, chest_01, clock_01,
button_01/_02, lever_01/_02, switch_01). The multi-block + PhysicsMeshFromRender combination had no
prior instance in this corpus, so its compile/collision behaviour is still to be closed by the
in-flight run, not assumed here.

The temporary instrumentation (`CALLER`, `MODELDOC`, `GEN` Console.Error lines) was removed before the
final build; `grep -c 'Console.Error.WriteLine' Editor/Core/UnityImport.cs` is 0, build 0/0, scoped
`git diff --check` exit 0. A full ON run (`dev-loop-on6`) was started to capture cameras 5/6 with the
fix; its result is the rendered proof and belongs in the next note.
