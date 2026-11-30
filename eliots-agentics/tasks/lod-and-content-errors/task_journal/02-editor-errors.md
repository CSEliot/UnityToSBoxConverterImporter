# Editor content-compile error classification (Master, 2026-11-30 03:43)

`[Generic] Content local.unityimporterplus_branch_2: 1656 compiles, 8 failed, 4 blocked, 0 adopted, 1660 described, 0 removed, 0 unsupported`.

## Project-caused failures (7 of 8)
All seven are the engine alpha-weighted mip generator rejecting a non-power-of-two source:
- `CTextureFrame::GenerateMips_AlphaWeighted(1995): Cannot filter non-power-of-two texture 200x200x1!`
  - `imported/synty/pnb_core/materials/fx_circle.vmat`
  - `imported/synty/pnb_core/materials/circle_transparent_mat_01.vmat`
  - `imported/synty/polygongeneric/materials/fx/generic_circle_01.vmat`
  - `imported/synty/polygongeneric/materials/fx/generic_circle_multiply_01.vmat`
  - `imported/synty/polygongeneric/materials/fx/generic_circle_additive_01_alt.vmat`
  - `imported/synty/polygonnaturebiomes/pnb_meadow_forest/fx/fx_materials/fx_circle_01.vmat`
- `2560x2560x1`:
  - `imported/synty/polygongeneric/materials/fx/fire/gen_fireframes_grey_01.vmat` (source `gen_fireframes_grey_01.png`, 2560x2560)
- Fix in flight: importer `.vtex` FillToPowerOfTwo sidecars for NPOT PNGs, including the generated `_iup_opacity.png` channel siblings.

## Project-caused failure (1 of 8), not NPOT
- `imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/polygonnaturebiomes_meadow_texture_01_saturated.vmat`: `Path is too long, 264 > MAX_PATH (260)` while writing
  `.sbox/build/staging/9/local.unityimporterplus_branch_2/imported/synty/polygonnaturebiomes/pnb_meadow_forest/textures/polygonnaturebiomes_meadow_texture_01_saturated_png_9e91181e.generated.vtex_c`.
  Source and opacity textures are 4096x4096 (both POT), so this is a Windows/engine MAX_PATH limitation, not a texture-format error. Recorded as an engine-side constraint for the Director; the importer does not rename assets.

## Engine/editor-side errors (not project content)
- `[engine/Vfx] Error masking unused parts ... water_surface.shader_c` twice; the "line 1" payload is binary (`C..`), i.e. the Vfx parser is reading the compiled blob as text. The shader itself compiles (229,955 B `_c`, mtime 03:39).
- `[engine/ResourceSystem] Error loading resource file ... File not found` for `sounds/player_use_fail.sound` and `scenes/reward-unbox.scene` (engine core assets).
- Content-worker `[Reflection] Failed to clean ...` and `Sandbox.Npcs.*` type-load failures; engine assembly/package state.
- `based.pathtool`: 0 compiles, 0 failed.

## 2026-11-30 05:00 live reimport: `.vtex` material repointing rejected
- Full clean reimport + editor compile of the iteration-2 code produced
  `1659 compiles, 48 failed, 4 blocked`, with **zero** `non-power-of-two` lines but 47 new
  `describe failed` materials:
  `.vtex files not yet supported as an input texture type. Found "imported/synty/polygongeneric/textures/decals/generic_decal_letter_a.vtex"`.
- The earlier manual `fx_circle.vmat` test was misread: the `compile failed` line disappeared, but the
  material had moved to the same `describe failed` rejection. `.vtex` is a direct texture resource,
  not a valid material input; the sidecar/repointing route is disproven.
- Remaining project-caused failure is only the 4096x4096 saturated vmat MAX_PATH error, an
  engine/Windows staging-path limitation.
- Iteration 3: resize NPOT PNGs to the next power-of-two at the staging seam (in place, same path)
  and keep every vmat/tmat texture reference on `.png`. Full live compile pending.
