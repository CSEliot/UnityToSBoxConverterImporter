# LOD threshold unit fix and live reimport evidence (Master, 2026-11-30)

## Code change
- `Editor/Core/UnityLod.cs`: removed `WorldUnitsPerMetre`/`SafeUnitsPerMetre` and the `* SafeUnitsPerMetre` factor from both `SwitchDistance(int)` and `SwitchDistance(int, heights, size)`. Comments now state the field is a ModelDoc screen-size metric, not inches; stock 5/20/40/70 behave like metres at 1080p/50 deg.
- `Editor/Core/UnityImport.cs`: three stale comments updated to stop naming `WorldUnitsPerMetre`; no logic change.
- No geometry, prefab, scene or terrain unit conversion was touched.

## Gates
- Harness build: `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental` => 0 Warning(s), 0 Error(s).
- Editor compile gate: `make_editor_check.py` + `dotnet build editor-check.csproj -c Release` => 0 Error(s), 16 pre-existing warnings (CS1570 `s&box` XML entity etc.).

## Clean reimport (closed editor)
- Target editor closed first; `Assets/imported` moved to `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/imported-before-lodfix` (1004 MB, reversible).
- Editor opened once on the empty project (asset DB reconcile) then closed.
- Harness (fresh build): `--scenes -h --folders '*' C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest <project>/Assets <scratch>/lodfix-import-report.json`
- Result: `assets=1931 converted=1656 files=3006 changed=3006`; `issues: unresolved=50 warnings=141 info=10105` (same corpus baseline as the 2026-11-29 task-43 loop); exit 1 is the documented unresolved-data signal.
- `verify_output.py Assets Assets/imported` => `checked 1630 files, 0 problems`.
- Generated thresholds: bush_01 `0.0` / `27.944860649` (was `1100.189163768`); tree_meadow_01 `0.0` / `41.73958404` / `111.986368732` / `395.187338731`; 4 scenes regenerated.

## Fresh editor content compile (03:38-03:43)
- `[Generic] Content local.unityimporterplus_branch_2: 1656 compiles, 8 failed, 4 blocked, 0 adopted, 1660 described, 0 removed, 0 unsupported`.
- All 8 failures are the engine alpha-weighted mip generator rejecting NPOT source textures:
  - `200x200` FX circles (`fx_circle`, `circle_transparent_mat_01`, `generic_circle_*`, `fx_circle_01`)
  - `2560x2560` `polygonnaturebiomes_meadow_texture_01_saturated` (foliage/complex shader g_tColor AlphaWeighted)
- Remaining log errors are engine/core, not project content: Vfx binary parse of `Assets/shaders/water_surface.shader_c` (line 1 is binary `C..`), missing engine resources `sounds/player_use_fail.sound` and `scenes/reward-unbox.scene`, and `Sandbox.Npcs.*` reflection type-load failures.
- NPOT fix is delegated to the Task Worker (engine `PaddedTexture` `.vtex` FillToPowerOfTwo sidecar at the texture staging seam). Target: 1656 compiles, 0 failed, 0 blocked on the next editor open.

## Native semantic probe (why the raw value is correct)
`Model.GetLodLevelForScreenSize(px, 1)` on the compiled bush model returned LOD0 down to px=0.05 and LOD1 at px=0.02; for stock denim 10/20/40 the switch px values were 5/2.5/1.25. Native rule matches `threshold * scale < 50 / px`; at 1920 px / 50 deg one threshold unit is about 1.05 m, so raw Unity metres are right and the 39.37 factor pushed every switch out of the world.
