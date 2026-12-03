# Alpha test on generated shaders hides every prop: Channel(RGB) drops texture alpha

2026-12-03 01:20 - Parent (Task Master) investigation after dev-loop-on6b ON run.

## Symptom

Dev-loop-on6b-2026-12-03 (full ON run, `--import-shaders`, exit 0, 00:44-00:57) captured all 7
cameras. Cameras 5 and 6, which the Director's references put windmills in, show none. The
pre-fix model had the windmill at 1e-4 scale (task 47 journal 11); after the multi-mesh fix its
bounds are correct: `Model.Load` reports 306.75 x 373.10 x 510.03 units vs the birch
206.04 x 199.63 x 415.89, i.e. the FBX ratio 1029.20 / 1023.78. So scale is no longer the cause.

## Evidence chain (all reproduced live in the Dev editor, PID 59692, scene demo)

1. Spawned `sm_env_tree_birch_01_lod0.vmdl` at (5794,4297,1300) and
   `sm_bld_windmill_01.vmdl` at (5694,4297,1300), both scale 1. The birch renders; the windmill
   renders nothing. Frame: `01-birch-visible-windmill-invisible.png`.
2. `Model.Load` on the windmill: not an error, MeshCount 2, 18093 verts / 8919 tris, both meshes
   MeshGroupMask 18446744073709551615, both draw calls bound to
   `imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/polygonnaturebiomesmeadow_mat_01.vmat`.
   Renderer `BodyGroups` all bits, `RenderingEnabled` true. The data is complete; it is discarded
   at shading time.
3. Overrode the windmill renderer with the birch material -> windmill geometry renders (white).
   Overrode it with a copy of the meadow material with `F_ALPHA_TEST 0` -> the windmill renders
   with its correct red-brown wood texture. Frame: `02-windmill-visible-alpha-test-OFF.png`.
   So the mesh is fine and the alpha-test feature is what discards every pixel.
4. Same test on two more props that share the material: `sm_env_rock_small_01.vmdl` and
   `sm_bld_stone_cabin_01.vmdl` spawn invisible while the windmill (alpha-off override) is
   visible. Frame: `03-rock-and-cabin-invisible-windmill-alphaOFF.png`.

## Mechanism

`Assets/imported/shadergraph/generic_basic_sg.shader`:

    61: Texture2D g_tAlbedoMap < Channel( RGB, Box( TextureAlbedoMap ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >
    98:         m.Opacity = t3.w;
    100:        clip( m.Opacity - t4 );

`Channel( RGB, ... )` declares the albedo texture without an alpha channel, so `.w` samples 0, and
`clip( 0 - 0 )` discards every pixel. With `F_ALPHA_TEST 0` the clip block is compiled out and the
same mesh renders correctly, which is the observed difference.

The declaration is emitted by `Editor/Core/ShaderGraphManifest.cs:122`:

    var declaration = $"Texture2D {name} < Channel( RGB, Box( {textureName} ), {sampling} ); ... >";

The Unity source material (`PolygonNatureBiomesMeadow_Mat_01.mat`) really does enable alpha clip
(`_ALPHATEST_ON`, `_AlphaClip 1`, `m_CustomRenderQueue 2450`, RenderType TransparentCutout), and
the atlas PNG carries alpha 255 nearly everywhere (Pillow histogram: 16,777,173 of 16,777,216
pixels at 255, 32 at 0), so the correct opacity is 1 and the s&box conversion is wrong, not the
Unity data.

## Scope

89 generated vmdls reference `polygonnaturebiomesmeadow_mat_01.vmat` (windmill_01/_02, stone
cabin, stonearch/stonerunes, rock_small*, bridge, camp props, birdhouses...). Every one of them is
invisible on the shaders-ON path. This is one root cause for the Director's missing windmills,
missing stonehenge stones and (same material class) missing grain field. It also retires the
"multi-mesh scale" explanation as the reason the windmills are absent from frames: the scale fix
is correct and provable by bounds, but the material hides the model anyway.

## Fix direction (not yet applied)

Emit `Channel( RGBA, ... )` for colour textures (BC7 is 8 bpp with or without alpha, so no size
change) so `.w` carries the source alpha; keep RGB for normal maps. Re-verify by regenerating and
re-capturing: the windmill must render its wood texture at tree height in cameras 5 and 6.

## Probes left on disk for reuse

`cache/scratch/probe_windmill_bounds.cs`, `probe_windmill_scene.cs`, `probe_model_info.cs`,
`probe_setmat_noalpha.cs`, `check_atlas_alpha.py`. The live editor scene holds throwaway probe
objects (probe_windmill, probe_birch, probe_rock, probe_cabin, probe_windmill_old); it must be
closed without saving. Probe assets to move aside after the test: `probe_windmill_old.vmdl`,
`probe_meadow_noalpha.vmat` (both under Assets/imported, untracked generated output).
