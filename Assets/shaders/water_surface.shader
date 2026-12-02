// Synty Water Surface shader - behaviour port of Unity Synty/PNB_Core/Shaders/Water.shadergraph
// for non-volume river/stream and fallback water meshes (sloped/curved ribbons, arbitrary 3D transforms).
// Omits Depth() pass so water casts no shadows and leaves scene depth intact behind the surface.

HEADER
{
	Description = "Synty Water Surface shader (depth absorption, refraction, scrolling normals and flow overlay)";
}

FEATURES
{
	#include "common/features.hlsl"
	Feature( F_SCROLLING_OVERLAY, 0..1, "Flow" );
}

MODES
{
	Forward();
	ToolsShadingComplexity( "tools_shading_complexity.shader" );
}

COMMON
{
	#define BLEND_MODE_ALREADY_SET 1
	#define DEPTH_STATE_ALREADY_SET 1
	#define S_TRANSLUCENT 1
	#include "common/shared.hlsl"
	StaticCombo( S_RENDER_BACKFACES, F_RENDER_BACKFACES, Sys( ALL ) );
	StaticCombo( S_SCROLLING_OVERLAY, F_SCROLLING_OVERLAY, Sys( ALL ) );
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

	PixelInput MainVs( VertexInput i )
	{
		PixelInput o = ProcessVertex( i );
		return FinalizeVertex( o );
	}
}

PS
{
	RenderState( DepthEnable, true );
	RenderState( DepthFunc, GREATER_EQUAL );
	RenderState( DepthWriteEnable, false );
	RenderState( BlendEnable, false );

	CreateInputTexture2D( TextureNormal, Linear, 8, "NormalizeNormals", "_normal", "Normal,20/10", Default3( 0.5, 0.5, 1.0 ) );
	Texture2D g_tWaterNormal < Channel( RGB, Box( TextureNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;

	CreateInputTexture2D( TextureScrolling, Srgb, 8, "", "_color", "Flow,30/10", Default3( 0.0, 0.0, 0.0 ) );
	Texture2D g_tScrolling < Channel( RGB, Box( TextureScrolling ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;

	BoolAttribute( bWantsFBCopyTexture, true );
	BoolAttribute( renderbackfaces, F_RENDER_BACKFACES ? true : false );

	#include "common/pixel.hlsl"
	#include "common/classes/Depth.hlsl"

	Texture2D g_tFrameBufferCopyTexture < Attribute( "FrameBufferCopyTexture" ); SrgbRead( false ); >;

	// Water depth colour palette (Unity _Shallow_Color, _Deep_Color, _Very_Deep_Color) and opacity.
	float3 g_vShallowColor < UiType( Color ); Default3( 0.47451, 0.54118, 0.27451 ); UiGroup( "Water Color,10/10" ); >;
	float3 g_vDeepColor < UiType( Color ); Default3( 0.14118, 0.33725, 0.16471 ); UiGroup( "Water Color,10/20" ); >;
	float3 g_vVeryDeepColor < UiType( Color ); Default3( 0.14902, 0.20784, 0.12157 ); UiGroup( "Water Color,10/30" ); >;
	float g_flShallowsOpacity < Default( 0.819 ); Range( 0.0, 1.0 ); UiGroup( "Water Color,10/40" ); >;
	float g_flBaseOpacity < Default( 0.941 ); Range( 0.0, 1.0 ); UiGroup( "Water Color,10/50" ); >;
	float g_flWaterOpacityScale < Default( 0.75 ); Range( 0.0, 2.0 ); UiGroup( "Water Color,10/60" ); >;
	bool g_bColorUniformsAreSrgb < UiType( CheckBox ); Default( 1 ); UiGroup( "Water Color,10/70" ); >;

	// Depth fade thresholds in s&box world units (inches; Unity metres * 39.3701) + shoreline edge foam.
	float g_flDeepHeight < Default( 92.126 ); Range( 1.0, 4096.0 ); UiGroup( "Depth,15/10" ); >;
	float g_flVeryDeepHeight < Default( 230.315 ); Range( 1.0, 8192.0 ); UiGroup( "Depth,15/20" ); >;
	float g_flDepthVerticalWeight < Default( 0.65 ); Range( 0.0, 1.0 ); UiGroup( "Depth,15/30" ); >;
	float g_flShoreEdgeThickness < Default( 9.173 ); Range( 0.0, 256.0 ); UiGroup( "Depth,15/40" ); >;
	float g_flShoreEdgeOpacity < Default( 0.25 ); Range( 0.0, 1.0 ); UiGroup( "Depth,15/50" ); >;
	float3 g_vShoreFoamColor < UiType( Color ); Default3( 0.61711, 0.69811, 0.56310 ); UiGroup( "Depth,15/60" ); >;

	// Animated water normals (Unity _Normal_Tiling, _Normal_Intensity, _Normal_Pan_Speed).
	float g_flNormalMapScaleFactor < Default( 0.152 ); Range( 0.0, 2.0 ); UiGroup( "Normal,20/20" ); >;
	float g_flNormalTiling < Default( 0.20 ); Range( 0.001, 20.0 ); UiGroup( "Normal,20/30" ); >;
	float g_flNormalPanSpeed < Default( 0.04 ); Range( 0.0, 5.0 ); UiGroup( "Normal,20/40" ); >;
	bool g_bWorldSpaceNormals < UiType( CheckBox ); Default( 1 ); UiGroup( "Normal,20/50" ); >;
	float g_flWorldMetersPerUnit < Default( 0.0254 ); Range( 0.0001, 1.0 ); UiGroup( "Normal,20/60" ); >;

	// Surface PBR, Fresnel reflection and refraction distortion.
	float g_flRoughness < Default( 0.224 ); Range( 0.01, 1.0 ); UiGroup( "Surface,25/10" ); >;
	bool g_bEnableFresnel < UiType( CheckBox ); Default( 1 ); UiGroup( "Surface,25/20" ); >;
	float g_flFresnelPower < Default( 1.59 ); Range( 0.2, 8.0 ); UiGroup( "Surface,25/30" ); >;
	float g_flFresnelStrength < Default( 0.65 ); Range( 0.0, 2.0 ); UiGroup( "Surface,25/40" ); >;
	float g_flRefractionStrength < Default( 0.25 ); Range( 0.0, 4.0 ); UiGroup( "Surface,25/50" ); >;

	// Top scrolling flow/foam texture (Unity _Scrolling_Texture, _Scrolling_Texture_Opacity/Tiling/Direction/Tint).
	float g_flScrollingOpacity < Default( 0.098 ); Range( 0.0, 2.0 ); UiGroup( "Flow,30/20" ); >;
	float2 g_vScrollingDirection < Default2( 0.03, 0.22 ); UiGroup( "Flow,30/30" ); >;
	float2 g_vScrollingTiling < Default2( 1.28, 2.95 ); UiGroup( "Flow,30/40" ); >;
	float3 g_vScrollingTint < UiType( Color ); Default3( 1.0, 1.0, 1.0 ); UiGroup( "Flow,30/50" ); >;

	float3 WaterColorToLinear( float3 c )
	{
		return g_bColorUniformsAreSrgb ? SrgbGammaToLinear( c ) : c;
	}

	float4 MainPs( PixelInput i ) : SV_Target0
	{
		Material m = Material::Init( i );

		// 1. Sample dual-panning tangent-space water normals.
		// Unity's Water.shadergraph projects the normal map TOP-DOWN from world position as (worldX, -worldZ)
		// (TopDownProjectionNormal.shadersubgraph: Position *= Vector3(1,1,-1), then Split.R/Split.B). s&box world
		// axes are (x,y,z) = unity (z,-x,y), so unity (x,-z) == s&box (-y,-x). Building this UV from
		// m.WorldPosition.xy instead pairs s&box x with unity z and mirrors one axis, which is what made the
		// plane's normal animation run against Unity's.
		float2 vProjectedNormalUv = -m.WorldPosition.yx;
		float2 vBaseNormalUv = g_bWorldSpaceNormals
			? ( vProjectedNormalUv * g_flWorldMetersPerUnit * g_flNormalTiling )
			: ( i.vTextureCoords.xy * g_flNormalTiling );
		// Unity pans that projected UV by (Speed*Time, Speed*Time) inside Panner.shadersubgraph, then multiplies
		// the whole offset by Vector2(1,-1), so the offset travels (+d,-d) in UV space with d reached on EACH
		// axis, not along a unit diagonal: the pan vector is (1,-1), not (0.7071,-0.7071). The old pair made the
		// drift 0.7071x the rate this derivation gives on both axes.
		// Separate, deliberate scale difference that is NOT folded in here: g_flNormalPanSpeed is emitted as
		// _Normal_Pan_Speed * 0.04 (UnityWater.WaterMeshNormalPanSpeedScale), while Unity's Panner multiplies
		// _Normal_Pan_Speed by 0.02, so the shipped pan runs 2x Unity's per-axis rate. Correcting that rescales
		// every water .vmat, so it stays a separate decision instead of being hidden inside this vector.
		float2 vPan = float2( 1.0, -1.0 ) * ( g_flTime * g_flNormalPanSpeed );
		float3 vN1 = DecodeNormal( g_tWaterNormal.Sample( g_sAniso, vBaseNormalUv + vPan ).xyz );
		float3 vN2 = DecodeNormal( g_tWaterNormal.Sample( g_sAniso, vBaseNormalUv * 1.37 - vPan * 0.83 + float2( 0.37, 0.61 ) ).xyz );
		float3 vNormalTs = normalize( float3( ( vN1.xy + vN2.xy ) * 0.5 * g_flNormalMapScaleFactor, 1.0 ) );
		m.Normal = TransformNormal( vNormalTs, i.vNormalWs, i.vTangentUWs, i.vTangentVWs );

		#if ( S_RENDER_BACKFACES )
			if ( !i.face )
				m.Normal = -m.Normal;
		#endif

		// 2. Measure riverbed depth behind the water surface.
		float flSceneDepthNorm = Depth::GetNormalized( i.vPositionSs.xy );
		float flWaterDepth = g_flVeryDeepHeight;
		if ( flSceneDepthNorm > 0.0001 )
		{
			float3 vSceneWs = Depth::GetWorldPosition( i.vPositionSs.xy );
			float flVertical = max( 0.0, m.WorldPosition.z - vSceneWs.z );
			float flRayDist = max( 0.0, distance( vSceneWs, m.WorldPosition ) );
			flWaterDepth = lerp( flRayDist, flVertical, g_flDepthVerticalWeight );
		}

		float flShallowT = saturate( flWaterDepth / max( g_flDeepHeight, 1.0 ) );
		float flDeepT = saturate( ( flWaterDepth - g_flDeepHeight ) / max( g_flVeryDeepHeight - g_flDeepHeight, 1.0 ) );

		float3 vShallowLin = WaterColorToLinear( g_vShallowColor );
		float3 vDeepLin = WaterColorToLinear( g_vDeepColor );
		float3 vVeryDeepLin = WaterColorToLinear( g_vVeryDeepColor );
		float3 vWaterColor = lerp( lerp( vShallowLin, vDeepLin, flShallowT ), vVeryDeepLin, flDeepT );

		float flWaterAlpha = saturate( lerp( g_flShallowsOpacity, g_flBaseOpacity, flShallowT ) * g_flWaterOpacityScale * g_flOpacityScale );

		// Subtle shoreline contact foam where water meets riverbed/banks.
		float3 vFoamAdd = 0.0;
		float flFoamAlpha = 0.0;
		if ( g_flShoreEdgeThickness > 0.001 && g_flShoreEdgeOpacity > 0.001 )
		{
			float flEdgeMask = 1.0 - smoothstep( 0.0, g_flShoreEdgeThickness, flWaterDepth );
			vFoamAdd += WaterColorToLinear( g_vShoreFoamColor ) * ( flEdgeMask * g_flShoreEdgeOpacity );
			flFoamAlpha += flEdgeMask * g_flShoreEdgeOpacity;
		}

		// 3. Optional scrolling river flow / whitewater streak overlay in mesh UV space.
		#if ( S_SCROLLING_OVERLAY )
		{
			float2 vFlowUv = i.vTextureCoords.xy * g_vScrollingTiling - g_vScrollingDirection * g_flTime;
			float3 vFlowSample = g_tScrolling.Sample( g_sAniso, vFlowUv ).rgb;
			float3 vFlowColor = vFlowSample * WaterColorToLinear( g_vScrollingTint ) * g_flScrollingOpacity;
			vFoamAdd += vFlowColor;
			flFoamAlpha += saturate( dot( vFlowColor, float3( 0.299, 0.587, 0.114 ) ) );
		}
		#endif

		// 4. Fresnel and refracted background framebuffer sample.
		float3 vViewDir = CalculatePositionToCameraDirWs( m.WorldPosition );
		float flNdotV = saturate( dot( m.Normal, vViewDir ) );
		float flFresnel = g_bEnableFresnel
			? saturate( ( 0.02037 + ( 1.0 - 0.02037 ) * pow( 1.0 - flNdotV, g_flFresnelPower ) ) * g_flFresnelStrength )
			: 0.0;

		float2 vViewportUv = CalculateViewportUv( i.vPositionSs.xy );
		float2 vNormalOffset = Vector3WsToVs( m.Normal - i.vNormalWs ).xy * float2( 0.1, -0.1 );
		float flRefractMask = saturate( flWaterDepth / max( g_flDeepHeight * 0.25, 4.0 ) );
		float2 vRefractUv = clamp( vViewportUv + vNormalOffset * g_flRefractionStrength * flRefractMask, 0.001, 0.999 );
		float3 vRefraction = g_tFrameBufferCopyTexture.SampleLevel( g_sTrilinearClamp, vRefractUv * g_vFrameBufferCopyInvSizeAndUvScale.zw, 0 ).rgb;

		// 5. Standard scene direct + indirect lighting on water surface.
		float flTotalCoverage = saturate( flWaterAlpha + flFoamAlpha );
		m.Albedo = saturate( vWaterColor + vFoamAdd );
		m.Metalness = 0.0;
		m.Roughness = max( 0.02, g_flRoughness );
		m.AmbientOcclusion = 1.0;
		m.Emission = 0.0;
		m.Opacity = flTotalCoverage;

		LightingTerms_t lightingTerms = InitLightingTerms();
		CombinerInput combinerInput = ShadingModelStandard::MaterialToCombinerInput( m );
		ComputeDirectLighting( lightingTerms, combinerInput );
		CalculateIndirectLighting( lightingTerms, combinerInput );

		float3 vDiffuse = ( lightingTerms.vDiffuse.rgb + lightingTerms.vIndirectDiffuse.rgb ) * combinerInput.vDiffuseColor.rgb;
		float3 vSpecular = lightingTerms.vSpecular.rgb + lightingTerms.vIndirectSpecular.rgb;

		float3 vWaterSurface = vDiffuse * flTotalCoverage * ( 1.0 - flFresnel ) + vSpecular;
		float3 vTransmitted = vRefraction * ( 1.0 - flTotalCoverage ) * ( 1.0 - flFresnel );

		if ( g_bWireframeMode )
			return g_vWireframeColor;

		if ( g_bFogEnabled )
		{
			float3 vScatter = Fog::Apply( m.WorldPosition, m.ScreenPosition.xy, float3( 0.0, 0.0, 0.0 ) );
			float3 vTransmittance = Fog::Apply( m.WorldPosition, m.ScreenPosition.xy, float3( 1.0, 1.0, 1.0 ) ) - vScatter;
			float flFogWeight = saturate( flTotalCoverage + flFresnel * ( 1.0 - flTotalCoverage ) );
			vWaterSurface = vWaterSurface * vTransmittance + vScatter * flFogWeight;
		}

		float4 vOut = float4( vWaterSurface + vTransmitted, 1.0 );
		if ( ToolsVis::WantsToolsVis() )
			return ShadingModelStandard::DoToolsVis( vOut, m, lightingTerms );

		return vOut;
	}
}
