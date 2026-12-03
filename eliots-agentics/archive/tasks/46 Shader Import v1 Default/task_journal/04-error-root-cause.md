# 268-error root cause and full issue list

## Root cause of `export-report-synty-forest-5.json`

All 268 `Completion.Errors` trace to one seam: the importer's post-commit per-asset compile loop
competes with the editor's own content build, which owns the project's writable roots. Every one of
the 268 paths logs `Not compiling <path>: a content build is running` in
`sbox-dev-2026-12-01.1.log`. The blocking build ran 06:02-06:14 (`1160 compiles, 126 failed,
599 blocked`); the follow-up build at 06:14-06:16 (`725 compiles, 0 failed, 0 blocked`) compiled
all 268 resources. Their `_c` artifacts exist on disk, so no resource permanently failed.

Category table:

| Category | Count | Mechanism |
|---|---|---|
| `.vmat` refused-then-compiled | 133 | per-asset `Compile()` refused while content build owned roots |
| `.tmat` companion | 131 | each converted `.mat` emits vmat+tmat, so refusals double-count |
| sky-gradient `.vtex` | 4 | generated TGA/vtex blocked by same build; compiled after 30 s budget |
| `.vmdl` | 0 | 5 prior vmdl errors are gone |

By message: 256 "dependencies did not become ready within 30 seconds" and 12 "no compiled
resource became available". By extension: 133 `.vmat`, 131 `.tmat`, 4 `.vtex`.

New vs `export-report-synty-forest-4.json`: 175 new error lines, 18 gone. The jump 111 -> 268 is
mostly 131 spurious `.tmat` errors plus 40 newly-refused vmats and 4 sky vtex, not a shader compile
failure. All 14 generated shaders compiled.

Fix seam: `Editor/ImportAssetPreparation.cs:108-137`. Split waiting from compiling; when
`Compile(true)` is refused because a content build is running, re-queue after the build drains
instead of emitting a 30-second dependency error. Also fix the repair tool at
`ImportAssetPreparation.cs:41` to include assets with `IsCompiled == false`, otherwise
`unity_import_repair_resources` cannot fix the 12 "never compiled" resources. For v1.0 ordering,
register/compile generated `.shader` documents before any material that references them.

## Dominant new issue the Director did not name

TMAT is emitted for every material, not only terrain layers. `ImportPlan.cs:195` uses the global
`options.Tmat`, and `ImportOptions.Auto(additionalTerrainMaterials)` passes it into the Tmat slot.
Report-4 had Tmat=true on 28 terrain layers; report-5 has Tmat=true on 245/245 materials. This
produces 217 non-terrain `.tmat` files and 129 of the new errors; 92 assets fail only on their
spurious `.tmat`. The editor checkbox tooltip promises terrain-only. Fix: gate Tmat on
`terrain`, not the global option.

## Sky gradient resource defect

The 4 `*.tga.vtex` files are the only `.vtex` resources in the tree, use a double extension, and
compete with a second `<name>_tga_<hash>.generated.vtex` for the same pixels. Producer:
`UnitySceneExport.cs:189`; consumer: the sky `.vmat` `SkyTexture` pointing at the `.tga`. Fix:
one texture owner, no `name.tga` / `name.tga.vtex` identity clash, and validate BC7 mip-ability.

## Pre-existing source-data gaps (unchanged)

- 13 missing-texture GUIDs: Synty_Fabric x3, Synty_Refractive_Transparent x3, Gen_Ember x2,
  terrain rock/cobblestone x5.
- 12 ambiguous grass/wildflower material assignments.
- 17 unassigned material slots, including water plane `lambert2`, stone walls, cloud rings,
  rapeseed clumps, butterflies, leaf FX.
- 1 prefab material override on Generic_Characters.fbx.
- All 4 scenes report 0 prefab instances; the converted assets are not referenced by the scene
  conversion output.

## Real image-level failure

`lod_cards/treemeadow_02.tga` is a type-10 RLE TGA that fails to decode; 64 `describe failed`
retries on `shaders/foliage.vmat`. This is not one of the 268 errors but burns the content build.

## Report-state fix applied

`UnityImport` report JSON now records `ShaderGraphConversion` with
`ConversionEnabled`, `ReplaceHandPorts`, and `GeneratedShaders`, so a report can never be ambiguous
about which mode produced it. Verified on a fresh off run:
`{'ConversionEnabled': False, 'ReplaceHandPorts': False, 'GeneratedShaders': 0}`.

## Status

Shader import remains default OFF. The experimental path is opt-in. No shader-conversion fix has
been re-enabled. These findings are recorded, not yet fixed; the 268-error gate and TMAT config bug
must be fixed before any default-on discussion.
