# Task 33 review fixes (worker sa-1-0213387e, 2026-11-27 06:30 scoped round)

Source of the pinned edit: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task33-fix.md` (Master-authored 06:30). Read first, read-only, together with the task folder's `status.md` and `task.md` (critic verdict 06:20, 1 Medium + 1 Low). Only `Editor/Core/UnityImport.cs` was edited; the block body (lowerOnlySlots, textureVmats, foreach, `InheritLowerLodSlots()` call) is byte-identical. No `task_journal/01`, `02`, `03` edit; no `### Work Review` edit; no `status.md` rewrite.

## 1. Master dispositions (verbatim from task33-fix.md)

> Finding 1 [Medium] - ACCEPT THE OBSERVATION, REJECT THE SUGGESTED REMEDY, recorded as a dated PARENT DECISION.
> The critic is right that `convertedMaterials.Values.Any( m => m.Pipeline == UnityPipeline.Urp )` is a PROJECT-WIDE test that does not bind to the material whose vmat the fallback actually matches. Parent verified from primary source: `Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Materials/Plants/Mat_Lillies_01.mat:37` and `.../Materials/NoWind_Mat_01.mat` both use shader guid `0730dae39bc73f34796280af9875ce14` with `ShaderName: null` in export-report-synty-forest-2.json's MaterialConversions, i.e. Unknown-pipeline Shader Graph materials; that guid appears in NO Editor/Core URP/HDRP guid table. The project-wide `Any(Urp)` check therefore gives a false sense of gating.
> The critic's proposed fix (require the matched vmat's own material to be `Pipeline == Urp`) would DISABLE the fix for the very reported asset, because Mat_Lillies_01 is Unknown. REJECTED: it substitutes a dead code path for a real bug fix.
> MASTER DECISION 2026-11-27 06:30 (revises answer A4 in task 33's Clarification Q&A): A4's "widening to Unknown-pipeline Shader Graph materials requires a Director decision" targeted SYNTHESIZED LOD1 UV-subregion / card-material mappings that are NOT recoverable from Unity. This fallback recovers Unity's OWN FBX diffuse link (the card's LillyPads_Medows_01.tga and the already-generated lillypads_medows_01.vmat); it is SOURCE-RECOVERED data, not a NEW MAPPING and not a pipeline conversion rule. It corrects an existing material-table inheritance bug, so no `Pipeline == Urp` gate applies - the existing `options.Materials && options.Vmat` scope is the gate. Required work item 4's "gate any new rule on Pipeline == Urp" does not bind because this is not a new rule, it is a correction to existing behaviour. No Director decision is owed. FLAG THIS in the delivery and in session-latest.md.
> IMPLEMENTATION: delete the misleading project-wide condition and replace the comment with the pinned text below.

> Finding 2 [Low] - ACCEPTED, no code change. Keep DONE? NO! until the Director re-imports and supplies the visual check. The closing Open: check line must name the Director's re-import plus the in-editor look check on LOD1; no deliverable may claim the generated artifact shows the fix. Record this in task_journal/04-review-fixes.md.

## 2. Exact edit (ONE hunk, `Editor/Core/UnityImport.cs`, lines 467-475)

OLD:

```csharp
					// A billboard far LOD carries its own FBX material and diffuse texture (the lily
					// card's LillyPads_Medows_01.tga), while the consolidated VMDL has one global
					// material table. When no converted Unity material resolved for a slot declared
					// only by a lower LOD, inheriting the LOD0 slot paints the card with LOD0's whole
					// atlas. Recover the card's own texture vmat from the FBX diffuse link before the
					// inheritance runs. This is source-recovered data, not a new UV/material mapping;
					// keep it in URP projects that actually converted a URP material.
					if ( options.Materials && options.Vmat && convertedMaterials.Values.Any( m => m.Pipeline == UnityPipeline.Urp ) )
```

NEW:

```csharp
					// A billboard far LOD carries its own FBX material and diffuse texture (the lily
					// card's LillyPads_Medows_01.tga), while the consolidated VMDL has one global
					// material table. When no converted Unity material resolved for a slot declared
					// only by a lower LOD, inheriting the LOD0 slot paints the card with LOD0's whole
					// atlas. Recover the card's own texture vmat from the FBX diffuse link before the
					// inheritance runs. This is SOURCE-RECOVERED data from Unity's own FBX diffuse
					// link, not a NEW MAPPING and not a pipeline conversion rule, so no Pipeline ==
					// Urp gate applies; the existing options.Materials/options.Vmat scope is the gate.
					// Master decision 2026-11-27 06:30 revises answer A4: that guard targeted
					// synthesized LOD1 UV-subregion or card-material mappings, not recovered ones.
					if ( options.Materials && options.Vmat )
```

`git diff -- Editor/Core/UnityImport.cs` is exactly this hunk: 3 removed lines (2 comment lines + the `if` condition) replaced by 6 lines (5 comment lines + the `if` condition). Nothing after the opening brace of the block changed. File remains BOM-less pure LF: first bytes `75 73 69` (`usi`), 0 CRLF, 1189 LF.

No `Pipeline == Urp` gate applies because this is a correction to existing material-table inheritance using Unity's own FBX diffuse link — source-recovered data, not a NEW MAPPING; no developer-tweakable property was added and nothing new was enabled by default. The rejected remedy (require the matched vmat's own material to be Urp) would have disabled the fix, since `Mat_Lillies_01.mat` / `NoWind_Mat_01.mat` are Unknown-pipeline Shader Graph materials.

## 3. Compile gate (allowed gate only; parent will re-run)

```
cd C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
DOTNET_PROCESSOR_COUNT=1 dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-restore --no-incremental -p:UseSharedCompilation=false "-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2"

harness -> C:\cseliot\1-Development\1-SBox\2-Projects\unityimporterplus_branch_2\Documentation\Unity-To-SBox-Automated\harness\bin\Release\net10.0\harness.dll
Build succeeded.
    0 Warning(s)
    0 Error(s)
Time Elapsed 00:00:04.06
```

Output also filed at `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task33-build-review-fix.txt`. EOL/BOM check printed `first3 757369 CRLF 0 LF 1189`. No importer CLI, no harness import, no byte-identity diff, no `verify_output.py`, no fresh report evidence, no `Assets/imported/` regeneration, no editor launch, no git add/commit/push, no new tooling.

## 4. Finding 2 — Open-line commitment

`DONE? NO!` stays (the Master owns `status.md`; it was not rewritten this turn). The eventual closing line in the task record must be an `Open:` check naming BOTH the Director's own re-import of the fixed code AND the in-editor look check on LOD1 confirming the whole-texture symptom is gone. No deliverable may claim the generated artifact or the Director's view already shows the fix. The critic's `### Work Review` section was not edited.

## 5. Honesty note

The generated `Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_lillies_03.vmdl` is still stale: parent re-grepped at 06:16 and it still remaps both `lambert2047.vmat` and `nature4.vmat` to `nowind_mat_01.vmat`. No import was run, per the Director's 2026-11-27 05:54 order, so the generated artifact does not show the fix. The fix is source-code only; the Director's re-import will exercise it. All visual testing is the Director's.
