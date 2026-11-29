# 03-implementation - Task 34 (Tree Meadow 02 Wrong Colour)

Date 2026-11-27. Worker turn under PERMISSION, re-baselined on HEAD ff5182b (task 32's commit). Director 2026-11-27 05:54 standing order honoured: NO importer CLI run, NO harness import, NO building/city--1/SyntyForest round, NO byte-identity diff, NO verify_output.py, NO fresh import report, NO `Assets/imported/` regeneration, NO editor launch, NO git add/commit/push. Only static source reads/greps, three scratch-only Python probes (outside the repo), and the allowed dotnet compile gate were run. `status.md` was NOT rewritten. `Editor/Core/UnityMaterial.cs` was NOT edited: its bytes are unchanged (BOM absent, LF 573, CRLF 0, 33700 bytes).

## Decision first: no code edit is warranted

The objective material-mapping defect exists and was found and fixed headlessly by task 32 at HEAD ff5182b. Re-measuring the current on-disk output confirms the tree and LOD-card vmats already carry the corrected value. Re-adding a tint (flat-colour or keyword-gated) would re-introduce the confirmed defect and is explicitly forbidden by the Master record. The remaining appearance gap is M2, a shader limitation that this task must only report (task 35 owns shader work).

## Falsifier-by-falsifier result

### M1 - RE-DERIVED, premise FALSE, defect ALREADY FIXED at ff5182b

Own named falsifier (decode the concatenated JSON of Foliage.shadergraph; find the Branch predicate's PropertyNode and BooleanShaderProperty definition; enumerate keyword sets). Static probe `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task34-foliage-probe2.py`:

```
python3 .../task34-foliage-probe2.py
objects 1404
keyword _LEAFFLATCOLOURSWITCH_ON count 0
keyword _LEAF_FLAT_COLOR_ON count 0
keyword FlatColourSwitch count 0
TERM Leaf Flat Color hits 2
  {"m_Type": "UnityEditor.ShaderGraph.BooleanMaterialSlot", "m_DisplayName": "Leaf Flat Color", ...}
  {"m_Type": "UnityEditor.ShaderGraph.Internal.BooleanShaderProperty", "m_Name": "Leaf Flat Color",
   "m_DefaultReferenceName": "_Leaf_Flat_Color", ...}
```

The graph contains no keyword string at all, so `_LEAFFLATCOLOURSWITCH_ON` cannot be the predicate of its Branch. The predicate is the Boolean property `_Leaf_Flat_Color` serialized in `.mat` as a float. Task 32's recorded backward walk (`tasks/32.../task_journal/03-failing-assertions-rerun.md:38-57`) is independently corroborated. Therefore the challenged M1 reading ("Unity gates on the keyword") is FALSE; do NOT fabricate a keyword rule. The real defect was multiply-versus-replace: `g_vColorTint` multiplies `TextureColor`, while Unity's flat-colour Branch REPLACES albedo. Task 32 removed the two dark-tint branches from `Editor/Core/UnityMaterial.cs` (`IsShaderGraph` block, current lines 403-417), and the generated tree artifacts now show the corrected value (positive assertion below). M1 resolves to "already fixed by task 32"; no new edit.

Census (report-only, Post-Task Follow Up; gate on `Pipeline == Urp` was NOT widened):

```
grep -rl --include='*.mat' -E '^[[:space:]]*- _Leaf_Flat_Color: 1$' <SyntyForest>/Assets/Synty | wc -l  -> 18
of those with _LEAFFLATCOLOURSWITCH_ON in m_InvalidKeywords -> 17
not invalid: Tree_Mat_04.mat (float 1, keyword absent from both m_ValidKeywords and m_InvalidKeywords)
```

All 17 that carry the keyword place it in `m_InvalidKeywords` (explicitly OFF), never `m_ValidKeywords` - a stale keyword, consistent with the graph having zero keyword strings.

### M2 - CONFIRMED AS A SEPARATE LIMITATION (report only; no shader work here)

Own named falsifier: read `Vertex Color` nodes and `SurfaceDescription.BaseColor` wiring in Foliage.shadergraph, then check whether s&box `complex.shader` applies mesh vertex colours.

```
python3 .../task34-foliage-probe4.py
vertex color nodes 8
VC 00b1d13362884368be4cdc111dfaf6ab reaches BaseColor? True closure 23
VC f2652c4efbda4b64a7cb18a990cac7b3 reaches BaseColor? True closure 6
BACKWARD WALK FROM SurfaceDescription.BaseColor: ... <- Redirect <- Branch(0fa1c221)
  <- Lerp <- Branch(e5a34617) <- ... <- Branch(f4d5735b) <- ... <- Vertex Color(f2652c4e) ...
```

Unity's Vertex Color therefore feeds BaseColor in Foliage.shadergraph. On the s&box side there is no `complex.shader` source in the checkout (only `game/core/shaders/complex.shader_c` and `.meta`); the compiled artifact's colour-parameter string table contains only `g_vColorTint` (two occurrences, both inside that exact name) and no vertex-colour input symbol:

```
python3 .../task34-complex-probe.py
size 5181281
at 103724 ... g_vColorTint ... Color,10/20 ...
at 122806 ... g_vColorTint ... Color,10/20 ...
grep -a -o -i -E "vertex.?color|COLOR0|vColor" complex.shader_c | sort | uniq -c
      2 vColor      # both are the substring of g_vColorTint
```

So Unity applies a vertex-colour contribution that s&box's complex shader does not reproduce. This is a genuine limitation, NOT permission to fabricate a tint. Per A5, all shader authoring stays with task 35; task 34 reports it only. The s&box backup `Assets/shaders/foliage.shader` already exists (task 35) and is not touched by this task.

### M3 - FALSIFIED (no UnityImport.cs change; task 33 owns that file)

```
Tree_Mat_03.mat:78-80  - _Leaf_Texture: m_Texture {fileID: 2800000, guid: 505a7257842a88842ad06ec7a42415db, type: 3}
leafPatch_04.tga.meta:2  guid: 505a7257842a88842ad06ec7a42415db
generated tree_mat_03.vmat:23  TextureColor "imported/.../textures/plants/leafpatch_04.tga"
```

GUID resolves exactly to `leafPatch_04.tga`, which is the generated `TextureColor`. M3 is FALSIFIED; no material-selection escalation to the Master is needed.

## Positive assertion - Unity source value beside generated value (existing on-disk artifacts)

```
=== card material source vs generated ===
Card_Tree_Meadow_02.mat:40  m_ValidKeywords:
Card_Tree_Meadow_02.mat:42  m_InvalidKeywords:
Card_Tree_Meadow_02.mat:45  - _LEAFFLATCOLOURSWITCH_ON       (explicitly OFF)
Card_Tree_Meadow_02.mat:83  - _LeafFlatColourSwitch: 1        (authoring float ON)
Card_Tree_Meadow_02.mat:86  - _Leaf_Flat_Color: 1
Card_Tree_Meadow_02.mat:94  - _LeafBaseColour: {r: 0.26274526, g: 0.4056604, b: 0, a: 0}
treemeadow_02.vmat:21      g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"
treemeadow_02.vmat:22      TextureColor "imported/.../textures/lod_cards/treemeadow_02.tga"

Tree_Mat_03.mat:186   - _LeafFlatColourSwitch: 0
Tree_Mat_03.mat:193   - _Leaf_Flat_Color: 0
Tree_Mat_03.mat:293   - _Leaf_Base_Color: {r: 1, g: 1, b: 1, a: 0}
tree_mat_03.vmat:22   g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"
```

The former dark tint `[0.262745 0.405660 0.000000 1.000000]` (verbatim `_LeafBaseColour`) is gone from the live generated artifact; it is not re-added. `sm_env_tree_meadow_02_lod0.vmdl:140-142` still remaps `lambert2059.vmat` to `materials/plants/tree_mat_03.vmat`, whose tint is white and whose albedo GUID matches the Unity source.

## Compile gate (allowed by the timebox)

Command (from the project root):
```
DOTNET_PROCESSOR_COUNT=1 dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj \
  -c Release --no-restore --no-incremental -p:UseSharedCompilation=false \
  "-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2"
```
Output (tail):
```
harness -> ...\harness\bin\Release\net10.0\harness.dll
Build succeeded.
    0 Warning(s)
    0 Error(s)
Time Elapsed 00:00:04.30
```
The gate proves the current tree compiles; with no code edit there is no new path to exercise. Format check: `Editor/Core/UnityMaterial.cs` 33700 bytes, BOM False, LF 573, CRLF 0.

## Files touched

- Created this note only. No repository source file, generated asset, status.md, task.md or task 35 file was written. Scratch probes live under `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/` and are not deliverables.

## Open

Final in-editor look check is the Director's (1A/2A/3A consequence). The known flat-versus-textured appearance difference and the M2 vertex-colour limitation are reported, not silently mapped; task 35 owns any shader remedy. M1 is closed as "already fixed by task 32 at ff5182b"; no keyword gate was added.
