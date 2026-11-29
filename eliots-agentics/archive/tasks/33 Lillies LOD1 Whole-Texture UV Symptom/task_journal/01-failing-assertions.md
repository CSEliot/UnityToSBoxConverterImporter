# Pre-fix failing assertions (parent-run 2026-11-27 05:19)

All paths under C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest unless noted.

## A1 - LOD1 is present, not missing (context, not a failure)
models/sm_env_lillies_03.vmdl lines 12-31: RenderMeshFile name "SM_Env_Lillies_03_LOD1", import_filter exception_list ["SM_Env_Lillies_03_LOD1"]. Lines 32-51: RenderMeshFile "SM_Env_Lillies_03_LOD0". Lines 55-97: LODGroupList with two LODGroup children, meshes ["SM_Env_Lillies_03_LOD0"] at switch_threshold 0.0 and ["SM_Env_Lillies_03_LOD1"] at 50.0. The Director's clarification is consistent: do not treat this as a missing mesh.

## A2 - both LODs forced onto the whole-atlas material (FAILS as required)
models/sm_env_lillies_03.vmdl lines 99-119: DefaultMaterialGroup remaps
- from "lambert2047.vmat" -> "imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/nowind_mat_01.vmat"
- from "nature4.vmat" -> the same nowind_mat_01.vmat
materials/nowind_mat_01.vmat:22 TextureColor "imported/synty/polygonnaturebiomes/pnb_meadow_forest/textures/polygonnaturebiomes_meadow_texture_01.png" and g_vColorTint "[1.000000 1.000000 1.000000 0.000000]".
That PNG is the whole meadow texture atlas. Assertion "LOD1 does not reference the whole atlas" FAILS.

## A3 - report Information line
Documentation/export-report-synty-forest-2.json Information: "SM_Env_Lillies_03.fbx: 2 LOD levels were packed into one LOD-aware model; the switch distances are a NEW mapping from mesh names (the source has no Unity LODGroup thresholds), tunable via UnityLod."

## Not yet run (worker must run before fixing)
- A2 in task.md: headless Blender UV bounding boxes for SM_Env_Lillies_03_LOD0 vs SM_Env_Lillies_03_LOD1, from both the generated FBX and the Unity source FBX.
- A3 in task.md: resolve lambert2047.vmat / nature4.vmat to Unity .mat assets and compare their _Leaf_Texture guid to the generated TextureColor.
- A4 in task.md: fresh same-HEAD import with the source value printed beside the generated value.
