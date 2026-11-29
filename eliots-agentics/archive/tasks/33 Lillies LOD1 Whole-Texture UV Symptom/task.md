## Task

### Description
Diagnose and fix the reported symptom that the second LOD of sm_env_lillies_03 shows the whole material texture, as if the UVs are bugged. The Director clarified that LOD1 is NOT a missing model: the .vmdl contains both LOD0 and LOD1 mesh nodes. This is a reported-symptom task: finished when the LOD no longer shows the whole texture in the Director's view.

### Reported symptom (verbatim, Director 2026-11-27 03:5x and 05:19 chat)
"sm_env_lillies_03.vmdl's LOD 1 is missing the model it seems, and all i see is the texture flat facing up."
"Sorry, my clarification: The second lod is just the whole material texture straight up, as if the UVs are bugged."

### Failing assertions (one explicit pass/fail check per line; each MUST be run and confirmed FAILING on current output before any fix)
1. ASSERT the LOD1 material does NOT reference the whole atlas texture. Parent-run 2026-11-27 05:19 result: generated models/sm_env_lillies_03.vmdl DefaultMaterialGroup remaps lambert2047.vmat and nature4.vmat to materials/nowind_mat_01.vmat, whose TextureColor is "imported/synty/polygonnaturebiomes/pnb_meadow_forest/textures/polygonnaturebiomes_meadow_texture_01.png" (the whole atlas) - FAILS.
2. ASSERT LOD1 and LOD0 mesh UV extents are NOT both the full 0..1 atlas. NOT YET RUN - OPEN. Falsifier below.
3. ASSERT the two LODs are not forced onto one material that only suits LOD0. Parent-run result: both remaps point to the same nowind_mat_01.vmat - FAILS.
4. ASSERT a fresh same-HEAD import produces a LOD1 whose material/UV pairing selects a sub-region, with the source UV bounds printed beside the generated values. NOT YET RUN - OPEN.

### Candidate mechanisms (each has a named falsifier)
- M1 (primary): the LOD1 mesh's UVs in the FBX cover the full 0..1 atlas (a billboard/card), while Unity's Foliage graph or a separate card material selects a sub-region via UV1, vertex colour or a different material. s&box applies one material and standard UV0 to both LODs, so LOD1 shows the whole texture. FALSIFIER: with headless Blender (blender --background --python <scratch script> -- <fbx>) extract the UV bounding box of SM_Env_Lillies_03_LOD0 and SM_Env_Lillies_03_LOD1 nodes from Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_lillies_03.fbx and from the Unity source FBX; if LOD1 UVs span the full atlas while LOD0's are a sub-rect, M1 is confirmed. Do NOT commit the probe script.
- M2: material dependency inference picked the wrong .mat (the atlas-carrying nowind material) for this FBX, i.e. the same class of bug as the 12 ambiguous-material grass entries. FALSIFIER: resolve the FBX's embedded material names lambert2047.vmat / nature4.vmat to Unity .mat assets via the report and the .fbx.meta, then compare their `_Leaf_Texture` guid to the generated TextureColor. If they name the same atlas, M2 is falsified.
- M3: the generated LODGroup `switch_threshold` 50.0 makes the editor display LOD1 at close range and the flat card is a legitimate LOD billboard whose orientation the Unity graph supplies. FALSIFIER: check the Unity LODGroup's screenRelativeHeight values in the source prefab and the viewing distance at which the Director saw it; if the source LOD1 is a full 3D mesh, not a billboard, M3 is falsified.

### Required work
1. Re-read status.md and task.md at the start of your turn; write your plan to task_journal/02-plan.md before editing code.
2. Run and record every failing assertion; the headless Blender UV probe goes in scratch only, no committed tooling.
3. Establish the winning mechanism with its named falsifier BEFORE choosing a fix. Do not assume a "missing model" (the Director withdrew that reading) and do not fabricate UV values.
4. Fix only the confirmed mechanism; gate any new rule on Pipeline == Urp; expose any NEW MAPPING as a developer-tweakable property.
5. GATES UNDER THE DIRECTOR'S 2026-11-27 05:54 TIMEBOX: no importer CLI testing. Keep only the 3-second dotnet build compile gate (0W/0E), static source reads/greps, and one POSITIVE assertion printing the source UV bounds or material guid beside the generated value from existing on-disk artifacts. Do NOT run harness import runs, byte-identity diffs, verify_output.py, fresh SyntyForest imports, or regenerate Assets/imported. All testing is the Director's; acceptance evidence is static on-disk proof, not a new import round.
6. No new checker/harness, no editor launch, no push, no staging of Director-side files.

### Work Review

2026-11-27 06:20 - Verdict: changes required

1. [Medium] Editor/Core/UnityImport.cs:472 - the new rule's gate `convertedMaterials.Values.Any( m => m.Pipeline == UnityPipeline.Urp )` is a project-wide "any URP material" test, not a test of the material that actually produced the matched `textureVmat`. The existing report records 28 URP Lit materials (Documentation/export-report-synty-forest-2.json:41989), so the block turns ON for every FBX in this import; the card's own `Mat_Lillies_01.mat` has `ShaderName: null` (report:31268-31272), i.e. an Unknown-pipeline Shader Graph material, and the fallback resolves its generated vmat by default. That widens the rule to Unknown-pipeline Shader Graph output with no developer-tweakable opt-out, contrary to Required work item 4 (task.md:25) and Master answer A4 (task.md:40). Concrete fix: select the converted material whose generated path equals `textureVmat` and require that material's `Pipeline == UnityPipeline.Urp` (or add a developer property, OFF by default, before using an Unknown-pipeline material's vmat).
2. [Low] No visual evidence and no generated-artifact proof of the fix: generated `Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_lillies_03.vmdl:84-89` still remaps `lambert2047.vmat` and `nature4.vmat` to `nowind_mat_01.vmat`; no import ran under the Director's 05:54 order (task.md:51-52). `lillies-uv-probe.txt` does establish the source pairing (LOD1 is a 15-vert flat card, U 0.5284-1.0000 / V 0.0000-0.4096, constant Y; LOD0 is a 3096-vert sub-rect 0.1452-0.3022; FBX OP links bind `lambert2047` to `LillyPads_Medows_01.tga`), and `task33-build.txt` shows 0 Warning(s)/0 Error(s), but neither is a rendered result. Concrete fix: keep `DONE? NO!`; do not claim the generated artifact or the Director's view shows the fix until the Director re-imports and supplies the visual check.

Critic ID: not supplied by dispatch (Review Critic, task 33). Reviewed `task_journal/03-implementation.md` with content (12116 bytes) at check time.

Tree: Editor/Core/UnityImport.cs 732d2ea0520e31ea73f6fe5ea3f427e17c21ea56
  git hash-object --path="Editor/Core/UnityImport.cs" "Editor/Core/UnityImport.cs"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/status.md 34b54cee81c5662fccad09e6168d5d795e5fd89d
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/status.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/status.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task.md 12f96c73015183d59545dfa1c10e149afcb94918
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/01-failing-assertions.md b26df2bd0d47c59e92840fc6fb32b3fa837cbc14
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/01-failing-assertions.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/01-failing-assertions.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/02-plan.md 0d02ff7192897798aea981dd95e0d658440e2ea8
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/02-plan.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/02-plan.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/03-implementation.md 81aca9c3d533b72b7d2559a882625e6a459fb766
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/03-implementation.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/03-implementation.md"

#### Re-check 2026-11-27 06:28
2026-11-27 06:28 - Verdict: no further changes (scoped re-check only; `DONE? NO!` stays until the Director re-imports and supplies the in-editor LOD1 look check)

- Fix 1 (Medium): landed as pinned - `Editor/Core/UnityImport.cs:475` is now `if ( options.Materials && options.Vmat )`; the project-wide `convertedMaterials.Values.Any( m => m.Pipeline == UnityPipeline.Urp )` condition is gone, the comment documents SOURCE-RECOVERED FBX diffuse data and cites Master decision 2026-11-27 06:30. Disposition follows the dated parent decision; not re-litigated.
- Fix 2 (Low): landed in `task_journal/04-review-fixes.md:65-71` - `DONE? NO!` kept, closing `Open:` line must name the Director's re-import plus the in-editor LOD1 look check, and the stale-generated-artifact honesty note is present. No deliverable claims the artifact shows the fix.
- Regression check: none found. `git diff -- Editor/Core/UnityImport.cs` shows one hunk; `lowerOnlySlots`, `textureVmats`, `foreach` and the `InheritLowerLodSlots();` call that follows the block are byte-identical to the reviewed version. Only `Editor/Core/UnityImport.cs` is modified under `Editor/Core/`; BOM-less (`usi`), 1189 LF / 0 CRLF, no Dummy/TODO/STUB markers; parent compile gate recorded 0 Warning(s) / 0 Error(s) in `task33-build-review-fix.txt`. Critic ID: not supplied by dispatch (Review Critic, task 33).

Tree (fresh hashes of the reviewed bytes): Editor/Core/UnityImport.cs a17fbad75dbdf782c5e70a6471c28ce84bf03c4d
  git hash-object --path="Editor/Core/UnityImport.cs" "Editor/Core/UnityImport.cs"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/status.md ccf74dca89b04c9de8786544090472247be235fe
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/status.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/status.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task.md 06d59d7ee2a8ebc4b62ded6f1cac7f808d1aa00b
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/01-failing-assertions.md b26df2bd0d47c59e92840fc6fb32b3fa837cbc14
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/01-failing-assertions.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/01-failing-assertions.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/02-plan.md 0d02ff7192897798aea981dd95e0d658440e2ea8
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/02-plan.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/02-plan.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/03-implementation.md 81aca9c3d533b72b7d2559a882625e6a459fb766
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/03-implementation.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/03-implementation.md"
Tree: eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/04-review-fixes.md e5bb1889ba6718f667b2bbc81d4cf5ad8070e812
  git hash-object --path="eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/04-review-fixes.md" "eliots-agentics/tasks/33 Lillies LOD1 Whole-Texture UV Symptom/task_journal/04-review-fixes.md"

## Clarification Q&A
An (Director 2026-11-27 05:19, chat, verbatim): "I authorize the three symptom tasks now."
An (Director 2026-11-27 05:19, chat, verbatim): "Sorry, my clarification: The second lod is just the whole material texture straight up, as if the UVs are bugged."
An (Director 2026-11-27 05:19, chat, verbatim): "Lillies LOD1. sm_env_lillies_03.vmdl is not missing LOD1:"

MASTER ANSWERS (2026-11-27 05:40, agent-owned gates, not Director decisions; recorded here so the next turn reads them):
A1 (your Q1 scheduling): YES, you may take the single Editor/Core implementer slot after task 32's shared harness gate releases. Scheduling is agent-owned. No status flag change this turn.
A2 (your Q2 camera distance): NOT NEEDED to start the headless UV/material probes. Do not block on it. If M3 is still live after those probes, the Master asks the Director; the source .fbx.meta lODScreenPercentages [0.25, 0.01] versus generated switch_threshold 0.0/50.0 stays a documented NEW MAPPING lead.
A3 (your Q3 Blender): Blender is NOT on this host's PATH and no Blender Foundation install exists (parent-verified 2026-11-27 05:40). Do NOT install Blender - that is large extra tooling the Director has not authorized. Use the bounded pure-Python v7500 FBX node reader described in unityimporterplus references/fbx-source-probing.md, in scratch ONLY, commit no script. If the bounded reader cannot produce the LOD0/LOD1 UV bounding boxes, report that as a blocker rather than widening scope.
A4 (your Q4 NEW MAPPING): any LOD1 UV-subregion or card-material mapping not recovered from Unity stays developer-tweakable and OFF by default under Pipeline == Urp. Do not enable by default. Widening to Unknown-pipeline Shader Graph materials requires a Director decision.
A5 (your Q5 perceptual sign-off): asked the Director ONCE for the whole goal doc in chat 2026-11-27 05:40 (Q1 of that batch). Until answered, keep DONE? NO! and do not launch an editor in the headless gates.

An (Director 2026-11-27 05:42, chat, verbatim): "1A, 2A, 3A"
MASTER EXPANSION (option text AS POSED BY THE MASTER, chosen by the Director; only the shorthand line above is a Director quote):
- Q1 option A: "Yes, apply to all four. Consequence: terminal verdicts land once every headless gate is green, and your dated answer overrides the common.md line 'Do not set DONE? YES! while the Director still reports it' for these four tasks."
- Q2 option A: "OFF - conservative backup, no motion until enabled. Rejected alternative: ON, closer to the Unity graph."
- Q3 option A: "white - the existing generated g_vColorTint drives the look."
CONFLICT RECORDED ONCE: common.md line 49 says "Do not set DONE? YES! while the Director still reports it". Per common.md line 3 precedence (Director's dated instruction > project role/task files), the Director's dated 1A answer overrides that line for tasks 32/33/34/35 ONLY; it does not delete it. Every agent-runnable gate must still be green before any Open: check line closes a task.
TASK 33 CONSEQUENCE: after every headless gate is green, this task may close with an Open: check line and the Director performs the final editor look check. Q2/Q3 affect task 35 only. The Master answers A1-A5 above stand.

An (Director 2026-11-27 05:54, chat, verbatim): "We have less than 2 hours to finish this project. So you nor agents should bother w testing via importer cli, all testing will come from me. Roger?"
MASTER APPLICATION (binding; overrides any importer-CLI gate in this task's Required work section): NO agent-run importer CLI testing from here on. Drop harness.exe import runs, building/city--1/SyntyForest import rounds, byte-identity diffs, verify_output.py, fresh import-report evidence files, and agent regeneration of Assets/imported. Keep static source reads/greps and the 3-second dotnet build compile gate only. All visual/editor testing is the Director's. TIMEBOX under 2 hours: prioritize shipping reviewed code over new verification. If the Director meant compile gates too, he will correct this.

## Relevant History
Parent-authored SPEC: C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/SPEC.md. HEAD cd90168. Generated models/sm_env_lillies_03.vmdl contains RenderMeshFile nodes SM_Env_Lillies_03_LOD1 (lines 12-31) and SM_Env_Lillies_03_LOD0 (lines 32-51), LODGroup switch_threshold 0.0 and 50.0 (lines 55-97), DefaultMaterialGroup remaps to nowind_mat_01.vmat (lines 99-119). Generated prefabs/sm_env_lillies_03.prefab has children SM_Env_Lillies_03_LOD0 and SM_Env_Lillies_03_LOD1. Report B Information line: "2 LOD levels were packed into one LOD-aware model; the switch distances are a NEW mapping from mesh names (the source has no Unity LODGroup thresholds), tunable via UnityLod." Skill unityimporterplus holds the FBX source-probing and LOD-schema traps; reference fbx-source-probing.md for a bounded node reader.

## Notes
Standing constraints: BOM-less LF on Editor/Core/UnityImport.cs, UnityMaterial.cs, UnityTerrain.cs; BOM-less CRLF on UnityArchive.cs, ImportPlan.cs, UnityPrefabExport.cs, UnitySceneExport.cs; gate URP rules on Pipeline == Urp; route new paths through UnityImport.DiskPath; no new tooling; stage explicit paths only; no push; Signal BANNED, NTFY allowed; no editor launch without the 4A check; leave the sbproj, both export-report JSONs, based.pathtool build record and Assets/imported unstaged. Build harness.csproj single-processor (SPEC). Host has 0 pagefile: no heavy parallel Roslyn/Pillow runs. The generated .vmdl already has LOD1 - do not "add" a mesh, diagnose the UV/material pairing. LEAVE IT COMPILING. Final answer in English.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
Record whether any other 2-LOD plant model shares the same whole-atlas material pairing (census, not a patch).

## Open Checks

Open: Director's final check has TWO parts: (a) re-import SyntyForest from the fixed HEAD so generated Assets/imported is regenerated from the new code (no agent importer CLI was run under the Director's 2026-11-27 05:54 order), and (b) an in-editor look check on sm_env_lillies_03 LOD1 confirming it no longer shows the whole meadow atlas texture straight up. The generated .vmdl still has both remaps pointing at nowind_mat_01.vmat until that re-import; no claim is made that the artifact or the Director's view already shows the fix.
