# Task 47 - Windmill FBX node graph: no node transform explains the ~100x

2026-12-02 - Task Worker (subagent). Question: why does
`imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_bld_windmill_01.vmdl` render
~100x small in s&box while every other model is correct?

**Verdict: falsified.** Neither file contains a node transform that differs. Both FBX files have
identity local transforms, no `Lcl Scaling`, no `GeometricScaling`, no `PreRotation`, and identical
root unit settings. The ~100x is not in the node graph. Evidence below, then the one structural
difference that survives every other test, with the probe that would confirm or kill it.

## Parser

`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/fbx_nodes.py`
(original saved as `fbx_nodes.v1.py.bak`).

The shipped skeleton printed nothing for `P` / `Lcl Scaling` because of its loop guard, not its
property decoder: `walk()` was called with `off = 27` and its first statement was
`if off in seen or off <= 27 ...: return`, so it returned before reading the first record. The
first record *is* at offset 27. Property decoding was already correct (`S`/`R` = 4-byte length,
arrays = `n, enc, clen`); the v1 filter also never matched because no windmill or birch node has an
`Lcl Scaling` at all.

Reproduce (from the models directory):

```
env -u PYTHONPATH python3 <scratch>/fbx_nodes.py model  sm_bld_windmill_01.fbx sm_env_tree_birch_01.fbx
env -u PYTHONPATH python3 <scratch>/fbx_nodes.py lcl    sm_bld_windmill_01.fbx sm_env_tree_birch_01.fbx
env -u PYTHONPATH python3 <scratch>/fbx_nodes.py bbox   sm_bld_windmill_01.fbx sm_env_tree_birch_01.fbx sm_env_tree_birch_01_iup_iup_lodcards.fbx
env -u PYTHONPATH python3 <scratch>/fbx_nodes.py chain  sm_bld_windmill_01.fbx sm_bld_warpgate_01.fbx sm_env_rock_01.fbx
```

Modes: `dump` (tree to depth 2), `props` (every `Properties70` `P` record), `lcl` (transform props),
`model` (every `P` under each `Model`), `bbox` (zlib-decoded `Vertices` min/max per `Geometry`),
`chain` (top nodes, `Model`/`Geometry` objects, `Connections`).

## Root unit settings (identical, byte for byte in value)

| record | sm_bld_windmill_01 | sm_env_tree_birch_01 |
|---|---|---|
| FBX version | 7500 | 7500 |
| `UpAxis` / `UpAxisSign` | 1 / 1 (Y up) | 1 / 1 |
| `FrontAxis` / `CoordAxis` | 2 / 0 | 2 / 0 |
| `UnitScaleFactor` | 1 | 1 |
| `OriginalUnitScaleFactor` | 1 | 1 |

Same `TimeMode`, `TimeProtocol`, `CustomFrameRate -1`, identical `GlobalSettings` block. No
`P` record anywhere in either file carries a value of 0.01, 100 or 1e-2 outside the
`Definitions/PropertyTemplate` defaults.

## Transform chain above the geometry

`Model` = FBX mesh node. "no Lcl props" means the `Properties70` contains no `Lcl Translation`,
`Lcl Rotation` or `Lcl Scaling`, i.e. the node transform is identity.

### sm_bld_windmill_01.fbx - 2 Models, 2 Geoms

| Model node | type | parent | Lcl T/R/S | Pre/PostRotation | Geometric* | Pivots |
|---|---|---|---|---|---|---|
| `SM_Bld_Windmill_01` | Mesh | scene root (`C OO <tower> 0`) | none (identity) | none | none | none |
| `SM_Bld_Windmill_01_Blades_01` | Mesh | **`SM_Bld_Windmill_01`** | none (identity) | none | none | `RotationPivot` = `ScalingPivot` = (-0.00596564, 625.351, 253.059) |

### sm_env_tree_birch_01.fbx - 8 Models, 7 Geoms

| Model node | type | parent | Lcl T/R/S | Pre/PostRotation | Geometric* | Pivots |
|---|---|---|---|---|---|---|
| `SM_Env_Tree_Birch_01` | Null | scene root | none (identity) | none | none | none |
| `SM_Env_Tree_Birch_01_LOD0` … `_LOD3` (4) | Mesh | the Null | none (identity) | none | none | none |
| `SM_Env_Tree_Birch_01_Branches_LOD0` … `_LOD2` (3) | Mesh | the Null | none (identity) | none | none | none |

**Nodes with a non-unit `Lcl Scaling`: none in either file. Nodes with any `GeometricScaling`,
`GeometricTranslation`, `GeometricRotation`, `PreRotation`, `PostRotation`: none in either file.**
Both files declare `RotationActive 1`, `InheritType 1`, `ScalingMax (0,0,0)`, `DefaultAttributeIndex 0`.

The only transform-shaped difference in the whole graph is the windmill's blades node pivots at the
blade hub, and a pivot is a translation, not a scale.

## Geometry bounds (raw FBX units, zlib arrays decoded)

`Geometry` records in these files carry no name, so the rows are labelled by `Connections` order and
vertex count.

| file | Geometry | verts | x extent | y extent | z extent | y range |
|---|---|---|---|---|---|---|
| windmill | tower (root mesh) | 3857 | 573.87 | **1029.20** | 683.68 | -197.71 … 831.49 |
| windmill | blades | 1519 | 947.68 | 958.75 | 168.79 | 139.02 … 1097.77 |
| birch | `_LOD0` … cards (702/243/162) | 702+243+162 | 370.97 | **500.0** | 421.25 | 299.60 … 799.60 |
| birch | real tree LOD0 | 18574 | 471.64 | **1023.78** | 494.59 | -100.66 … 923.12 |
| birch | real tree LOD1 / LOD2 | 9466 / 4763 | 459.4 / 461.2 | 1021.0 / 1023.9 | 488.2 / 482.8 | -100.7 … 920.3 |
| birch | 20-vert billboard | 20 | 507.06 | 1056.37 | 523.35 | -106.8 … 949.6 |

Correction to journal 09's premise: the "birch 370.97 x 500.00 x 421.25 (2106 verts)" row is the
**LOD card** in the same file (702 verts; 2106 was the float count), not the tree the scene renders.
The birch's real tree geometry is 1023.78 tall. So the windmill's tower (1029.20) is within 0.5 % of
the birch tree's height, not twice it, and **both files measure the same to within unit noise**.

Both vmdls apply `import_scale 0.01` + `ModelModifier_ScaleAndMirror 39.37`:

- windmill expected height = 1029.198 x 0.01 x 39.37 = **405.2 in = 10.29 m**
- birch tree expected height = 1023.781 x 0.01 x 39.37 = **403.1 in = 10.24 m**
- observed windmill (scale 1, journal 08) about 1/100 of a tree ≈ 4 in ≈ 0.10 m
- 1029.198 x 0.01²  x 39.37 = **4.052 in = 0.103 m** — exactly 100x smaller than 10.29 m

The symptom is a factor of exactly 100, i.e. `import_scale` applied twice, not a geometry difference.

## Candidates tested and killed

| candidate | test | result |
|---|---|---|
| non-unit `Lcl Scaling` / `GeometricScaling` / `PreRotation` on any node | full `Properties70` scan of both files (`lcl`, `model`) | none exists in either file |
| unit mismatch | `UnitScaleFactor`, `OriginalUnitScaleFactor`, axis fields | identical (1, 1, Y-up) |
| source geometry too small | per-`Geometry` vertex bounds | windmill 1029.20 vs birch 1023.78 tall — same |
| pivots on the blades node | `sm_env_rock_01.fbx`, which renders correctly | rock also carries `RotationPivot`/`ScalingPivot`; pivots are not discriminating (and are translations) |
| "unnamed `RenderMeshFile` = whole FBX" | scanned all 806 `RenderMeshFile` blocks in `Assets/imported` | 616 unnamed vs 190 named; unnamed is the norm and rocks/grass/cliffs are unnamed and correct |
| LOD cards missing from the windmill | windmill FBX has 2 geoms, no LOD suffix | cards are a birch/tree construct, not required |

## The one difference that survives: multi-mesh import through a single unnamed RenderMeshFile

Every FBX node graph is identity, so the surviving variable is *how many meshes one `RenderMeshFile`
pulls in*. Scanning every `.vmdl` under `Assets/imported` for blocks with more than one entry in
`import_filter.exception_list` (i.e. one unnamed `RenderMeshFile` importing several meshes):

| vmdl | fbx | meshes imported by one unnamed RenderMeshFile |
|---|---|---|
| `sm_bld_windmill_01.vmdl` | sm_bld_windmill_01.fbx | 2 (`SM_Bld_Windmill_01`, `..._Blades_01`) |
| `sm_bld_windmill_02.vmdl` | sm_bld_windmill_02.fbx | 2 (`SM_Bld_Windmill_02`, `..._Blades_01`) |
| `sm_bld_warpgate_01.vmdl` | sm_bld_warpgate_01.fbx | 3 (`SM_Bld_Warpgate_01`, `..._InnerRing_01`, `..._OuterRing_01`) |

Those are the **only three** such assets in the entire imported tree. The birch escapes it because its
vmdl imports the LOD-card FBX with four **named** `RenderMeshFile` blocks
(`name = "SM_Env_Tree_Birch_01_LOD0"` … `_LOD3`), one mesh each; the rock has a single mesh node
directly under the root. Structure matches: in the windmill (and warpgate) the sub-meshes are
`Model` children of the root `Model`, so s&box builds a parent/bone chain over the meshes; the
single-mesh assets and the named tree entries do not.

Mechanism consistent with the measurement: for a multi-mesh import the imported scale is applied both
to the model root and to the per-mesh node, squaring `0.01` to `1e-4` — precisely the 100x, and
precisely why `scale 100` on the spawn restores the right size.

**Named observations that would confirm or kill it:**

1. `sm_bld_warpgate_01` (same shape, 3 meshes) should also render ~100x small. If warpgate renders
   at the correct size, this hypothesis is dead and the per-asset difference is somewhere else.
2. Split `sm_bld_windmill_01.vmdl` into two named `RenderMeshFile` blocks
   (`name = "SM_Bld_Windmill_01"` and `name = "SM_Bld_Windmill_01_Blades_01"`, both
   `import_scale 0.01`, keeping the filter exception lists per block) and recompile. If the windmill
   then renders tree-height at scale 1, confirmed.

Both need the editor; nothing here was launched, imported or edited (code, scene or assets), per the
task constraint.

## Files

- Parser: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/fbx_nodes.py`
  (v1 backup `fbx_nodes.v1.py.bak`), scanner
  `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/vmdl_scan.py`.
- Tree skeletons dumped to `<scratch>/sm_bld_windmill_01.fbx.skel` and
  `<scratch>/sm_env_tree_birch_01.fbx.skel`.
