# Plan - task 32 dark grass (worker, 2026-11-27, PERMISSION granted)

Project: C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
HEAD cd90168, branch urp_6_7_support. Fixture: C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest (6000.7.0b10 / URP 17.7.0). Headless only; no editor launch, no push.

## Order of work

1. Re-run all four failing assertions from task.md on CURRENT output, exact commands + output into `03-failing-assertions-rerun.md` (A1/A2 grep the generated .vmat and Unity .mat; A3 open Foliage.shadergraph as concatenated JSON objects; A4 fresh same-HEAD harness import, source value beside generated value).
2. Run the NAMED falsifiers BEFORE choosing a fix:
   - M1: decode Foliage.shadergraph JSON object by object; trace `_Leaf_Flat_Color`, `_LeafFlatColourSwitch`, Branch nodes, `SurfaceDescription.BaseColor`. If the flat colour REPLACES albedo (Branch) rather than multiplying it, M1 is confirmed. Also check the material's keyword sets (`m_ValidKeywords` / `m_InvalidKeywords`) against the serialized float.
   - M2: enumerate the 12 `ambiguous-material` entries from report B, resolve each FBX's renderer material from the .prefab/Unity source; if resolution equals the Unity-authored material, M2 is falsified.
   - M3: look for two scenes with identical generated component values that render differently or a same-frame known-good comparison. Headless this round: record the evidence available and state limits plainly; do NOT change lighting/exposure.
   - Report disconfirming evidence as findings even if the chosen mechanism wins.
3. Fix ONLY the confirmed mechanism, in `Editor/Core/UnityMaterial.cs` (owner file; `UnityImport.cs` only if M2 wins). Gate any new rule on `Pipeline == Urp`; expose any NEW MAPPING as a developer-tweakable property (portable, DRY). Keep BOM-less: LF on UnityMaterial.cs/UnityImport.cs, CRLF on UnityArchive.cs / ImportPlan.cs / UnityPrefabExport.cs / UnitySceneExport.cs. Grep call sites before deleting any member. Leave it compiling.
4. Gates from FINAL bytes (rebuild harness first):
   - `DOTNET_PROCESSOR_COUNT=1 dotnet build ...harness.csproj -c Release --no-restore --no-incremental -p:UseSharedCompilation=false "-p:IUP_ROOT=<abs project>"` => 0 warnings / 0 errors.
   - building.unitypackage and city--1.unitypackage byte-identical against same-HEAD, same-mode, same-EOL baselines (verify source tree file counts so an empty diff is not hollow).
   - `verify_output.py <outRoot> <outRoot>/imported` => `checked N files, 0 problems`.
   - Fresh SyntyForest import into scratch output with dated evidence file: round's Unresolved / Warnings / Information counts, per-Unresolved[].Code counts, comparison to previous round (reports A and B, with options caveat).
   - POSITIVE assertion printing each Unity source value beside the generated value (assert the dark tint is absent and print both sides).
   - Regenerate `Assets/imported/` from the fixed HEAD with a freshly rebuilt harness BEFORE claiming the symptom moved.
5. Record all commands/output/evidence in dated task_journal files. Stage explicit changed source + task folder files only; leave Director-side files unstaged (sbproj, both export-report JSONs, based.pathtool build record, Assets/imported). No commit, no push, no status.md rewrite this turn. Final answer = the JSON output contract only.

## Host constraints
0 pagefile: no heavy parallel Roslyn or Pillow. Build with single-processor flags above. Native `C:/...` paths to dotnet. All evidence on disk. Signal BANNED, NTFY allowed (none needed headless). 40 tool calls: batch independent reads; if truncated, the next turn continues from the evidence on disk.
