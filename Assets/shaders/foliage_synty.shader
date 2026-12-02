// Synty Foliage shader - behaviour port of Unity Synty/PNB_Core/Shaders/Foliage.shadergraph.
// Separates leaves (vMeshColor.b > g_flLeafVertexThreshold) from trunks (<= threshold),
// supports flat-colour leaf replacement with two-frequency world-space colour noise,
// samples separate trunk colour/opacity/normal maps, and keeps Depth(S_MODE_DEPTH) alpha-clip parity.

HEADER
{
	Description = "Synty Foliage shader (leaf/trunk vertex-color split, flat-color + noise, alpha-test)";
}

FEATURES
{
	#include "common/features.hlsl"
	Feature( F_ALPHA_TEST, 0..1, "Rendering" );
	Feature( F_TRANSLUCENT, 0..1, "Rendering" );
}

MODES
{
	Forward();
	Depth( S_MODE_DEPTH );
	ToolsShadingComplexity( "tools_shading_complexity.shader" );
}

COMMON
{
	#include "common/shared.hlsl"
	StaticCombo( S_RENDER_BACKFACES, F_RENDER_BACKFACES, Sys( ALL ) );
	StaticCombo( S_ALPHA_TEST, F_ALPHA_TEST, Sys( ALL ) );
	StaticCombo( S_TRANSLUCENT, F_TRANSLUCENT, Sys( ALL ) );

	// Leaf vs Trunk split threshold (Unity Foliage.shadergraph ComparisonNode: VertexColor.b > 0.5).
	// Declared in COMMON because BOTH stages key off it: the PS picks the leaf/trunk texture set from
	// it, and the VS wind weight uses the same value, so a vertex cannot be a trunk to one stage and
	// a leaf to the other.
	float g_flLeafVertexThreshold < Default( 0.5 ); Range( 0.0, 1.0 ); UiGroup( "Foliage,10/Split,10" ); >;
}

struct VertexInput
{
	#include "common/vertexinput.hlsl"
	float4 vColor : COLOR0 < Semantic( Color ); >;
};

struct PixelInput
{
	#include "common/pixelinput.hlsl"
	float4 vMeshColor : TEXCOORD8;
};

VS
{
	#include "common/vertex.hlsl"

	// NEW MAPPING: wind is OFF by default; this is the conversion-OFF baseline a material inherits
	// when it binds no wind keys, so the accepted OFF frame reproduces. A material opts in by
	// setting g_bFoliageWindEnabled and an amplitude. Unity drives this graph from WeatherControl
	// writing the _WindIntensity/_GaleStrength/_WindDirection globals at
	// saturate( _WindIntensity ) (Demo.unity windIntensity: 0.172), so Unity foliage is static
	// without that script; no amplitude is copied from it here because 0.172 is a blend weight, not
	// a displacement in inches. s&box needs no such script: the per-view constant buffer already
	// carries the wind direction (g_vWindDirection, core/shaders/vr_common.fxc:34), and the engine's
	// own foliage shader displaces with it (core/shaders/foliage.shader:144).
	bool g_bFoliageWindEnabled < UiType( CheckBox ); UiGroup( "Foliage,10/Wind,10" ); Default( 0 ); >;
	float g_flFoliageWindAmount < Default( 0.0 ); Range( 0.0, 2.0 ); UiGroup( "Foliage,10/Wind,20" ); >;
	float g_flFoliageWindFreq < Default( 1.0 ); Range( 0.0, 10.0 ); UiGroup( "Foliage,10/Wind,30" ); >;
	float g_flFoliageWindNoiseScale < Default( 1.0 ); Range( 0.01, 20.0 ); UiGroup( "Foliage,10/Wind,40" ); >;
	// Fallback direction, used only when the view buffer's wind vector is unset (length 0).
	float3 g_vFoliageWindDirection < UiType( Color ); Default3( 1.0, 0.0, 0.0 ); UiGroup( "Foliage,10/Wind,50" ); >;
	// Trunk rows move this fraction of the leaf amplitude (Unity attenuates by vertex colour).
	float g_flFoliageWindTrunkWeight < Default( 0.25 ); Range( 0.0, 1.0 ); UiGroup( "Foliage,10/Wind,60" ); >;
	// Height above the mesh pivot at which the sway reaches full amplitude, in inches. The pivot is
	// the trunk base on these meshes, so the displacement is pinned to zero there. Material tunable,
	// NOT a value taken from the Unity graph (Unity attenuates by vertex colour only).
	float g_flFoliageWindHeightScale < Default( 100.0 ); Range( 1.0, 2000.0 ); UiGroup( "Foliage,10/Wind,70" ); >;

	PixelInput MainVs( VertexInput i )
	{
		PixelInput o = ProcessVertex( i );
		o.vMeshColor = i.vColor;

		if ( g_bFoliageWindEnabled )
		{
			// Engine per-view wind wins; the material direction is a fallback for a scene that
			// never populated the wind buffer, so the foliage cannot end up silently static.
			float3 vWindDirection = g_vWindDirection.xyz;
			if ( dot( vWindDirection, vWindDirection ) < 1e-6 )
				vWindDirection = g_vFoliageWindDirection;
			vWindDirection = normalize( vWindDirection );

			// Leaf vs trunk weight: the SAME key the PS leaf/trunk split uses (g_flLeafVertexThreshold,
			// COMMON, Default 0.5), soft over the first third above the threshold.
			float flLeaf = saturate( ( i.vColor.b - g_flLeafVertexThreshold ) * 3.0 );
			// Height falloff: the mesh pivot is the trunk base, so the sway ramps to zero there and
			// the roots stay planted instead of the whole tree sliding. Shape follows the engine's own
			// trunk bending (core/shaders/common/trunk_bending.hlsl:11-14 - object-space Z above the
			// pivot, quadratic).
			float flHeight = saturate( max( i.vPositionOs.z, 0.0 ) / g_flFoliageWindHeightScale );
			flHeight *= flHeight;
			float flWeight = lerp( g_flFoliageWindTrunkWeight, 1.0, flLeaf ) * flHeight;

			float3 vPositionWs = o.vPositionWs.xyz;
			// World-space phase decorrelates neighbouring instances instead of moving every copy in lockstep.
			float flPhase = dot( vPositionWs.xy, vWindDirection.xy ) * g_flFoliageWindNoiseScale
				+ g_flTime * g_flFoliageWindFreq;
			float flGust = 0.75 + 0.25 * sin( g_flTime * g_flFoliageWindFreq * 0.31 );
			float flSway = sin( flPhase ) * flGust * g_flFoliageWindAmount * flWeight;

			vPositionWs += vWindDirection * flSway;
			// Leaf flutter perpendicular to the wind, so cards do not translate as one rigid sheet.
			vPositionWs += float3( -vWindDirection.y, vWindDirection.x, 0.0 )
				* ( sin( flPhase * 1.7 ) * 0.25 * g_flFoliageWindAmount * flWeight * flLeaf );

			o.vPositionWs.xyz = vPositionWs;
			o.vPositionPs.xyzw = Position3WsToPs( vPositionWs );
		}

		return FinalizeVertex( o );
	}
}

PS
{
	// Leaf inputs (declared before pixel.hlsl so MATERIAL_ALPHA_TEXTURE resolves to g_tColor).
	CreateInputTexture2D( TextureColor, Srgb, 8, "", "_color", "Leaf,10/10", Default3( 1.0, 1.0, 1.0 ) );
	CreateInputTexture2D( TextureTranslucency, Linear, 8, "", "_trans", "Leaf,10/20", Default3( 1.0, 1.0, 1.0 ) );
	CreateInputTexture2D( TextureNormal, Linear, 8, "NormalizeNormals", "_normal", "Leaf,10/30", Default3( 0.5, 0.5, 1.0 ) );
	CreateInputTexture2D( TextureRoughness, Linear, 8, "", "_rough", "PBR,20/10", Default3( 0.5, 0.5, 0.5 ) );
	CreateInputTexture2D( TextureMetalness, Linear, 8, "", "_metal", "PBR,20/20", Default( 0.0 ) );
	CreateInputTexture2D( TextureAmbientOcclusion, Linear, 8, "", "_ao", "PBR,20/30", Default( 1.0 ) );

	// Trunk inputs.
	CreateInputTexture2D( TextureTrunkColor, Srgb, 8, "", "_color", "Trunk,15/10", Default3( 1.0, 1.0, 1.0 ) );
	CreateInputTexture2D( TextureTrunkTranslucency, Linear, 8, "", "_trans", "Trunk,15/20", Default3( 1.0, 1.0, 1.0 ) );
	CreateInputTexture2D( TextureTrunkNormal, Linear, 8, "NormalizeNormals", "_normal", "Trunk,15/30", Default3( 0.5, 0.5, 1.0 ) );

	#if ( S_TRANSLUCENT )
		Texture2D g_tColor < Channel( RGB, AlphaWeighted( TextureColor, TextureTranslucency ), Srgb ); Channel( A, Box( TextureTranslucency ), Linear ); OutputFormat( BC7 ); SrgbRead( true ); >;
		Texture2D g_tTrunkColor < Channel( RGB, AlphaWeighted( TextureTrunkColor, TextureTrunkTranslucency ), Srgb ); Channel( A, Box( TextureTrunkTranslucency ), Linear ); OutputFormat( BC7 ); SrgbRead( true ); >;
	#elif ( S_ALPHA_TEST )
		Texture2D g_tColor < Channel( RGB, AlphaWeighted( TextureColor, TextureTranslucency ), Srgb ); Channel( A, PreserveCoverage( TextureTranslucency ), Linear ); OutputFormat( BC7 ); SrgbRead( true ); >;
		Texture2D g_tTrunkColor < Channel( RGB, AlphaWeighted( TextureTrunkColor, TextureTrunkTranslucency ), Srgb ); Channel( A, PreserveCoverage( TextureTrunkTranslucency ), Linear ); OutputFormat( BC7 ); SrgbRead( true ); >;
	#else
		Texture2D g_tColor < Channel( RGB, Box( TextureColor ), Srgb ); Channel( A, Box( TextureTranslucency ), Linear ); OutputFormat( BC7 ); SrgbRead( true ); >;
		Texture2D g_tTrunkColor < Channel( RGB, Box( TextureTrunkColor ), Srgb ); Channel( A, Box( TextureTrunkTranslucency ), Linear ); OutputFormat( BC7 ); SrgbRead( true ); >;
	#endif

	Texture2D g_tNormal < Channel( RGB, Box( TextureNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	Texture2D g_tTrunkNormal < Channel( RGB, Box( TextureTrunkNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	Texture2D g_tRma < Channel( R, Box( TextureRoughness ), Linear ); Channel( G, Box( TextureMetalness ), Linear ); Channel( B, Box( TextureAmbientOcclusion ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;

	#define MATERIAL_ALPHA_TEXTURE g_tColor
	TextureAttribute( LightSim_DiffuseAlbedoTexture, g_tColor );
	TextureAttribute( RepresentativeTexture, g_tColor );
	BoolAttribute( DoNotCastShadows, F_DO_NOT_CAST_SHADOWS ? true : false );
	BoolAttribute( SupportsMappingDimensions, true );
	BoolAttribute( renderbackfaces, F_RENDER_BACKFACES ? true : false );

	#include "common/pixel.hlsl"

	// g_flLeafVertexThreshold is declared in COMMON (the VS wind weight uses the same key).

	// Leaf colour and noise (Unity _Leaf_Flat_Color, _Leaf_Base_Color, _Leaf_Noise_Color, _Leaf_Noise_Large_Color).
	bool g_bLeafFlatColor < UiType( CheckBox ); UiGroup( "Foliage,20/Leaf Color,10" ); Default( 0 ); >;
	float3 g_vLeafBaseColor < UiType( Color ); Default3( 1.0, 1.0, 1.0 ); UiGroup( "Foliage,20/Leaf Color,20" ); >;
	float3 g_vLeafNoiseColor < UiType( Color ); Default3( 1.0, 1.0, 1.0 ); UiGroup( "Foliage,20/Leaf Color,30" ); >;
	float3 g_vLeafNoiseLargeColor < UiType( Color ); Default3( 1.0, 1.0, 1.0 ); UiGroup( "Foliage,20/Leaf Color,40" ); >;

	// Trunk colour and noise (Unity _Trunk_Flat_Color_Switch, _Trunk_Base_Color, _Trunk_Noise_Color).
	bool g_bTrunkFlatColor < UiType( CheckBox ); UiGroup( "Foliage,25/Trunk Color,10" ); Default( 0 ); >;
	float3 g_vTrunkBaseColor < UiType( Color ); Default3( 1.0, 1.0, 1.0 ); UiGroup( "Foliage,25/Trunk Color,20" ); >;
	float3 g_vTrunkNoiseColor < UiType( Color ); Default3( 1.0, 1.0, 1.0 ); UiGroup( "Foliage,25/Trunk Color,30" ); >;

	// Two-frequency world-space colour noise (Unity _Use_Color_Noise, _Color_Noise_Small_Freq, _Color_Noise_Large_Freq).
	// g_flNoiseWorldScale defaults to 0.5 / 39.3701 (~0.0127) to map s&box inches to Unity Position * 0.5 metres.
	bool g_bUseColorNoise < UiType( CheckBox ); UiGroup( "Foliage,30/Noise,10" ); Default( 1 ); >;
	float g_flColorNoiseSmallFreq < Default( 0.0 ); Range( 0.0, 100.0 ); UiGroup( "Foliage,30/Noise,20" ); >;
	float g_flColorNoiseLargeFreq < Default( 0.0 ); Range( 0.0, 100.0 ); UiGroup( "Foliage,30/Noise,30" ); >;
	float g_flNoiseWorldScale < Default( 0.0127 ); Range( 0.0, 1.0 ); UiGroup( "Foliage,30/Noise,40" ); >;

	// Per-region PBR scalars & texture coordinates.
	float g_flLeafRoughness < Default( 0.8 ); Range( 0.0, 2.0 ); UiGroup( "PBR,20/Leaf,10" ); >;
	float g_flTrunkRoughness < Default( 0.8 ); Range( 0.0, 2.0 ); UiGroup( "PBR,20/Trunk,10" ); >;
	float g_flLeafMetalness < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "PBR,20/Leaf,20" ); >;
	float g_flTrunkMetalness < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "PBR,20/Trunk,20" ); >;
	float g_flNormalMapScaleFactor < Default( 1.0 ); Range( 0.0, 2.0 ); UiGroup( "PBR,20/Normal,10" ); >;
	float g_flAmbientOcclusionDirectDiffuse < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "PBR,20/AO,10" ); >;

	float2 g_vLeafTiling < Default2( 1.0, 1.0 ); UiGroup( "Texture Coordinates,40/Leaf,10" ); >;
	float2 g_vLeafOffset < Default2( 0.0, 0.0 ); UiGroup( "Texture Coordinates,40/Leaf,20" ); >;
	float2 g_vTrunkTiling < Default2( 1.0, 1.0 ); UiGroup( "Texture Coordinates,40/Trunk,10" ); >;
	float2 g_vTrunkOffset < Default2( 0.0, 0.0 ); UiGroup( "Texture Coordinates,40/Trunk,20" ); >;

	// Standard material / model tint compatibility.
	float4 g_vColorTint < UiType( Color ); Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Color,5/10" ); >;
	float g_flModelTintAmount < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Color,5/20" ); >;
	// .vmat UiType(Color) parameters are serialized in sRGB and not auto-linearized by the engine.
	bool g_bColorUniformsAreSrgb < UiType( CheckBox ); Default( 1 ); UiGroup( "Color,5/30" ); >;

	float3 FoliageColorToLinear( float3 c )
	{
		return g_bColorUniformsAreSrgb ? SrgbGammaToLinear( c ) : c;
	}

	float FoliageHash21( float2 v )
	{
		return frac( sin( dot( v, float2( 12.9898, 78.233 ) ) ) * 43758.5453 );
	}

	float FoliageValueNoise( float2 p )
	{
		float2 i = floor( p );
		float2 f = frac( p );
		f = f * f * ( 3.0 - 2.0 * f );
		float r0 = FoliageHash21( i + float2( 0.0, 0.0 ) );
		float r1 = FoliageHash21( i + float2( 1.0, 0.0 ) );
		float r2 = FoliageHash21( i + float2( 0.0, 1.0 ) );
		float r3 = FoliageHash21( i + float2( 1.0, 1.0 ) );
		return lerp( lerp( r0, r1, f.x ), lerp( r2, r3, f.x ), f.y );
	}

	// Unity ShaderGraph SimpleNoise (3 octaves) + Contrast(midpoint = pow(0.5, 2.2)).
	float FoliageSimpleNoise( float2 uv, float scale )
	{
		float flOut = 0.0;
		flOut += FoliageValueNoise( uv * ( scale / 1.0 ) ) * 0.125;
		flOut += FoliageValueNoise( uv * ( scale / 2.0 ) ) * 0.250;
		flOut += FoliageValueNoise( uv * ( scale / 4.0 ) ) * 0.500;
		return flOut;
	}

	float FoliageContrast( float v, float contrast )
	{
		const float flMidpoint = 0.21763764;
		return saturate( ( v - flMidpoint ) * contrast + flMidpoint );
	}

	float4 MainPs( PixelInput i ) : SV_Target0
	{
		Material m = Material::Init( i );

		bool bIsLeaf = i.vMeshColor.b > g_flLeafVertexThreshold;
		float2 vNoiseUv = m.WorldPosition.xy * g_flNoiseWorldScale;
		float flSmall = FoliageContrast( FoliageSimpleNoise( vNoiseUv, g_flColorNoiseSmallFreq ), 2.0 );
		float flLarge = FoliageContrast( FoliageSimpleNoise( vNoiseUv, g_flColorNoiseLargeFreq ), 4.0 );

		float3 vAlbedo;
		float flOpacity;
		float3 vNormalTs;

		if ( bIsLeaf )
		{
			float2 vUv = i.vTextureCoords.xy * g_vLeafTiling + g_vLeafOffset;
			float4 vTex = g_tColor.Sample( g_sAniso, vUv );
			float3 vLeafBase = FoliageColorToLinear( g_vLeafBaseColor );
			float3 vLeafNoise = FoliageColorToLinear( g_vLeafNoiseColor );
			float3 vLeafLarge = FoliageColorToLinear( g_vLeafNoiseLargeColor );
			float3 vNoiseCol = lerp( lerp( vLeafNoise, vLeafBase, flSmall ), vLeafLarge, flLarge );

			if ( g_bLeafFlatColor )
				vAlbedo = g_bUseColorNoise ? vNoiseCol : vLeafBase;
			else
				vAlbedo = g_bUseColorNoise ? ( vTex.rgb * vNoiseCol ) : vTex.rgb;

			flOpacity = vTex.a;
			vNormalTs = DecodeNormal( g_tNormal.Sample( g_sAniso, vUv ).xyz );
			m.Roughness = g_tRma.Sample( g_sAniso, vUv ).r * g_flLeafRoughness;
			m.Metalness = g_flLeafMetalness;
		}
		else
		{
			float2 vUv = i.vTextureCoords.xy * g_vTrunkTiling + g_vTrunkOffset;
			float4 vTex = g_tTrunkColor.Sample( g_sAniso, vUv );
			float3 vTrunkBase = FoliageColorToLinear( g_vTrunkBaseColor );
			float3 vTrunkNoise = FoliageColorToLinear( g_vTrunkNoiseColor );
			float3 vNoiseCol = lerp( vTrunkNoise, vTrunkBase, flSmall );

			if ( g_bTrunkFlatColor )
				vAlbedo = vNoiseCol;
			else
				vAlbedo = g_bUseColorNoise ? ( vTex.rgb * vNoiseCol ) : vTex.rgb;

			flOpacity = vTex.a;
			vNormalTs = DecodeNormal( g_tTrunkNormal.Sample( g_sAniso, vUv ).xyz );
			m.Roughness = g_tRma.Sample( g_sAniso, vUv ).r * g_flTrunkRoughness;
			m.Metalness = g_flTrunkMetalness;
		}

		vNormalTs.xy *= g_flNormalMapScaleFactor;
		m.Normal = TransformNormal( normalize( vNormalTs ), i.vNormalWs, i.vTangentUWs, i.vTangentVWs );

		#if ( S_RENDER_BACKFACES )
			if ( !i.face )
				m.Normal = -m.Normal;
		#endif

		float3 vMaterialTint = FoliageColorToLinear( g_vColorTint.rgb );
		m.Albedo = vAlbedo * lerp( float3( 1.0, 1.0, 1.0 ), vMaterialTint * i.vVertexColor.rgb, g_flModelTintAmount );
		m.Opacity = flOpacity;
		m.AmbientOcclusion = lerp( 1.0, g_tRma.Sample( g_sAniso, i.vTextureCoords.xy ).b, 1.0 - g_flAmbientOcclusionDirectDiffuse );

		return ShadingModelStandard::Shade( m );
	}
}
