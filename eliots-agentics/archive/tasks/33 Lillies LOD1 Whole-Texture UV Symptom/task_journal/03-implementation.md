# Task 33 implementation note (worker sa-1-0213387e)

Scope: diagnose and fix the reported "LOD1 shows the whole material texture" symptom under the Director's 2026-11-27 05:54 no-importer-CLI timebox order. Only `Editor/Core/UnityImport.cs` was changed; `Editor/Core/UnityModel.cs` is unchanged; `Editor/Core/UnityMaterial.cs` was not touched (task 32 owns it). No importer CLI run, no editor launch, no git operations, no `status.md` rewrite.

## 1. Winning mechanism: M2 (material pairing), decided by its named falsifier

### F1 (M1's falsifier) FAILED to confirm M1
Bounded pure-Python v7500 FBX node reader, written to scratch only (never committed):

```
C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/fbx_uv_probe.py
python3 fbx_uv_probe.py \
  "C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Models/SM_Env_Lillies_03.fbx" \
  "C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_lillies_03.fbx" \
  2>&1 | tee -a C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/lillies-uv-probe.txt
```

Both FBXes agree (source and generated), UV_LAYER0 `map1`, ByPolygonVertex / IndexToDirect:

| Node | Vertices | PVI count | U bounds | V bounds | Vertex extent (raw FBX units) | Shape |
|---|---|---|---|---|---|---|
| SM_Env_Lillies_03_LOD0 | 3096 | 3676 | 0.1452469975 – 0.3022151589 | 0.1452469975 – 0.3022151589 | X -96.75..57.41, Y -0.21..19.48, Z -234.65..168.28 | full 3-D mesh, atlas sub-rect |
| SM_Env_Lillies_03_LOD1 | 15 | 5 | 0.5283662081 – 1.0000002384 | 0.0000000000 – 0.4096003771 | X -140.46..64.82, **Y = 2.9281845093 constant**, Z -247.74..187.51 | flat quad billboard card, different atlas sub-region |

M1's falsifier required LOD1 UVs to span the FULL 0..1 atlas; they do not (U width 0.4716, V width 0.4096, both strictly inside 0..1). **M1 is falsified as stated.** LOD1 is a flat card with its own UV sub-region and its own source material, which is what M2 addresses.

### F2 (M2's falsifier) CONFIRMED M2
Decisive source-of-truth `Connections` OO triples from the same bounded reader:

```
('OO', 2437016368672 -> 2435654222256)  Geometry:... -> Model:SM_Env_Lillies_03_LOD1
('OO', 2436060821952 -> 2435654222256)  Material:lambert2047 -> Model:SM_Env_Lillies_03_LOD1
('OO', 2437016348512 -> 2435654210656)  Geometry:... -> Model:SM_Env_Lillies_03_LOD0
('OO', 2436060823552 -> 2435654210656)  Material:Nature4 -> Model:SM_Env_Lillies_03_LOD0
```

Material IDs offset evidence: `lambert2047` at byte 183632; `Nature4` (capital N, hence the low-case `d.find(b'nature4') == -1`) at byte 184612. FBX diffuse links: `file3535` → `LillyPads_Medows_01.tga` (card texture), `file3538` → `PolygonNatureBiomes_Texture_01_Justin.psd` (whole atlas).

Unity source prefab `.../PNB_Meadow_Forest/Prefabs/SM_Env_Lillies_03.prefab`:
- LOD1 line 15 `m_Name: SM_Env_Lillies_03_LOD1`, line 64 material guid `65322ae7dd8b2a74894863032237d6eb` = `Materials/Plants/Mat_Lillies_01.mat`, whose `_MainTex`/m_Texture guid `3acd5aa6ade7fcf4b959c96ad20203ad` resolves to `Textures/Plants/LillyPads_Medows_01.tga`.
- LOD0 line 98 `m_Name: SM_Env_Lillies_03_LOD0`, line 147 material guid `cf5d83e5457e78f4991c93e26f06da1f` = `Materials/NoWind_Mat_01.mat`, whose texture guid `aee5584f2e9e3244c86e5b57a887ca0e` resolves to `Textures/PolygonNatureBiomes_Meadow_Texture_01.png` (the whole atlas).
- LODGroup block line 204 has `m_LastLODIsBillboard: 0`.

Generated `models/sm_env_lillies_03.vmdl` lines 80-94 currently:
```
from = "lambert2047.vmat"  -> imported/.../materials/nowind_mat_01.vmat
from = "nature4.vmat"      -> imported/.../materials/nowind_mat_01.vmat
```
`materials/nowind_mat_01.vmat:22` TextureColor = `.../textures/polygonnaturebiomes_meadow_texture_01.png`; `materials/plants/lillypads_medows_01.vmat:22` TextureColor = `.../textures/plants/lillypads_medows_01.tga`.

Because the source LOD1 material names a **different texture** from the generated TextureColor, M2's falsifier ("if they name the same atlas, M2 is falsified") does not fire: **M2 is confirmed**. M3 is not the cause of the wrong texture content (the card geometry is faithfully a flat quad); the observation-distance question was explicitly deferred by Master A2.

### Root cause (static read)
`Editor/Core/UnityImport.cs:423-465`, `InheritLowerLodSlots()`. Step 1 (lines 440-446) takes the same slot index on the family's LOD0 mesh as the peer: LOD1's only slot `lambert2047` (index 0) inherits LOD0's slot `nature4` (index 0), so `remaps["lambert2047.vmat"] = remaps["nature4.vmat"] = nowind_mat_01.vmat`. The comment at lines 415-419 asserts a coarser LOD "approximates that mesh, not a different part of the model", which is false for a billboard card with its own FBX diffuse link. `Mat_Lillies_01.mat` has no converted `.vmat` at its own path, so the earlier albedo-candidate loop (lines 381-393) could not resolve the slot and left it for inheritance. `UnityFileId.Hash("Type:Mesh->SM_Env_Lillies_03_LOD{0,1}0")` re-derives to 5395730878375840525 / 2245271229655628398, not the prefab mesh IDs -7810310532223011017 / -1606034433379445639, and the `.fbx.meta` has no recycle-name map, so per-mesh prefab binding did not supply that assignment either.

## 2. Exact diff made (one hunk, `Editor/Core/UnityImport.cs`, before `InheritLowerLodSlots();`)

Inserted after the existing `InheritLowerLodSlots` local function and before its call:

```csharp
// A billboard far LOD carries its own FBX material and diffuse texture (the lily
// card's LillyPads_Medows_01.tga), while the consolidated VMDL has one global
// material table. When no converted Unity material resolved for a slot declared
// only by a lower LOD, inheriting the LOD0 slot paints the card with LOD0's whole
// atlas. Recover the card's own texture vmat from the FBX diffuse link before the
// inheritance runs. This is source-recovered data, not a new UV/material mapping;
// keep it in URP projects that actually converted a URP material.
if ( options.Materials && options.Vmat && convertedMaterials.Values.Any( m => m.Pipeline == UnityPipeline.Urp ) )
{
    var lowerOnlySlots = info.RendererSlots.Values
        .Where( b => (UnityLod.Level( b.Mesh ) ?? 0) > 0 )
        .SelectMany( b => b.EffectiveSlots )
        .Where( s => !info.RendererSlots.Values.Any( b0 => (UnityLod.Level( b0.Mesh ) ?? 0) == 0 && b0.EffectiveSlots.Contains( s, StringComparer.OrdinalIgnoreCase ) ) )
        .ToHashSet( StringComparer.OrdinalIgnoreCase );
    var textureVmats = outputs.Where( p => p.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase ) )
        .GroupBy( p => Path.GetFileNameWithoutExtension( p ), StringComparer.OrdinalIgnoreCase )
        .Where( g => g.Count() == 1 )
        .ToDictionary( g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase );
    foreach ( var (slot, albedoFile) in info.MaterialAlbedoFiles )
    {
        if ( !lowerOnlySlots.Contains( slot ) ) continue;
        var slotKey = slot.ToLowerInvariant() + ".vmat";
        if ( remaps.ContainsKey( slotKey ) ) continue;
        if ( textureVmats.TryGetValue( Path.GetFileNameWithoutExtension( albedoFile ), out var textureVmat ) )
            remaps[slotKey] = DocumentPath( prefix + textureVmat );
    }
}
```

Effect: for a slot declared only by a lower LOD, whose FBX diffuse link names a uniquely generated `.vmat`, use that vmat instead of the LOD0 slot's material. Slots already remapped by prefab/semantic/albedo inference keep their existing target; ambiguous basenames (duplicate vmat filenames) are skipped. File remained BOM-less LF (parent verified 0 CRLF / 1186 LF, one hunk; no Dummy/TODO/STUB markers).

This is **source-recovered data** — the card's own FBX `DiffuseColor` link (`LillyPads_Medows_01.tga`) and the generated vmat named after that texture. It is **not a NEW MAPPING**; no new UV-subregion/card-material mapping was introduced and nothing new was enabled by default. The `Pipeline == Urp` guard is present via `convertedMaterials.Values.Any( m => m.Pipeline == UnityPipeline.Urp )`; no widening to Unknown-pipeline Shader Graph materials.

## 3. POSITIVE assertion (source value beside generated value)

Static on-disk reads, no import:

```
SOURCE  LOD1 FBX diffuse link (offset 185753): LillyPads_Medows_01.tga
SOURCE  generated materials/plants/lillypads_medows_01.vmat:22
        TextureColor "imported/synty/polygonnaturebiomes/pnb_meadow_forest/textures/plants/lillypads_medows_01.tga"
GENERATED models/sm_env_lillies_03.vmdl:84-85 (current artifact, pre-fix HEAD code)
        from = "lambert2047.vmat" -> imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/nowind_mat_01.vmat
GENERATED materials/nowind_mat_01.vmat:22
        TextureColor "imported/synty/polygonnaturebiomes/pnb_meadow_forest/textures/polygonnaturebiomes_meadow_texture_01.png"  (whole atlas)
EXPECTED after the fixed code runs on a fresh import:
        from = "lambert2047.vmat" -> imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/plants/lillypads_medows_01.vmat
        (nature4.vmat keeps nowind_mat_01.vmat; LOD0 remains correct)
```

Reproduce the source/generated pair statically:
```
grep -n -A2 'from = "lambert2047.vmat"' ".../models/sm_env_lillies_03.vmdl"
grep -n 'TextureColor' ".../materials/plants/lillypads_medows_01.vmat" ".../materials/nowind_mat_01.vmat"
python3 -c "import re; d=open('.../SM_Env_Lillies_03.fbx','rb').read(); print([(m.start(),m.group().decode()) for m in re.finditer(rb'[ -~]{5,}',d) if b'LillyPads' in m.group()][:3])"
```

**Honesty note:** the generated `Assets/imported/` lillies `.vmdl` **still** has both remaps pointing at `nowind_mat_01.vmat` (parent re-grepped at 06:16). No import was run, per the Director's 2026-11-27 05:54 order, so the generated artifact does **not** yet show the fix. The source fix is code-only; the Director's own re-import will exercise it. No claim is made that the symptom is already gone in the Director's view.

## 4. Compile gate (parent re-ran; output filed at scratch `task33-build.txt`)

```
cd C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
DOTNET_PROCESSOR_COUNT=1 dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-restore --no-incremental -p:UseSharedCompilation=false "-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2"

harness -> ...\Documentation\Unity-To-SBox-Automated\harness\bin\Release\net10.0\harness.dll
Build succeeded.
    0 Warning(s)
    0 Error(s)
Time Elapsed 00:00:04.38
```

## 5. Static check of the new URP gate — OPENS for SyntyForest

`Documentation/export-report-synty-forest-2.json:41989` records verbatim:
`"URP detected: 217 URP material(s), 28 URP Lit, 186 Shader Graph material(s), 12 URP component(s)."`
`UnityImport.cs:277-281` increments the same URP material census from `material.Pipeline == UnityPipeline.Urp` and feeds `convertedMaterials`; `Mat_Lillies_01.mat` and `NoWind_Mat_01.mat` both use shader guid `0730dae39bc73f34796280af9875ce14`, and both appear as converted materials (`.../Materials/Plants/Mat_Lillies_01.mat: Review the converted material...` at report line 32089 and `.../Materials/NoWind_Mat_01.mat: ...` at 32072). Therefore at least one converted `UnityPipeline.Urp` material exists and `convertedMaterials.Values.Any( m => m.Pipeline == UnityPipeline.Urp )` is **true** for SyntyForest — the fallback is reachable. Shader Graph materials remain Unknown by design and are not widened; the 217 URP materials alone open the gate.

## 6. Not run / not changed

No importer CLI, harness import, `building`/`city--1`/SyntyForest import, byte-identity diff, `verify_output.py`, fresh report evidence, or `Assets/imported/` regeneration (Director order 05:54). No editor launch, no git add/commit/push, no `status.md` rewrite, no new tooling, no `UnityMaterial.cs` or `UnityModel.cs` edit. `DONE?` remains the Master's call after review. Final visual sign-off is the Director's.
