## Task

### Description
Diagnose and fix the reported symptom that SM_Env_Tree_Meadow_02_LOD0 is the wrong colour in s&box. The Director suspects the Synty/Foliage shader. Task 35 (AI-authored s&box Foliage shader) is a SECONDARY ALTERNATIVE BACKUP and is NOT a dependency of this task: an objective material-mapping defect must be found and fixed headlessly first, and a shader port is not a substitute for that.

### Reported symptom (verbatim, Director 2026-11-27 03:5x chat)
"SM_Env_Tree_Meadow_02_LOD0 model tree is the wrong color. It looks like it's powered by a Synty/Foliage shader. Should I just have an ai write the shader for that for sbox? Unless unity and sbox can share a shader api."

Master answer to the API question (parent-verified, recorded here so the worker does not re-litigate it): there is NO shared shader API. Unity Foliage.shadergraph is a Unity Shader Graph JSON asset compiled by Unity's SRP; s&box shaders are text .shader files (HLSL in a VFX block container) compiled DXC -> SM 6.0 SPIR-V as .shader_c, and s&box's own "ShaderGraph" is a node editor that emits .shader text, not an importer of Unity graphs. Source: 3-Documentation/3-Research/shader-authoring-in-sbox.md section 1.

### Failing assertions (one explicit pass/fail check per line; each MUST be run and confirmed FAILING on current output before any fix)
1. ASSERT the generated tree .vmat does not carry a colour tint that Unity's flat-colour keyword has disabled. Parent-run 2026-11-27 05:19 result: materials/lod_cards/treemeadow_02.vmat:21 g_vColorTint "[0.262745 0.405660 0.000000 1.000000]" while its Unity source Card_Tree_Meadow_02.mat:44 lists `_LEAFFLATCOLOURSWITCH_ON` in m_InvalidKeywords (explicitly OFF) and :83 has the float `_LeafFlatColourSwitch: 1` that Editor/Core/UnityMaterial.cs:405 reads - FAILS.
2. ASSERT the .vmat actually used by sm_env_tree_meadow_02_lod0.vmdl reproduces the Unity leaf colour. Parent-run result: models/sm_env_tree_meadow_02_lod0.vmdl remaps lambert2059.vmat -> materials/plants/tree_mat_03.vmat (g_vColorTint white, TextureColor leafpatch_04.tga); Unity Tree_Mat_03.mat carries `_Leaf_Base_Color {r: 1, g: 1, b: 1}` and `_Leaf_Flat_Color: 0` - OPEN until the source `_Leaf_Texture` guid is compared to leafpatch_04.tga.
3. ASSERT the keyword-vs-float gate mismatch is not widespread. NOT YET RUN - OPEN. Falsifier below.
4. ASSERT a fresh same-HEAD import emits the corrected value, with the Unity source value printed beside the generated value. NOT YET RUN - OPEN.

### Candidate mechanisms (each has a named falsifier)
- M1 (CHALLENGED by task 32's verified graph walk, 2026-11-27 05:34 - re-derive before acting): Editor/Core/UnityMaterial.cs:405-408 reads the float `_Leaf_Flat_Color` / `_LeafFlatColourSwitch` and applies `_LeafBaseColour` as `g_vColorTint`. Task 32's parent-verified evidence (tasks/32.../task_journal/03-failing-assertions-rerun.md lines 38-57) walked Foliage.shadergraph backwards from BlockNode SurfaceDescription.BaseColor and found the Branch predicate is PropertyNode(Leaf Flat Color, `_Leaf_Flat_Color`), a BooleanShaderProperty serialized as a float with NO `_LEAF_FLAT_COLOR_ON` keyword string in the graph; all 17 Foliage .mat with `_Leaf_Flat_Color: 1` carry `_LEAFFLATCOLOURSWITCH_ON` in m_InvalidKeywords (OFF), never in m_ValidKeywords, and the flat colour REPLACES the albedo in a Branch rather than multiplying it. So "Unity gates on the keyword" is NOT established: the graph appears to branch on the float directly. CONSEQUENCE: do NOT fix this task by assuming the keyword is the gate. Before editing, re-derive which value Unity actually feeds the Branch from the material (float versus keyword) and cite the graph node plus the serialized field; if the answer is the float, task 32's flat-colour fix likely already covers the card material and this task's M1 resolves to "already fixed by 32". Report the verification, do not fabricate a keyword rule. FALSIFIER: decode each concatenated JSON object of Foliage.shadergraph, find the Branch predicate's PropertyNode and the BooleanShaderProperty definition, and enumerate m_ValidKeywords/m_InvalidKeywords for all 17 materials.
- M2: the tree's wrong colour is genuinely shader-dependent (Unity vertex-colour leaf tint, colour noise, wind) which s&box `shaders/complex.shader` does not reproduce. FALSIFIER: read Foliage.shadergraph "Vertex Color" nodes and SurfaceDescription.BaseColor wiring, then grep engine source for whether complex.shader applies mesh vertex colours. If vertex colour feeds BaseColor and complex.shader ignores it, M2 is confirmed AS A SEPARATE LIMITATION, not as permission to fabricate a value. Report it; do not silently map an unrelated field.
- M3: wrong texture selected for the leaf material slot. FALSIFIER: resolve Unity Tree_Mat_03.mat `_Leaf_Texture` guid through the .meta files and compare to generated tree_mat_03.vmat TextureColor (leafpatch_04.tga). If they match, M3 is falsified.

### Required work
1. Re-read status.md and task.md at the start of your turn; write your plan to task_journal/02-plan.md before editing code.
2. Run and record every failing assertion. Establish the winning mechanism with its named falsifier BEFORE choosing a fix.
3. Fix only the confirmed objective data defect. Gate any new rule on Pipeline == Urp; expose any NEW MAPPING as a developer-tweakable property. A genuinely perceptual judgement stays the Director's; do not close on serialized values alone, but do NOT file an objective data defect as "unprovable headlessly".
4. GATES UNDER THE DIRECTOR'S 2026-11-27 05:54 TIMEBOX: no importer CLI testing. Keep only the 3-second dotnet build compile gate (0W/0E), static source reads/greps, and one POSITIVE assertion printing the Unity source keyword/value beside the generated value from existing on-disk artifacts. Do NOT run harness import runs, byte-identity diffs, verify_output.py, fresh SyntyForest imports, or regenerate Assets/imported. All testing is the Director's; acceptance evidence is static on-disk proof, not a new import round.
5. No new checker/harness, no editor launch, no push, no staging of Director-side files. Do not edit task 35's files.

### Work Review

2026-11-27 06:22 - Verdict: no further changes
Critic id: 20261127_062002_55c935
1. [Medium] task_journal/03-implementation.md:118-120; task.md:29,50 - no observation of the visual symptom is on disk; the verdict rests on serialized values alone. task.md:50 assigns the in-editor look check to the Director, so the Open: check line must name BOTH the already-fixed dark tint (removed at ff5182b) and the residual flat-versus-textured / M2 vertex-colour appearance difference; the journal's Open line names only the latter plus M1 closure. Fix: Master append an Open: check line naming both states before closure; Director performs the look check.
2. [Low] task_journal/03-implementation.md:13-25 - keyword-count output is attributed to task34-foliage-probe2.py, whose source lines 11-15 emit no keyword counts; those lines come from task34-foliage-probe.py:10-11. Counts were independently re-derived as 0/0/0 from Foliage.shadergraph, so the conclusion holds, but the cited evidence source is wrong. Fix: correct the probe citation in the journal.
3. [Low] task.md:67-68; task_journal/03-implementation.md:29-37 - census independently confirmed (18 materials with `_Leaf_Flat_Color: 1`, 17 with the stale keyword in m_InvalidKeywords, 0 in m_ValidKeywords, Tree_Mat_04 in neither), but it is recorded only in the journal, not under Post-Task Follow Ups. Fix: append the census result to task.md Post-Task Follow Ups.

Checked, no finding: ff5182b removed both dark-tint branches; generated treemeadow_02.vmat:21-22 and tree_mat_03.vmat:22-23 carry white g_vColorTint with their source textures; Foliage.shadergraph contains no flat-colour keyword strings and PropertyNode of BooleanShaderProperty `_Leaf_Flat_Color` feeds the Branch predicate; guid 505a7257842a88842ad06ec7a42415db resolves to leafPatch_04.tga.meta; compile gate rerun 0W/0E; task34-foliage-probe3.py exists (1706 B) and is uncited by the journal; UnityMaterial.cs unchanged vs HEAD; no importer CLI run evidenced.
Tree:
- eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task.md - 51ca0082e804d3aa85d6bac61633ea967d5d5fc1 (`git hash-object --path="eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task.md" "eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task.md"`)
- eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/status.md - 5b761709fe556d789a132ecd68cd9694e3961358 (`git hash-object --path="eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/status.md" "eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/status.md"`)
- eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/01-failing-assertions.md - a1e984fb3b071dce7f17c2503ae976f0fa431320 (`git hash-object --path="eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/01-failing-assertions.md" "eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/01-failing-assertions.md"`)
- eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/02-plan.md - 6b893f32a52b74d71ac2f431317c07d61f07d96a (`git hash-object --path="eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/02-plan.md" "eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/02-plan.md"`)
- eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/03-implementation.md - b23f83f93c17af2dfb78cdd53a6d60711cf2dea3 (`git hash-object --path="eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/03-implementation.md" "eliots-agentics/tasks/34 Tree Meadow 02 Wrong Colour/task_journal/03-implementation.md"`)

## Clarification Q&A
An (Director 2026-11-27 05:19, chat, verbatim): "I authorize the three symptom tasks now."
An (Director 2026-11-27 05:19, chat, verbatim): "Open a fourth task for an AI-authored s&box Foliage shader now, but it'll be a secondary alternative backup, but let's build it."

MASTER ANSWERS (2026-11-27 05:40, agent-owned gates unless marked):
A1 (your Q1 scheduling): YES after task 32's shared harness gate releases; scheduling is agent-owned. No status change this turn.
A2 (your Q2 shared-file coordination): task 32 OWNS the UnityMaterial.cs flat-colour fix this round. Task 34 re-bases on the new HEAD (housekeeping 4e2abff plus task 32's commit) before editing. Do NOT edit UnityMaterial.cs until 32 lands.
A3 (your Q3 oracle): the Director's recorded screenshot is not an independent oracle for a headless objective data defect. Fix the objective defect headlessly; the perceptual sign-off was asked once for the whole goal doc in chat 2026-11-27 05:40 (Q1 of that batch).
A4 (your Q4 M3 scope): if M3 is active, REPORT it with file:line to the Master. Do NOT expand task 34 into a UnityImport.cs material-selection fix; task 33 owns that file. A separate task is created if needed.
A5 (your Q5 M2): YES, task 34 reports the vertex-colour / complex.shader limitation only; all shader authoring stays with task 35.
A6 (your Q6 census scope): report-only. Do NOT widen the Pipeline == Urp gate to Unknown-pipeline Shader Graph materials; widening needs a Director decision.
A7 (premise correction): your M1 in this file is CHALLENGED by task 32's verified graph walk (see Candidate mechanisms). Re-derive before acting; do not fabricate a keyword rule.

An (Director 2026-11-27 05:42, chat, verbatim): "1A, 2A, 3A"
MASTER EXPANSION (option text AS POSED BY THE MASTER, chosen by the Director; only the shorthand line above is a Director quote):
- Q1 option A: "Yes, apply to all four. Consequence: terminal verdicts land once every headless gate is green, and your dated answer overrides the common.md line 'Do not set DONE? YES! while the Director still reports it' for these four tasks."
- Q2 option A: "OFF - conservative backup, no motion until enabled. Rejected alternative: ON, closer to the Unity graph."
- Q3 option A: "white - the existing generated g_vColorTint drives the look."
CONFLICT RECORDED ONCE: common.md line 49 says "Do not set DONE? YES! while the Director still reports it". Per common.md line 3 precedence, the Director's dated 1A answer overrides that line for tasks 32/33/34/35 ONLY; it does not delete it. Every agent-runnable gate must still be green before any Open: check line closes a task.
TASK 34 CONSEQUENCE: after every headless gate is green, this task may close with an Open: check line and the Director performs the final editor look check. Q2/Q3 affect task 35 only. The Master answers A1-A7 above stand, including the challenged M1.

An (Director 2026-11-27 05:54, chat, verbatim): "We have less than 2 hours to finish this project. So you nor agents should bother w testing via importer cli, all testing will come from me. Roger?"
MASTER APPLICATION (binding; overrides any importer-CLI gate in this task's Required work section): NO agent-run importer CLI testing from here on. Drop harness.exe import runs, building/city--1/SyntyForest import rounds, byte-identity diffs, verify_output.py, fresh import-report evidence files, and agent regeneration of Assets/imported. Keep static source reads/greps and the 3-second dotnet build compile gate only. All visual/editor testing is the Director's. TIMEBOX under 2 hours: prioritize shipping reviewed code over new verification. If the Director meant compile gates too, he will correct this.

## Relevant History
Parent-authored SPEC: C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/SPEC.md. HEAD cd90168. Report Information line: "Card_Tree_Meadow_02.mat: Review the converted material: custom shaders, normal-map conventions and advanced Unity settings are not reproduced exactly." Report Information line: "SM_Env_Tree_Meadow_02.fbx: meshes use different materials through the same FBX material slot; one model was written per mesh, keeping that mesh's LOD levels together." Skill unityimporterplus holds the keyword-state trap: m_ValidKeywords = ON, m_InvalidKeywords = explicitly OFF, m_ShaderKeywords = older ON form; never merge them.

## Notes
MASTER RECORD (2026-11-27 05:58, answering task 32 critic finding 2): task 32's flat-colour suppression also changed 13 tree/LOD-card generated .vmat files (18 total: 5 grass + 13 tree/LOD card). Each changed tint was the verbatim `_Leaf_Base_Color` of its Unity source, i.e. the SAME confirmed defect, not a new conversion. This task has NOT started and has NO baseline yet; re-baseline on the new HEAD after task 32 commits. No Director decision is owed for that blast radius, and this task must not re-add the dark tint. The tree-colour symptom remains this task's to diagnose.

Standing constraints: BOM-less LF on Editor/Core/UnityMaterial.cs and UnityImport.cs; gate URP rules on Pipeline == Urp; route new paths through UnityImport.DiskPath; no new tooling; stage explicit paths only; no push; Signal BANNED, NTFY allowed; no editor launch without the 4A check; leave the sbproj, both export-report JSONs, based.pathtool build record and Assets/imported unstaged. Build harness.csproj single-processor (SPEC). Host has 0 pagefile: no heavy parallel Roslyn/Pillow runs. LEAVE IT COMPILING. Final answer in English.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
Record whether the keyword-vs-float gate affects any other generated .vmat (census, not a patch).

## Open Checks

Open: Director's final in-editor look check must confirm BOTH (a) the dark tint is gone from SM_Env_Tree_Meadow_02_LOD0 and the tree / LOD-card materials (removed headlessly at ff5182b), and (b) the residual flat-versus-textured / M2 vertex-colour appearance difference is acceptable or is scheduled as follow-up work (task 35 owns the shader remedy). Closing on (a) alone is not permitted.

Census (report-only, recorded here per critic finding 3): 18 foliage materials carry _Leaf_Flat_Color: 1; 17 carry the stale _LEAFFLATCOLOURSWITCH_ON in m_InvalidKeywords (explicitly OFF), 0 in m_ValidKeywords; Tree_Mat_04.mat carries neither. The Pipeline == Urp gate was NOT widened.

Flagged, not applied (critic 06:22, verdict no further changes): [Low] task_journal/03-implementation.md:13-25 attributes the keyword-count output to task34-foliage-probe2.py, whose lines 11-15 emit no keyword counts; those lines come from task34-foliage-probe.py:10-11. The counts were independently re-derived as 0/0/0, so the conclusion holds. Correcting the journal would change a reviewed Tree hash; recorded here as an open item for a later authorised round.
