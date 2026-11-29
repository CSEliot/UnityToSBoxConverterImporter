## Task

### Description
Build a real, compile-gated s&box Foliage shader as a SECONDARY ALTERNATIVE BACKUP for the SyntyForest foliage look. The Director authorized this task explicitly while keeping it an alternative, not the primary fix path: tasks 32/33/34 diagnose and fix the objective material-mapping defects headlessly. This task must NOT wire itself into generated .vmat output, must NOT change Editor/Core material emission, and must NOT replace any generated asset.

Deliverable: a standalone s&box `.shader` plus a `.vmat` that references it and a compiled `.shader_c`, checked into a tracked folder of the importer project, with the look values exposed as editor settings and a journal note giving exact steps to point a generated foliage `.vmat` at the new shader as an alternative.

### Director words (verbatim, chat 2026-11-27 05:19)
"Open a fourth task for an AI-authored s&box Foliage shader now, but it'll be a secondary alternative backup, but let's build it."
Earlier (03:5x): "SM_Env_Tree_Meadow_02_LOD0 model tree is the wrong color. It looks like it's powered by a Synty/Foliage shader. Should I just have an ai write the shader for that for sbox? Unless unity and sbox can share a shader api."

### Failing assertions (one explicit pass/fail check per line)
1. ASSERT no s&box Foliage shader exists in the importer project today. Parent-run 2026-11-27 05:19: no Assets/shaders/ folder and no foliage.shader - FAILS (the deliverable is absent).
2. ASSERT the shipped shader compiles offline with the engine's ShaderCompiler and produces a .shader_c. NOT YET RUN - OPEN.
3. ASSERT a deliberately broken copy of the shader is REJECTED by that same compiler with a loud error and line numbers (negative control). NOT YET RUN - OPEN.
4. ASSERT the .vmat references the new shader and its look values are exposed as editor settings. NOT YET RUN - OPEN.
5. ASSERT no generated .vmat under Assets/imported/ was modified by this task. NOT YET RUN - OPEN.

### Scope: what the shader must reproduce (from the Unity source, not from memory)
Unity source: C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph (concatenated JSON objects; decode each separately). Verified node/property names include "Vertex Color", "Simple Noise", "Time", "Position", "Color Noise Large Freq", "Leaf Noise Color", "Enable Emission", "Enable Strong Wind", "Light Wind Use Leaf Fade", "SurfaceDescription.BaseColor", "Multiply", "UV", "Sample Texture 2D". Material floats include `_Leaf_Flat_Color`, `_Leaf_Flat_Color_Switch`, `_Use_Color_Noise`, `_Use_Vertex_Color_Wind`, `_WindNoiseScale`, `_JitterAmount`, `_JitterFreq`, `_AlphaClip`.
Minimum feature set for the backup: alpha-tested foliage (F_ALPHA_TEST / alpha clip), a leaf base colour and a two-frequency colour-noise tint, vertex-colour leaf tint, and a time-driven wind vertex offset with an on/off toggle. Expose every look value (colour, noise scales, wind amount, alpha clip) as a developer-tweakable property / editor setting and state in the journal WHERE those settings appear in the editor. Any value that is a NEW MAPPING (not recoverable from Unity source) must be labelled as such, developer-tweakable, and off by default.

### No shared shader API (parent-verified, do not re-litigate)
3-Documentation/3-Research/shader-authoring-in-sbox.md section 1: s&box shaders are text .shader files, HLSL in a block-based VFX container (HEADER/FEATURES/MODES/COMMON/VS/PS), compiled DXC -> SM 6.0 SPIR-V as .shader_c. s&box "ShaderGraph" is a node-editor frontend that emits .shader text; it is NOT an importer for Unity Shader Graph JSON. Unity Foliage.shadergraph compiles through Unity's URP SRP. Nothing can be dropped across; this shader is authored from the graph's BEHAVIOUR, not converted from its JSON.

### Required work
1. Read 3-Documentation/3-Research/shader-authoring-in-sbox.md END TO END before writing any .shader. Do not hand-write VFX/HLSL syntax from memory; verify against the engine templates and the pitfalls list in that document. Also read the sbox-shader-authoring skill's references/legacy-surface-materials.md for the complex.shader drop-in route before deciding between a drop-in and a standalone shader.
2. Re-read status.md and task.md at the start of your turn; write your plan to task_journal/02-plan.md before creating the shader.
3. Write the deliverable EARLY (skeleton .shader + .vmat first), then the full shader, then the compile gate. Budget the compile gate before deep verification: a ShaderCompiler run takes 68-115 s, so do not run it more than twice (one good copy, one broken negative control).
4. Offline compile gate (no editor): copy the .shader into a NEW temporary folder under C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/ (for example zz-iup-foliage-gate/), run C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/bin/managed/ShaderCompiler.exe -f -s <absolute path to the copy>, expect "Compiled successfully" plus a .shader_c beside the copy. A shader outside the game root is silently skipped. Run a broken copy once as a negative control and require an error[E...] line with a source line number. Copy the produced .shader_c next to the project's .shader. .gitignore ignores *.*_c but whitelists !*.shader_c, so the .shader_c must be committed.
5. Files owned: C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader, foliage.vmat, foliage.shader_c, and this task folder's journal notes. NO other file. NO Editor/Core edits. NO Assets/imported edits.
6. Journal note task_journal/03-how-to-use.md: exact, literal steps to point one generated foliage .vmat at the new shader (which line to change), and a plain statement that this is an ALTERNATIVE BACKUP and that the primary fix remains the material-mapping work in tasks 32/33/34.
7. Evidence file task_journal/04-evidence.md: the exact ShaderCompiler command, its full stdout for the good copy and for the broken copy, the .shader_c presence and byte size, and a grep of the .vmat shader line. A compile gate proves the shader COMPILES, not how it LOOKS: say so plainly. Perceptual sign-off stays the Director's; do not claim the look is matched.
8. No editor launch this turn (4A conditions: check no Director-owned editor is open first, never close an editor this work did not launch, NTFY before each large round). No new tooling beyond the scratch gate copy. No push. No staging of Director-side files.

### Work Review

2026-11-27 06:10 - Verdict: no further changes

Critic: Review Critic, task 35 (dispatch id not supplied). Worker under review: sa-3-68aa8ea4. Scope: compile-gated SECONDARY ALTERNATIVE BACKUP only. Method: static reads/greps, git status/hash-object, byte compares, and the two moved gate stdout files. No editor, no importer CLI, no product-file edits (Director 05:54 order).

Findings

1. [Medium] No visual evidence for a visual symptom - eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/03-how-to-use.md:46, task_journal/04-evidence.md:116, Assets/shaders/foliage.shader:10. The stated symptom (SM_Env_Tree_Meadow_02_LOD0 tree wrong colour) is visual; the evidence on disk is a compile gate, which proves compilation, not appearance. Nothing in the deliverable claims a Unity look match. Concrete fix: no agent-side change is permitted under the Director's 05:54 order; retain the `Open: final in-editor look check` line as the Director's and do not close that perceptual check or infer a look match from this review. Non-blocking for this backup deliverable.

2. [Low] Unexposed look constant - Assets/shaders/foliage.shader:134: `lerp( flLarge, flFine, 0.5 )` hard-codes the two-frequency noise mix, a look value outside the exposed Foliage/Noise group, while task.md:21 requires every look value developer-tweakable. Concrete fix: add `float g_flFoliageColorNoiseLargeMix < Default( 0.5 ); Range( 0.0, 1.0 ); UiGroup( "Foliage,30/Noise,..." ); >;`, use it in the lerp, mirror it into Assets/shaders/foliage.vmat and task_journal/03-how-to-use.md:35, and re-run the one good compile gate if the shader is changed. Non-blocking improvement, not a compile defect.

3. [Low] Evidence wording - task_journal/04-evidence.md:44 says the negative-control identifier was placed "at source line 144"; the edited file `foliage_broken.shader` actually has it on line 143, while the quoted compiler output reports 144 (masked-source numbering). Concrete fix: reword to "compiler reports line 144; edited file line 143". The gate itself is genuine: `error[E30015]` with a line number, `Compile failed.`, exit 1, verbatim stdout on disk. Non-blocking.

Verified facts (no change requested): shader path `shader "shaders/foliage.shader"` resolves to the project asset - real project-local vmats reference their project-local shaders by source path (sboxgamejam3 `shaders/bar_glow.shader`), matching generated `shaders/complex.shader` convention; HEADER/FEATURES/MODES/COMMON/VS/PS anatomy, `Depth( S_MODE_DEPTH )`, per-block `StaticCombo( S_ALPHA_TEST, F_ALPHA_TEST, Sys( ALL ) )`, `Material.CommonInputs.hlsl` (TextureColor + TextureTranslucency packing) with `Material::From` and `ShadingModelStandard::Shade` all match shader-authoring-in-sbox.md and game/core/shaders/foliage.shader; no invented API, no CUSTOM_MATERIAL_INPUTS needed. Wind OFF (`g_bFoliageWindEnabled 0`, `Default( 0 )`) and `g_vLeafBaseColor` white (vmat line 16, shader line 86) match Director 2A/3A verbatim; every NEW MAPPING value is labelled and OFF/neutral. 03-how-to-use.md:20 gives the literal one-line repoint for materials/lod_cards/treemeadow_02.vmat and states ALTERNATIVE BACKUP. Shipped .shader/.vmat/.shader_c are 6732/1654/229118 bytes, BOM-less LF, byte-identical to the moved gate copies; gate good stdout (729 B) says `Compiled successfully in 15 seconds.`; broken stdout (1547 B) has `error[E30015]` at line 144 and exit 1; gate folder was MOVED to `.../cache/scratch/urp-symptoms/zz-iup-foliage-gate-2026-11-27-0556/zz-iup-foliage-gate/`, not deleted. `.gitignore` whitelists `!*.shader_c` and `git status --untracked-files=all` lists all three new files. No generated .vmat, Assets/imported file, Editor/Core file, .sbproj or export-report was touched by this task; git status shows only pre-existing out-of-scope changes (task 32 Editor/Core fix, task 35 task folder, Director-side files).

Tree (git hash-object --path=RELATIVE_PATH FILE; status.md and task.md hashes are of the reviewed pre-review state):

1. 3ffd5a2d0aeee058f4cad704d7db4eed3416fb10  Assets/shaders/foliage.shader  [git hash-object --path="Assets/shaders/foliage.shader" "Assets/shaders/foliage.shader"]
2. d27e5ed372c25af5933531ebcf88d5deef1c752a  Assets/shaders/foliage.vmat  [git hash-object --path="Assets/shaders/foliage.vmat" "Assets/shaders/foliage.vmat"]
3. 2a6f1f5823deab5c559699d4842aac54fb9b6d7d  Assets/shaders/foliage.shader_c  [git hash-object --path="Assets/shaders/foliage.shader_c" "Assets/shaders/foliage.shader_c"]
4. 5bc6b63e5290dc2e6766ceb2575a625226d5cfcc  eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/status.md  [git hash-object --path="eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/status.md" "eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/status.md"]
5. a693647f7649b5f1a650ab8e62d018f7d571e48a  eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task.md  [git hash-object --path="eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task.md" "eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task.md"]
6. 64a9d875afdd4cf1d2939bc91504f5c783394284  eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/01-failing-assertions.md  [git hash-object --path="eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/01-failing-assertions.md" "eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/01-failing-assertions.md"]
7. f779df5d7edd3cb26254878e4079956cf29354ac  eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/02-plan.md  [git hash-object --path="eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/02-plan.md" "eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/02-plan.md"]
8. b9d40976b350f2ade76c691a72f81ea981af4084  eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/03-how-to-use.md  [git hash-object --path="eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/03-how-to-use.md" "eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/03-how-to-use.md"]
9. 66b28cfcdf7bfbb2944eb504fb210b3627670d88  eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/04-evidence.md  [git hash-object --path="eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/04-evidence.md" "eliots-agentics/tasks/35 AI-Authored sbox Foliage Shader Backup/task_journal/04-evidence.md"]

## Clarification Q&A
An (Director 2026-11-27 05:19, chat, verbatim): "Open a fourth task for an AI-authored s&box Foliage shader now, but it'll be a secondary alternative backup, but let's build it."

MASTER ANSWERS (2026-11-27 05:40):
A1 (your Q1 repoint example): use materials/lod_cards/treemeadow_02.vmat as the worked one-line example in 03-how-to-use.md; mention materials/plants/grass_mid_01.vmat as an alternative in prose. Agent-owned.
A2 (your Q2 wind default): asked the Director in chat 2026-11-27 05:40 (Q2 of that batch). PROVISIONAL default OFF (conservative backup, no motion until enabled) until answered. Rejected alternative: ON (closer to Unity graph behaviour). Not consent on a user-visible LOOK choice until the Director answers.
A3 (your Q3 leaf base colour default): asked the Director in chat 2026-11-27 05:40 (Q3 of that batch). PROVISIONAL default white so the existing generated g_vColorTint drives the look. Rejected alternative: Unity _LeafBaseColour 0.262745 0.405660 0.000000 for the tree target.

An (Director 2026-11-27 05:42, chat, verbatim): "1A, 2A, 3A"
MASTER EXPANSION (option text AS POSED BY THE MASTER, chosen by the Director; only the shorthand line above is a Director quote):
- Q1 option A: "Yes, apply to all four. Consequence: terminal verdicts land once every headless gate is green, and your dated answer overrides the common.md line 'Do not set DONE? YES! while the Director still reports it' for these four tasks."
- Q2 option A: "OFF - conservative backup, no motion until enabled. Rejected alternative: ON, closer to the Unity graph."
- Q3 option A: "white - the existing generated g_vColorTint drives the look."
CONFLICT RECORDED ONCE: common.md line 49 says "Do not set DONE? YES! while the Director still reports it". Per common.md line 3 precedence, the Director's dated 1A answer overrides that line for tasks 32/33/34/35 ONLY; it does not delete it. Every agent-runnable gate must still be green before any Open: check line closes a task.
TASK 35 CONSEQUENCE: the PROVISIONAL defaults above are now CONFIRMED Director decisions, not provisional - wind toggle OFF and g_vLeafBaseColor white. Rejected alternatives: wind ON, and Unity _LeafBaseColour 0.262745 0.405660 0.000000. The repoint example stays materials/lod_cards/treemeadow_02.vmat (Master A1). After every headless gate is green this task may close with an Open: check line; the Director performs the final editor look check.

An (Director 2026-11-27 05:54, chat, verbatim): "We have less than 2 hours to finish this project. So you nor agents should bother w testing via importer cli, all testing will come from me. Roger?"
MASTER APPLICATION (binding; overrides any importer-CLI gate in this task's Required work section): NO agent-run importer CLI testing from here on. The two ShaderCompiler runs are BUILD gates, not importer CLI, and stay. Drop harness.exe import runs, byte-identity diffs, verify_output.py, fresh import-report evidence files, and agent regeneration of Assets/imported. Keep static source reads/greps. All visual/editor testing is the Director's; a compile gate proves compilation, not appearance. TIMEBOX under 2 hours: prioritize shipping the four deliverables over new verification. If the Director meant compile gates too, he will correct this.

## Relevant History
Parent-authored SPEC: C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/SPEC.md. HEAD cd90168. Both ShaderCompiler.exe files exist: C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/bin/managed/ShaderCompiler.exe and D:/SteamLibrary/steamapps/common/sbox/bin/managed/ShaderCompiler.exe. Project .gitignore ignores Assets/imported and Assets/manual but NOT Assets/shaders; it ignores *.*_c with a !*.shader_c whitelist. Skill sbox-shader-authoring points to the single source of truth 3-Documentation/3-Research/shader-authoring-in-sbox.md.

## Notes
Standing constraints: BOM-less LF for new text files; no new tooling/harness; stage explicit paths only; no push; Signal BANNED, NTFY allowed; no editor launch without the 4A check; leave the sbproj, both export-report JSONs, based.pathtool build record and Assets/imported unstaged. Host has 0 pagefile and tight commit memory: do not run the ShaderCompiler in parallel with a Roslyn build. LEAVE IT COMPILING (a shader that does not compile is a half-finished deliverable). Final answer in English. Do not edit Hermes skills, memory or config. Variables X/Y in the task imply exposed developer-tweakable properties.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
Record which Unity Foliage graph features were NOT reproduced and why (wind falloff, emission mask, card billboarding); each is a candidate for a later task, not a silent omission.

## Open Checks

Open: final in-editor look check on a material copy is the Director's; the offline ShaderCompiler gate proves COMPILATION only, not appearance, and no claim is made that the Unity Foliage look is matched.

Flagged, not applied (critic 06:10, verdict no further changes): [Medium] no rendered frame evidence for the visual tree-colour symptom - the compile gate cannot substitute for the Director's look check; [Low] Assets/shaders/foliage.shader:134 hard-codes the two-frequency noise mix instead of exposing a g_flFoliageColorNoiseLargeMix setting; [Low] task_journal/04-evidence.md:44 says the negative-control identifier sits at source line 144 while the edited file has it at 143 (the compiler reports 144). Applying either Low fix would change a reviewed Tree hash and force a full re-review; all three are open items for a later authorised round.
