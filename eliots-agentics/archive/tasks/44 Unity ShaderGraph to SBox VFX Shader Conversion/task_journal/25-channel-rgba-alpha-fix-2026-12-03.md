# Colour textures declared with RGBA: alpha test no longer discards every pixel

2026-12-03 01:30 - Worker (subagent), applying the fix direction recorded in journal 24.
Scope: emitter only. No editor attach, no dev_loop, no commit, no golden regeneration.

## Change (one emitter, one declaration)

`Editor/Core/ShaderGraphManifest.cs` — the only place in `Editor/Core` that emits a `Channel(` texture
declaration (verified by grep, below). Colour textures (`SrgbRead( true )`, i.e. `normalMap == false`)
now declare `Channel( RGBA, ... )`; normal maps keep `Channel( RGB, ... )`.

```diff
@@ -119,7 +119,10 @@ public sealed class ShaderGraphManifest
 			var channelSuffix = normalMap ? "_normal" : "_color";
 			var defaultColor = normalMap ? "Default3( 0.5, 0.5, 1.0 )" : "Default3( 1.0, 1.0, 1.0 )";
 			var create = $"CreateInputTexture2D( {textureName}, {sampling}, 8, \"{mipMode}\", \"{channelSuffix}\", \"{group}\", {defaultColor} );";
-			var declaration = $"Texture2D {name} < Channel( RGB, Box( {textureName} ), {sampling} ); OutputFormat( BC7 ); SrgbRead( {( normalMap ? "false" : "true" )} ); >;";
+			// A colour texture must declare its alpha channel: graphs read texture .w as opacity and
+			// clip against it, and Channel( RGB ) leaves .w at 0, which discards every alpha-tested pixel.
+			var channels = normalMap ? "RGB" : "RGBA";
+			var declaration = $"Texture2D {name} < Channel( {channels}, Box( {textureName} ), {sampling} ); OutputFormat( BC7 ); SrgbRead( {( normalMap ? "false" : "true" )} ); >;";
 			return new( name, type, uiType, group, Array.Empty<double>(), true, SamplerName, create + "\n\t" + declaration );
```

`git diff --stat -- Editor/Core/ShaderGraphManifest.cs` = `1 file changed, 8 insertions(+), 1 deletion(-)`.
No other emission changed: `sampling`, `mipMode`, `channelSuffix`, `defaultColor`, `OutputFormat( BC7 )`,
`SrgbRead(...)`, the `CreateInputTexture2D` line, and every non-texture declaration are byte-identical.

BC7 is 8 bpp with or without alpha, so the packed output format size does not change; only the channel
annotation (and therefore the sampled `.w`) does.

## Emitter grep: no other `Channel( RGB` emission in Editor/Core

```
$ rg -n 'Channel\(' Editor/Core
Editor/Core\ShaderGraphManifest.cs
  122:  var declaration = $"Texture2D {name} < Channel( RGB, ...     <- before the edit
Editor/Core\ShaderGraphModel.cs
  468:  public string UvChannel( GraphNode node ) => UvExpression( node?.OutputChannel ?? 0, node );
Editor/Core\ShaderGraphNodeTable.cs
  93:   ["UVNode"] = ( context, node ) => context.UvChannel( node ),
Editor/Core\UnityImport.cs
  38:   public delegate byte[] ExtractTextureChannel( string source, int channel, double scale, bool invert, CancellationToken cancel );
  803:  else File.WriteAllBytes( output, extractChannel( source.Source, channel, scale, invert, cancel ) )
Editor/Core\UnityMaterial.cs
  350-404: void Channel( string target, ... )  <- a material texture-slot helper, emits no shader text
```

The only shader-text emitter is `ShaderGraphManifest.cs`; the other hits are `UvChannel`/`ExtractTextureChannel`
identifiers and `UnityMaterial`'s material-slot helper. Hand-written engine-style shaders under
`Assets/shaders/` (`foliage_synty.shader`, `water_surface.shader`) contain `Channel( RGB, ... )` by design
(authored, with an explicit `Channel( A, ... )` companion) and are untouched.

After the edit:

```
Editor/Core/ShaderGraphManifest.cs
  123:  // clip against it, and Channel( RGB ) leaves .w at 0, which discards every alpha-tested pixel.
  124:  var channels = normalMap ? "RGB" : "RGBA";
  125:  var declaration = $"Texture2D {name} < Channel( {channels}, Box( {textureName} ), {sampling} ); OutputFormat( BC7 ); SrgbRead( {( normalMap ? "false" : "true" )} ); >;";
```

## Build

```
$ dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental \
    -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
  harness -> ...\harness\bin\Release\net10.0\harness.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)
```

## Proof on a real textured graph

Source: `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonGeneric/Shaders/Generic_Basic.shadergraph`
(the graph behind `Assets/imported/shadergraph/generic_basic_sg.shader`, i.e. the material family from
journal 24). Output: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/channel-rgba-proof/`.

```
$ dotnet harness.dll --shadergraph Generic_Basic.shadergraph .../channel-rgba-proof
exit 0; wrote Generic_Basic.shader / .manifest.json / .diagnostics.json
(3 pre-existing sg-unsupported-block diagnostics for VertexDescription.Position/Normal/Tangent, unchanged)
```

`grep -n "Channel(" Generic_Basic.shader` — every line, verbatim:

```
61:	Texture2D g_tAlbedoMap < Channel( RGBA, Box( TextureAlbedoMap ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
63:	Texture2D g_tEmissionMap < Channel( RGBA, Box( TextureEmissionMap ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
69:	Texture2D g_tNormalMap < Channel( RGB, Box( TextureNormalMap ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
```

Manifest entries agree (`Generic_Basic.manifest.json` lines 37 and 108):

```
"Declaration": "CreateInputTexture2D( TextureAlbedoMap, Srgb, 8, \"\", \"_color\", \"ShaderGraph,30\", Default3( 1.0, 1.0, 1.0 ) );\n\tTexture2D g_tAlbedoMap < Channel( RGBA, Box( TextureAlbedoMap ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;"
"Declaration": "CreateInputTexture2D( TextureNormalMap, Linear, 8, \"NormalizeNormals\", \"_normal\", \"ShaderGraph,90\", Default3( 0.5, 0.5, 1.0 ) );\n\tTexture2D g_tNormalMap < Channel( RGB, Box( TextureNormalMap ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;"
```

The consuming code is unchanged and now has a live alpha value to read:

```
 98:		m.Opacity = t3.w;
100:		clip( m.Opacity - t4 );
```

So for `F_ALPHA_TEST 1` on `polygonnaturebiomesmeadow_mat_01.vmat`, `t3.w` is now the atlas alpha
(255 nearly everywhere per journal 24) instead of 0, and `clip( 1 - threshold )` keeps the pixels.

## Fixture golden cmp

Method: convert each fixture into a scratch dir with the rebuilt harness and `cmp` against `*.golden.*`
(`s3-cycle` and `s3-subgraph` need `--subgraphs fixtures/shadergraph/subgraphs`; without it `s3-cycle`
fails differently from its golden with `sg-unsupported-node` instead of `sg-subgraph-cycle`, which is a
test-harness mistake, not a regression).

| golden | result |
| --- | --- |
| s1.golden.shader / .manifest.json / .diagnostics.json | SAME |
| **s2.golden.shader** | **DIFF** (1 line) |
| **s2.golden.manifest.json** | **DIFF** (1 line) |
| s2.golden.diagnostics.json | SAME |
| s3-cycle.golden.shader / .diagnostics.json (with `--subgraphs`) | SAME |
| s3-subgraph.golden.shader / .manifest.json / .diagnostics.json | SAME |
| unsupported-node.golden.diagnostics.json | SAME |

The only changes are the intended ones:

```
s2.golden.shader:100
< 	Texture2D g_tS2Map < Channel( RGB, Box( TextureS2Map ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
> 	Texture2D g_tS2Map < Channel( RGBA, Box( TextureS2Map ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;

s2.golden.manifest.json:76
<   "Declaration": "...Texture2D g_tS2Map < Channel( RGB, Box( TextureS2Map ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;"
>   "Declaration": "...Texture2D g_tS2Map < Channel( RGBA, Box( TextureS2Map ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;"
```

Async series (which model which channels are declared) is unchanged.

**Goldens were NOT regenerated** (their mtimes are still 2026-12-01T15:55 / 2026-12-02T18:49; the harness
writes only into the scratch out dir). A later turn that wants `s2.golden.*` green must rewrite exactly
those two lines. Note `s2.golden.*` and `s3-subgraph.golden.*` were already dirty in `git status` before
this change, from the earlier `SgUnityWorldPosition` remap and property-count work — that dirt is not mine.

## Unproven / next step

- Not proven in the engine here: `Assets/imported/shadergraph/generic_basic_sg.shader` on disk still has
  the old `Channel( RGB` line. The 89 vmdls only become visible once the ON import regenerates the
  shaders (`--import-shaders`) and the material recompiles. That run needs the editor and was out of
  scope for this worker.
- No editor was attached, launched or closed; PID 59692 untouched. No commit or stage performed.
