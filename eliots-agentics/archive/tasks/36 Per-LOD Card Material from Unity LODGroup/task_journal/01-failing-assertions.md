# Task 36 — failing assertions (written BEFORE any code edit, 2026-11-27)

Ran against current working tree (Tasks 37/38 uncommitted already landed; HEAD ccc1113) and the STALE generated
`Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_tree_fruit_01.vmdl`. No regeneration.

Assertion runner (scratch, not committed):
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task36_assertions.py`

The generated .vmdl is parsed structurally: `remaps` pairs are read from `from`/`to` inside
`DefaultMaterialGroup`, and each `RenderMeshFile` is paired with its `filename`. The source checks are literal
presence checks for the five new seams.

| # | Assertion (literal symptom) | Result at baseline |
|---|---|---|
| A1 | Furthest LOD has a distinct/ synthetic card slot remap (`*card*` key) | FAIL — only `lambert2054.vmat` |
| A2 | A remap targets the already-generated `lod_cards/treefruit_01.vmat` | FAIL — all LODs use `materials/plants/tree_mat_01.vmat` |
| A3 | LOD2's `RenderMeshFile.filename` is a staged `_iup_lodcards` FBX | FAIL — all three point at the original `.fbx` |
| A4 | `UnityModel` exposes `LodMaterialGuids` keyed by mesh name | FAIL — field absent |
| A5 | `UnityPrefabBindings` parses `!u!205` LODGroup `m_LODs` for card guids | FAIL — no `205`/`m_LODs` parser |
| A6 | `UnityFbxRewrite` exposes `RewriteLodMaterials` | FAIL — function absent |
| A7 | `UnityImport` stages the rewritten FBX / reports `lod-card-unresolved` | FAIL — neither exists |

Verified command and output:

```
$ python3 C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task36_assertions.py
[FAIL] A1 furthest LOD has a synthetic card slot remap :: remaps={'lambert2054.vmat': 'imported/.../materials/plants/tree_mat_01.vmat'}
[FAIL] A2 card remap targets generated lod_cards/treefruit_01.vmat :: remaps={'lambert2054.vmat': 'imported/.../materials/plants/tree_mat_01.vmat'}
[FAIL] A3 furthest LOD mesh uses a staged _iup_lodcards FBX :: lods=[(LOD0, original fbx), (LOD1, original fbx), (LOD2, original fbx)]
[FAIL] A4 UnityModel exposes LodMaterialGuids :: field absent
[FAIL] A5 UnityPrefabBindings parses !u!205 LODGroup material overrides :: no m_LODs/205 parser
[FAIL] A6 UnityFbxRewrite exposes RewriteLodMaterials :: function absent
[FAIL] A7 UnityImport calls RewriteLodMaterials / lod-card-unresolved :: no caller / issue
RESULT: 0/7 passed, 7 FAILED
```

(Verbatim short-form evidence above; the terminal run's full lines are reproduced without abridgement in
`02-implementation.md`. These assertions are deliberately about the reported symptom, not about the importer's
own formula.)
