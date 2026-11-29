# 02-plan - Task 34 (Tree Meadow 02 Wrong Colour) - PLAN ONLY

Date: 2026-11-27. Author: Task Worker (QUEUED). This turn is QUESTION-ONLY per the Master: STARTED? NO! is unchanged; no code edited, no build, no git, no shader work, no editor launch, no status.md rewrite, no commit/push. status.md remains exactly as received.

## 1. Gate and scope

- Tasks 32/33/34 share the one `Editor/Core/*.cs` harness compilation unit; exactly one implementer has PERMISSION this turn (task 32). Task 34 is QUEUED behind that build gate, so this note is a plan, not a start.
- Task 35 (AI-authored s&box Foliage shader) is a SECONDARY ALTERNATIVE BACKUP and NOT a dependency. There is no shared Unity/s&box shader API (task.md, parent-verified). Do NOT author, port, wire or compile any shader in this task. Find an objective material-mapping defect headlessly first.
- Owner files if/when started: `Editor/Core/UnityMaterial.cs` (primary), `Editor/Core/UnityImport.cs` (only if M3 wins). Read-only: `Editor/Core/UnityUrp.cs`. Never edit task 35's files.
- Standing constraints: BOM-less LF on `UnityMaterial.cs` and `UnityImport.cs`; gate new rules on `Pipeline == Urp`; route new paths through `UnityImport.DiskPath`; expose any NEW MAPPING as a developer-tweakable property; no new tooling/checker/harness; no push; Signal BANNED, NTFY only; no editor launch; leave `.sbproj`, both export-report JSONs, `based.pathtool` build record and `Assets/imported/` unstaged; stage explicit paths only; LEAVE IT COMPILING. Final answer in English.

## 2. Evidence already on disk (recorded, not re-run this turn)

From `01-failing-assertions.md` / task.md / parent SPEC:
- A1 FAILS: `Card_Tree_Meadow_02.mat` has `_LEAFFLATCOLOURSWITCH_ON` in `m_InvalidKeywords` (explicitly OFF) but floats `_LeafFlatColourSwitch: 1`, `_Leaf_Flat_Color: 1`, and `_LeafBaseColour {r:0.26274526,g:0.4056604,b:0,a:0}`. Generated `treemeadow_02.vmat:21 g_vColorTint "[0.262745 0.405660 0.000000 1.000000]"`. `Editor/Core/UnityMaterial.cs:405-408` gates on the FLOAT only.
- A2 (context): `sm_env_tree_meadow_02_lod0.vmdl` remaps `lambert2059.vmat` -> `materials/plants/tree_mat_03.vmat` (white tint, `TextureColor leafpatch_04.tga`); Unity `Tree_Mat_03.mat` has `_Leaf_Base_Color {1,1,1}` and `_Leaf_Flat_Color: 0`.
- A3 and A4 are OPEN. All checks in section 3 must be RUN and recorded before any fix.

## 3. Planned checks (each produces an on-disk evidence note in task_journal/)

(a) KEYWORD-VS-FLOAT CENSUS (decides M1). Grep every foliage `.mat` under `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/` for `m_ValidKeywords` (ON), `m_InvalidKeywords` (explicitly OFF), `m_ShaderKeywords` (older ON form) entries naming `LEAFFLATCOLOURSWITCH`, never merging the three sets (skill trap). Independently list every generated `.vmat` with a non-white `g_vColorTint` attributable to the `_LeafBaseColour`/`_Leaf_Flat_Color` float path. Pair each material's serialized keyword STATE with the float value that `UnityMaterial.cs:405` reads (`Number("_LeafFlatColourSwitch", 0) == 1` / `_Leaf_Flat_Color`). Report the count of OFF-keyword/ON-float materials and the count of generated non-white tints. Caveat to record: a strict `Pipeline == Urp` gate does not reach Shader Graph materials (they resolve `Unknown`), so this all-`.mat` census is descriptive evidence about the defect's spread, NOT proof about URP/Lit behaviour. If the keyword is the real gate, M1 is confirmed.

(b) TREE MAT TEXTURE GUID (decides M3). Resolve Unity `Tree_Mat_03.mat` `_Leaf_Texture` guid through its `.meta` file(s) to a concrete texture file, then compare with generated `materials/plants/tree_mat_03.vmat:23 TextureColor "imported/.../leafpatch_04.tga"`. Print both sides. Match => M3 FALSIFIED. Mismatch => M3 active, escalate before touching `UnityImport.cs`.

(c) FOLIAGE.SHADERGRAPH WIRING (feeds M2). Read `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph` (concatenated JSON objects). Trace `Vertex Color` nodes into `SurfaceDescription.BaseColor`, and confirm from the Branch that the flat-colour switch REPLACES albedo rather than multiplying it (skill trap). Record whether vertex colour contributes to BaseColor.

(d) ENGINE VERTEX-COLOUR SUPPORT (feeds M2). Grep engine source for `shaders/complex.shader` and whether mesh vertex colours are applied to BaseColor there. If Unity feeds vertex colour into BaseColor and `complex.shader` ignores it, M2 is confirmed AS A SEPARATE LIMITATION - report it; do not silently map an unrelated field and do not fabricate a tint.

(e) FALSIFIER MAP. M1 decided by (a) [keyword state vs the `UnityMaterial.cs:405` float gate, plus the graph Branch in (c)]. M2 decided by (c)+(d). M3 decided by (b). A4 (fresh same-HEAD import with the Unity source keyword/value printed beside the generated value) is the positive assertion that the chosen fix actually ran; a 0-warning build or unchanged output alone is not proof.

(f) DIRECTOR QUESTIONS. Listed in section 5; relayed via the Master now, no work started.

## 4. Conditional fix plan (only after PERMISSION and after falsifiers resolve)

- If M1 wins: stop emitting `_LeafBaseColour`/`_LeafBaseColor` -> `g_vColorTint` from the float alone; gate on the `_LEAFFLATCOLOURSWITCH_ON` keyword actually being ON (`m_ValidKeywords`/`m_ShaderKeywords`), not merely the float. This removes a fabricated tint (objective data defect), not a new mapping; keep the existing `Pipeline == Urp` gate and do not widen it. Coordinate with task 32, which edits the same file for dark grass (grass materials with the keyword ON should retain their tint). Do not set DONE on serialized values alone.
- If M3 wins: escalate the `UnityImport.cs` material-selection question in section 5 before editing; task 33 also owns that file.
- If M2 wins: report as a limitation only; leave all shader work to task 35.
- Gates from final reviewed bytes (once started): harness `harness.csproj` build 0W/0E with `DOTNET_PROCESSOR_COUNT=1`, `--no-restore --no-incremental`, `-p:UseSharedCompilation=false`, `-p:IUP_ROOT=...`; `building`/`city--1` byte-identity against a same-HEAD, same-mode, same-EOL baseline (check one file's byte size first); `verify_output.py <outRoot> <outRoot>/imported` = 0 problems; fresh SyntyForest import into scratch with an evidence file (Unresolved/Warnings/Information totals, per-code Unresolved, delta vs previous round, no fabricated `issues:` line); one POSITIVE assertion printing the source keyword/value beside the generated value; regenerate `Assets/imported/` from fixed HEAD before claiming the symptom moved; critic review; only then DONE. No editor launch; final perceptual sign-off stays with the Director.

## 5. Questions needing the Director / Master (compact)

1. Scheduling: may task 34 take the single Editor/Core implementer slot after task 32's shared harness build gate releases? This turn is QUESTION-ONLY and task 34 stays queued.
2. Shared-file coordination: tasks 32/33/34 all touch `UnityMaterial.cs` (33/34 also `UnityImport.cs`). Should the keyword-gate fix land only after task 32 is committed and this task re-based on that HEAD, or should task 32's dark-grass fix own the shared gate?
3. Flat-colour oracle: the skill requires a Unity reference pixel before treating a switch-float tint as recovered data, but no editor launch is allowed. Is the Director's recorded screenshot the oracle, or will the Director do the visual re-check after headless regeneration? (The objective defect is still fixed headlessly.)
4. If check (b) shows the `Tree_Mat_03` `_Leaf_Texture` guid does NOT resolve to `leafpatch_04.tga` (M3 active), is a `UnityImport.cs` material-selection fix in scope for task 34, or a separate task given task 33 also owns that file?
5. If M2 is confirmed, confirm task 34 only reports the vertex-colour/complex.shader limitation and leaves all shader authoring/porting to task 35.
6. Census scope: `LEAFFLATCOLOURSWITCH` census over all foliage `.mat` hits Shader Graph materials on Unknown pipeline that a strict `Pipeline == Urp` gate cannot reach. Confirm it is report-only (Post-Task Follow Up) and that I must not widen the gate without a Director decision.
