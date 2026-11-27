// AI-authored Foliage backup shader - SECONDARY ALTERNATIVE BACKUP.
// Authored from the BEHAVIOUR of Unity SyntyForest Foliage.shadergraph, not converted from its JSON.
// There is no shared shader API: Unity URP Shader Graph text is not an s&box shader format.
// Block structure follows the engine's verified game/core/shaders/foliage.shader + templates/material.shader.
//
// Unity behaviours reproduced: alpha clip, leaf base colour, two-frequency colour noise,
// vertex-colour leaf tint, time-driven wind vertex offset with on/off toggle.
// Values not recoverable from the Unity source are labelled NEW MAPPING, developer-tweakable and OFF/neutral by default.
// NOT reproduced (later-task candidates): emission mask, strong-wind/light-wind leaf fade, card billboarding.
// A compile gate proves COMPILATION, not APPEARANCE. Perceptual sign-off is the Director's.

HEADER
{
	Description = "AI-authored Foliage backup (behaviour port of Unity Foliage.shadergraph)";
}

FEATURES
{
    #include "common/features.hlsl"
    Feature( F_ALPHA_TEST, 0..1, "Rendering" );
}

MODES
{
    Forward();
    Depth( S_MODE_DEPTH );
}

COMMON
{
    #include "common/shared.hlsl"
}

struct VertexInput
{
    #include "common/vertexinput.hlsl"
};

struct PixelInput
{
    #include "common/pixelinput.hlsl"
};

VS
{
	#include "common/vertex.hlsl"

	// NEW MAPPING (exact Unity jitter constants are behaviour-only, not recoverable numbers).
	// OFF by default: conservative backup, no motion until enabled on a material copy.
	bool g_bFoliageWindEnabled < UiType( CheckBox ); UiGroup( "Foliage,10/Wind,10" ); Default( 0 ); >;
	float g_flFoliageWindAmount < Default( 0.0 ); Range( 0.0, 2.0 ); UiGroup( "Foliage,10/Wind,20" ); >;
	float g_flFoliageWindFreq < Default( 1.0 ); Range( 0.0, 10.0 ); UiGroup( "Foliage,10/Wind,30" ); >;
	float g_flFoliageWindNoiseScale < Default( 1.0 ); Range( 0.01, 20.0 ); UiGroup( "Foliage,10/Wind,40" ); >;
	float3 g_vFoliageWindDirection < UiType( Color ); Default3( 1.0, 0.0, 0.0 ); UiGroup( "Foliage,10/Wind,50" ); >;

	PixelInput MainVs( VertexInput i )
	{
		PixelInput o = ProcessVertex( i );

		if ( g_bFoliageWindEnabled )
		{
			float3 vPositionWs = o.vPositionWs.xyz;
			float flPhase = dot( vPositionWs, g_vFoliageWindDirection.xyz ) * g_flFoliageWindNoiseScale + g_flTime * g_flFoliageWindFreq;
			float flWave = sin( flPhase );
			vPositionWs += g_vFoliageWindDirection.xyz * ( flWave * g_flFoliageWindAmount );
			o.vPositionWs.xyz = vPositionWs;
			o.vPositionPs.xyzw = Position3WsToPs( vPositionWs );
		}

		return FinalizeVertex( o );
	}
}

PS
{
	// Order matters: CommonInputs supplies TextureFiltering and the g_t* textures used by Material::From.
	#include "common/utils/Material.CommonInputs.hlsl"
	#include "common/pixel.hlsl"

	StaticCombo( S_ALPHA_TEST, F_ALPHA_TEST, Sys( ALL ) );

	// Leaf base colour. Director-confirmed 2026-11-27 05:42: default WHITE so the generated
	// g_vColorTint (already carried by the target .vmat) drives the look.
	float4 g_vColorTint < Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Foliage,20/Color,10" ); >;
	float g_flModelTintAmount < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Foliage,20/Color,20" ); >;
	float3 g_vLeafBaseColor < UiType( Color ); Default3( 1.0, 1.0, 1.0 ); UiGroup( "Foliage,20/Color,30" ); >;
	// Unity _Leaf_Flat_Color_Switch (recoverable): 0 = texture, 1 = flat leaf colour.
	bool g_bFoliageFlatColor < UiType( CheckBox ); UiGroup( "Foliage,20/Color,40" ); Default( 0 ); >;

	// Unity _Use_Color_Noise + Simple Noise nodes "Color Noise Large Freq" / "Leaf Noise Color".
	float g_flFoliageUseColorNoise < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Foliage,30/Noise,10" ); >;
	float g_flFoliageColorNoiseStrength < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Foliage,30/Noise,20" ); >; // NEW MAPPING, OFF
	float g_flFoliageColorNoiseLargeScale < Default( 0.25 ); Range( 0.01, 8.0 ); UiGroup( "Foliage,30/Noise,30" ); >; // NEW MAPPING
	float g_flFoliageColorNoiseFineScale < Default( 4.0 ); Range( 0.01, 64.0 ); UiGroup( "Foliage,30/Noise,40" ); >; // NEW MAPPING
	// NEW MAPPING, OFF: UV is the Unity graph domain; world/object noise avoids flat output on palette-UV cards.
	bool g_bFoliageNoiseWorld < UiType( CheckBox ); UiGroup( "Foliage,30/Noise,50" ); Default( 0 ); >;

	// Unity "Vertex Color" node. s&box vVertexColor also carries ModelRenderer.Tint: NEW MAPPING, OFF.
	bool g_bFoliageVertexTint < UiType( CheckBox ); UiGroup( "Foliage,40/Vertex,10" ); Default( 0 ); >;
	float g_flFoliageVertexTintStrength < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Foliage,40/Vertex,20" ); >; // NEW MAPPING, OFF

	// Alpha clip: engine g_flAlphaTestReference is the cutoff; this bias is a NEW MAPPING, neutral by default.
	float g_flFoliageAlphaClipBias < Default( 0.0 ); Range( -1.0, 1.0 ); UiGroup( "Foliage,50/Alpha,10" ); >;

	float FoliageHash21( float2 v )
	{
		return frac( sin( dot( v, float2( 127.1, 311.7 ) ) ) * 43758.5453123 );
	}

	float FoliageValueNoise( float2 p )
	{
		float2 i = floor( p );
		float2 f = frac( p );
		float2 u = f * f * ( 3.0 - 2.0 * f );
		return lerp( lerp( FoliageHash21( i ), FoliageHash21( i + float2( 1.0, 0.0 ) ), u.x ),
		             lerp( FoliageHash21( i + float2( 0.0, 1.0 ) ), FoliageHash21( i + float2( 1.0, 1.0 ) ), u.x ), u.y );
	}

	float4 MainPs( PixelInput i ) : SV_Target0
	{
		Material m = Material::From( i );

		// Leaf base colour, then the flat-colour switch (Unity _Leaf_Flat_Color_Switch).
		if ( g_bFoliageFlatColor )
			m.Albedo = g_vLeafBaseColor;
		else
			m.Albedo *= g_vLeafBaseColor;
		m.Albedo *= lerp( float3( 1.0, 1.0, 1.0 ), g_vColorTint.rgb, g_flModelTintAmount );

		// Two-frequency colour noise (Unity Simple Noise: Color Noise Large Freq + Leaf Noise Color).
		float2 vNoiseCoord = lerp( m.TextureCoords.xy, m.WorldPosition.xz, g_bFoliageNoiseWorld ? 1.0 : 0.0 );
		float flLarge = FoliageValueNoise( vNoiseCoord * g_flFoliageColorNoiseLargeScale );
		float flFine = FoliageValueNoise( vNoiseCoord * g_flFoliageColorNoiseFineScale + float2( 17.0, 31.0 ) );
		float flNoise = lerp( flLarge, flFine, 0.5 ) * 2.0 - 1.0;
		float3 vNoiseTint = float3( saturate( 1.0 + flNoise ), saturate( 1.0 + flNoise ), saturate( 1.0 + flNoise ) );
		m.Albedo *= lerp( float3( 1.0, 1.0, 1.0 ), vNoiseTint, g_flFoliageColorNoiseStrength * g_flFoliageUseColorNoise );

		// Vertex-colour leaf tint (NEW MAPPING, OFF by default).
		if ( g_bFoliageVertexTint )
			m.Albedo *= lerp( float3( 1.0, 1.0, 1.0 ), i.vVertexColor.rgb, g_flFoliageVertexTintStrength );

		// Alpha clip bias (NEW MAPPING, neutral). Shade() clips at g_flAlphaTestReference via alpha-to-coverage.
		m.Opacity = saturate( m.Opacity + g_flFoliageAlphaClipBias );

		return ShadingModelStandard::Shade( m );
	}
}
