# Pre-fix failing assertions (parent-run 2026-11-27 05:19)

## A1 - flat-colour tint with the Unity keyword OFF (FAILS as required)
C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Materials/LOD_Cards/Card_Tree_Meadow_02.mat:
- line 40-46 m_ValidKeywords: `_ALPHATEST_ON`; m_InvalidKeywords: `_CARDTOGGLE_ON`, `_EMISSION`, `_LEAFFLATCOLOURSWITCH_ON`.
- line 83 `_LeafFlatColourSwitch: 1`, line 86 `_Leaf_Flat_Color: 1`.
- line 94 `_LeafBaseColour: {r: 0.26274526, g: 0.4056604, b: 0, a: 0}`.
Generated Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/lod_cards/treemeadow_02.vmat:21 g_vColorTint "[0.262745 0.405660 0.000000 1.000000]".
Editor/Core/UnityMaterial.cs:405-408 gates on the FLOAT Number("_LeafFlatColourSwitch", 0) == 1, not on the keyword. Assertion "the tint is gated the way Unity gates it" FAILS.

## A2 - the tree LOD0 model uses a different material (context)
Generated models/sm_env_tree_meadow_02_lod0.vmdl lines 131-147: DefaultMaterialGroup remaps from "lambert2059.vmat" -> "imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/plants/tree_mat_03.vmat".
materials/plants/tree_mat_03.vmat:22 g_vColorTint "[1.000000 1.000000 1.000000 1.000000]", :23 TextureColor "imported/synty/polygonnaturebiomes/pnb_meadow_forest/textures/plants/leafpatch_04.tga".
Unity Tree_Mat_03.mat:293 `_Leaf_Base_Color: {r: 1, g: 1, b: 1}`, :193 `_Leaf_Flat_Color: 0`.
Assertion 2 in task.md (source leaf texture guid vs leafpatch_04.tga) is OPEN, not yet run.

## Not yet run (worker must run before fixing)
- A3 in task.md: census of LEAFFLATCOLOURSWITCH keywords across all foliage .mat and of non-white tints in generated .vmat.
- A4 in task.md: fresh same-HEAD import with source value beside generated value.
- Foliage.shadergraph Vertex Color / SurfaceDescription.BaseColor wiring and engine complex.shader vertex-colour support.
