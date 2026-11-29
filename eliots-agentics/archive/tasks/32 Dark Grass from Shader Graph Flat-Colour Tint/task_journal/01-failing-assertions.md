# Pre-fix failing assertions (parent-run 2026-11-27 05:19)

All commands run from C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2.

## A1 - dark tint on generated grass .vmat (FAILS as required)
Command: grep g_vColorTint in Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/plants/grass_mid_01.vmat, grass_01.vmat, grass_tall_mat_02.vmat
Result:
- grass_mid_01.vmat:22 g_vColorTint "[0.124550 0.169811 0.037647 1.000000]"
- grass_01.vmat:22 g_vColorTint "[0.125490 0.168627 0.039216 1.000000]"
- grass_tall_mat_02.vmat:22 g_vColorTint "[0.125490 0.168627 0.039216 1.000000]"
Each file also has TextureColor pointing at an already-coloured grass .tga. Assertion "no dark multiply over albedo" FAILS.

## A2 - the tint is a verbatim Shader Graph flat-colour property (FAILS as required)
Command: grep _Leaf_Base_Color in C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Materials/Plants/Grass_Med_Mat_01.mat and Grass_Tall_Mat_02.mat
Result:
- Grass_Med_Mat_01.mat:284 `_Leaf_Base_Color: {r: 0.12454951, g: 0.16981131, b: 0.037646845, a: 1}`
- Grass_Tall_Mat_02.mat:285 `_Leaf_Base_Color: {r: 0.1254902, g: 0.16862746, b: 0.039215688, a: 1}`
Both also carry `_Leaf_Flat_Color: 1`. Editor/Core/UnityMaterial.cs:405-408 maps exactly this pair into g_vColorTint. Assertion "tint is not a copy of that property" FAILS.

## A3 - report B ambiguity delta (recorded, NOT yet a regression verdict)
Command: python JSON diff of Documentation/export-report-synty-forest.json vs Documentation/export-report-synty-forest-2.json
Result: Unresolved 31 -> 43; all 12 new entries are `ambiguous-material`, all grass/wildflower FBXes, message "Color texture Grass_01.tga matches multiple materials; no dependency was inferred. Candidates: ...". Warnings 122 -> 134, Information 7262 -> 10089, Files 2904 -> 2989. TextureProcessing SourceDecodes 3 -> 85. Because the two reports differ in options and A predates HEAD cd90168, this is a LEAD, not a code regression. Requires a same-HEAD same-options run before any attribution.

## Not yet run (worker must run before fixing)
- A3 in task.md: Foliage.shadergraph `_Leaf_Flat_Color` branch wiring (concatenated JSON objects; decode each separately).
- A4 in task.md: fresh same-HEAD harness import with source-value-beside-generated-value assertion.
