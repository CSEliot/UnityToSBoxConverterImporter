# 17 - Why `env_cloudring_larger_02` gets the neutral material (2026-12-02)

Lane: Shader Import v1 Default, material-route investigation. Files owned: `Editor/Core/UnityImport.cs`,
`Editor/Core/UnityMaterial.cs`, `Editor/Core/UnityPrefabExport.cs`. **No code was changed.**

## Verdict

Root cause, one sentence: `Env_CloudRing_Larger_02.fbx` carries the embedded material slot `NatureSHD`,
no `.mat` in the Unity project is named `natureshd`, and **no prefab or scene references that FBX at all**,
so every remap source in `UnityImport` (material basename, semantic name, albedo texture, prefab GUID slot)
stays empty and the neutral `_iup_unassigned.vmat` is the only thing left to bind.

The sibling resolves because a *different FBX* (`SM_Env_Cloud_Ring_01.fbx`) is bound by a prefab whose
`m_Materials` names `Cloud_Mat_01.mat`. It is not the same model and not the same assignment input.

## Evidence on disk

Unity project: `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest`

- Both FBXs really do carry the same embedded slot name:
  `grep -ac NatureSHD` = 1 on both `Assets/Synty/PNB_Core/Models/Env_CloudRing_Larger_02.fbx`
  and `Assets/Synty/PNB_Core/Models/SM_Env_Cloud_Ring_01.fbx` (Kaydara FBX 7700, slot strings
  `NatureSHD`, `NatureBiomes`, `NatureBiomesTexture01Justin`).
- No material anywhere in the package normalises to that slot:
  `find Assets -iname "*natureshd*"` returns nothing; `Assets/Synty/PNB_Core/Materials/` holds
  `Cloud_Mat_01.mat`, `Fog_01.mat`, `Skybox_Mat_01.mat`, ... and no `NatureSHD.mat`.
- The sibling's binding is prefab data, not name matching:
  - `Assets/Synty/PNB_Core/Prefabs/SM_Env_Cloud_Ring_01.prefab:42`
    `m_Mesh: {fileID: 126315953321181073, guid: 65b3037c0d89ade49a643720e46ea2f1, type: 3}`
    and `65b3037c...` is the `guid` in `SM_Env_Cloud_Ring_01.fbx.meta`;
  - `:60-61` `m_Materials: - {fileID: 2100000, guid: c54fa0c50b2bfa540ac72fb4761c4c09, type: 2}`,
    which is `Cloud_Mat_01.mat.meta`.
  - `SM_Env_Cloud_Ring_02.prefab:42` binds `eedcc2bf...` = `SM_Env_Cloud_Ring_02.fbx.meta`, `:61` the
    same `c54fa0c5...` material. So both `sm_env_cloud_ring_0*` models inherit Cloud_Mat_01 from a prefab.
- The failing FBX has no prefab and no scene owner:
  `Env_CloudRing_Larger_02.fbx.meta` `guid: 336f7fb4be5ef5d458d1f403b3595756`;
  `grep -rl 336f7fb4be5ef5d458d1f403b3595756 Assets --include=*.prefab --include=*.unity` -> no output,
  and over all non-`.meta` files -> no output. It is unreferenced content in the package.
- Output side agrees: `Assets/imported/synty/pnb_core/models/sm_env_cloud_ring_01.vmdl:42-43`
  `from = "natureshd.vmat"` -> `to = "imported/synty/pnb_core/materials/cloud_mat_01.vmat"`, while
  `env_cloudring_larger_02.vmdl:42-43` -> `.../env_cloudring_larger_02_iup_unassigned.vmat`.
- The orphan model is not consumed by anything downstream:
  `grep -rl env_cloudring_larger_02 Assets/imported --include=*.prefab --include=*.scene --include=*.vmat`
  matches nothing; the only hits are the `.vmdl`/`.vmdl_c`/`_iup_unassigned.vmat_c` trio itself.

## Code path that produces it (`Editor/Core/UnityImport.cs`)

Every remap key is a lowercased FBX slot name + `.vmat`, and every value comes from Unity data:

- `:919` `MaterialFor(material)` - GUID -> generated `.vmat`, the only value source.
- `:922-924` material file basename -> slot (would need `natureshd.mat`).
- `:925-930` `prefabMaterials` semantic match (needs the FBX to be reachable from a prefab).
- `:931-943` slot -> FBX albedo filename -> unique prefab material.
- `:944-948` `info.PrefabSlotMaterials` slot -> GUID (the path that saves `sm_env_cloud_ring_01`).
- `:959-964` remaps pruned to slots the FBX actually declares.
- `:1073` `missingSlots` = rendered slots with no remap -> `NatureSHD` for this asset.
- `:1110-1121` neutral `.vmat` written and every missing slot pointed at it; `:1112` is the
  `generatedFiles.Add(asset.Path, "unassigned", ".vmat")` in the brief.
- `:1147-1149` reports it as `unassigned-material`, which is why the 3A report has 17 of them.

So the neutral fallback is behaving as designed: it reports a genuine absence of author data, not a
resolver failure. The 17 `unassigned-material` issues are the same class (`lambert2`, `Collision`,
`pasted__lambert1999`, `CastleSHD297`, `Nature25`), all slots with no matching `.mat` name and no
prefab binding.

## Falsifier (what would have convicted the code instead)

If a `.mat` existed whose normalised basename equalled `natureshd` (`UnityModel.Normalize`), or if any
prefab/scene bound this FBX's `guid 336f7fb4...`, and the output `.vmdl` still pointed at
`_iup_unassigned.vmat`, then `:922-924` / `:944-948` would be dropping a real binding and the fix
belongs there. Neither input exists, so that test cannot fire on this tree. A second, secondary
falsifier: if `sm_env_cloud_ring_01.vmdl` had reached `cloud_mat_01.vmat` through slot-name matching
rather than `PrefabSlotMaterials`, the two models would differ in inputs, not in binding - it does not;
it arrives via the prefab GUID.

## Correction to the Task 47 record

`tasks/47 .../task_journal/05-fog-sky.md:112-116` says the neutral material is "an opaque grey
default-colour material" standing in for a resolved sibling and implies a visible consequence. The
material substitution is real, but the model is orphaned output: nothing in `Assets/imported`
instances `env_cloudring_larger_02.vmdl`, so it cannot be the grey ring the visual pass saw. The ring
that *is* instanced is `sm_env_cloud_ring_0*`, and that one carries `cloud_mat_01.vmat` with the
`generic_particlesunlit_sg` opacity chain described at `:99-111` - i.e. the fog-ring rendering symptom
belongs to the transparency seam, not to this material route. Not edited here (task 47 folder is
outside this lane); recorded for the Task 47 owner.

## Why no fix

Making `NatureSHD` resolve to `Cloud_Mat_01.vmat` would be inventing an author mapping from mesh
semantics ("cloudring" -> "cloud material"), which the same package disproves for
`SM_Env_Water_Plane_02` (`lambert2`) and `SM_Prop_StoneWall_01` (`Nature25`). Masking the neutral
fallback for an unused FBX is the worse outcome per the brief. If the orphan should be quieter in the
report, that is a report-classification change (suppress `unassigned-material` for models no prefab or
scene references), which is a separate decision, not this lane's fix.

## Gates run (this tree, HEAD e2eb2e7)

```
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental \
  -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
  -> Build succeeded. 0 Warning(s) 0 Error(s)

git diff --check HEAD -- Editor/Core/UnityImport.cs Editor/Core/UnityMaterial.cs Editor/Core/UnityPrefabExport.cs
  -> exit 0 (only LF/CRLF advisory lines from git)
```

No scratch import was run: the diagnosis is entirely on-disk data (Unity prefabs + FBX metadata +
the already-landed 3A report), and with no edit there is no before/after to measure. Baseline 17
`unassigned-material` is unchanged and this note does not move it.
