## 2026-12-02 - ROLLOVER: state, dead ends, next steps

### Landed and VERIFIED on disk
- `Documentation/Unity-To-SBox-Automated/dev_loop.py` gains `--import-shaders`: LoopContext.import_shaders, per-subparser flag, `harness_argv` inserts `--import-shaders` at argv[1] when set, main passes it. Verified by diff, `full --help`, and a `full --import-shaders` dry-run (prints DRY-RUN). Off-path argv otherwise identical. Evidence: `tasks/46 .../task_journal/15-devloop-import-shaders-2026-12-02.md`.
- Wave-1 code (11 files, 358 insertions / 43 deletions): foliage wind defaults restored, leaf key -> `g_flLeafVertexThreshold`, height falloff, `properties: 71` header via `manifest.Parameters.Count`, water pan `1.0/-1.0` with the 2x note, warnings census, `12-water-direction.md` dated correction. Parent compile gate green (0/0).
- 3A loop ran exit 0 but SHADERS-OFF (`import-report.json` `ConversionEnabled: false`). Its four captures are superseded for the ON focus. Director trusts the screenshot + ai-read loop (@1).
- ai-read delivered with screenshots; two of its claims contradicted by the Master's own vision spot-check and recorded as such.

### Landed, NOT yet verified (rollover fired as the child finished)
- Warning cleanup deleg_2655f27f (SELF-REPORT ONLY): `UnityMaterial.cs` removed the raw `m_Scale`/`m_Offset` regex, added `SameVec2` and a post-resolution per-bound-slot comparison against the albedo transform; `UnityImport.cs` adds `WarningDisposition.Collapse`, Contains-based policy matchers, corrected MeshCollider reason, grouped line naming up to 3 samples; `UnityPrefabExport.cs` comment only, check untouched. Reported build 0/0; tiling 25 -> 24 lines; MeshCollider 12 Warning lines -> 0 Warnings + 1 Information naming 12. Evidence: `tasks/46 .../task_journal/16-import-warning-cleanup-2026-12-02.md`.
- **REVERSAL TO SURFACE, do not silently keep**: the tiling hypothesis was partly wrong by measurement - 24 of the 25 are REAL per-slot losses (`_BaseMap` 2x2 vs `_BumpMap` 1x1 on terrain mats), so report Warnings went 6 -> 30. The MeshCollider hull loss is NOT fixed (reporting only). Director must choose: leave as Warnings, or make the tiling rule Collapse too.

### Blockers
- 4A: a **Director-owned** Dev editor is open on this project, pid 49688, launched 16:47:21 via `sbox-launcher.exe -project unityimporterplus_branch_2.sbproj`. It is NOT the editor the loop launched (46604). **Do NOT close it.** `dev_loop.py full` and even `dev_loop.py import` abort while it is open. The ON 3A re-run is QUEUED until it is closed or the Director says it is ours to close.

### Dead ends - do not repeat
- The zero-code fix round: v1 SPEC left `ShaderGraphEmitter.cs` and `ShaderGraphNodeTable.cs` unassigned and crossed lanes; three workers capped at 40 calls with no edits. FILE OWNERSHIP MUST BE EXPLICIT AND NON-OVERLAPPING.
- Validating shaders-OFF: the loop passed no shader flag, so every loop validation was OFF. Director made shader-importing-ON mandatory for all tests and validations.
- The 3A letter collision: batch 01 and batch 02 gave `3A` opposite meanings. Never reuse option letters across batches.
- `C:/cseliot/Mods/hermes-comms-reply.md` is a BANNED answer channel. Signal is banned. NTFY is a doorbell only, fired once per missed clarify.

### Immediate next steps, in order
1. Verify the warning cleanup on disk: `git diff HEAD -- Editor/Core/UnityMaterial.cs Editor/Core/UnityImport.cs Editor/Core/UnityPrefabExport.cs`, scoped `git diff --check`, read `16-import-warning-cleanup-2026-12-02.md`.
2. Get the Director's call on Warnings 6 -> 30 (the 24 real per-slot tiling losses). Do not silently change it.
3. When the Director's editor is closed (or he says it is ours), run `python3 Documentation/Unity-To-SBox-Automated/dev_loop.py full --execute --import-shaders --width 1920 --height 1080 --out-dir <fresh scratch>`. 4A check and NTFY doorbell first. Then redo the ai-read on ON frames.
4. Wave 2 still open: sky world-Y to s&box-Z remap and seam 6 vertex-stage wind parity (both designs pinned in `archive/sessions/192-fix-round-2-zero-code-findings.md`); fog ring (COLOR0 UNPROVEN, needs an ON frame); `natureshd` -> `_iup_unassigned.vmat`; per-mode wind key at `UnityMaterial.cs:547`; the 2x water pan scale; six renderers skipped.
5. @4: wind is PAUSED per the Director ("stand by").
6. Then a fresh Review Critic on the ON tree, the commit, and DONE? flips under 1A.

### Pointers
- Board: 44/46/47 `REVIEWED? NO! DONE? NO!`; 45 `DONE? YES!`; lod-and-content-errors and rocks-green-color `REVIEWED? YES! DONE? NO!`.
- HEAD `e2eb2e7`, no commit, nothing staged.
- Key records: `archive/sessions/192` (fix-round findings and falsifications), `193` (wave-1 landed), `194` (3A visual read), `195` (Director feedback six items), `review-critic-shaders-on-code.md`, `review-critic-shaders-on-gates.md`.
- Gate command that WORKS: `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2`.
