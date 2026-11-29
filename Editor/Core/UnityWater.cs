// Copyright (c) KiteLion Games, LLC. All rights reserved.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace ImportUnityPackage;

/// <summary>
/// Tiered water conversion shared across pond/lake water bodies and fallback water meshes:
/// 1) Water shader graphs route away from opaque-white GlassVmat to translucent water .vmat materials
///    plus companion *.water.vmat assets targeting s&amp;box's Sandbox.WaterBody shader.
/// 2) Flat horizontal pond/lake planes meeting deterministic heuristic checks emit Sandbox.WaterBody
///    components in scene conversion; non-qualifying or tilted segments fall back cleanly to Tier 1.
/// </summary>
public static class UnityWater
{
	// Developer-tweakable heuristic thresholds for promoting flat water meshes to Sandbox.WaterBody.
	public static bool EnableWaterVolumeHeuristic { get; set; } = true;
	public static double WaterVolumeMaxTiltDegrees { get; set; } = 1.0;
	public static double WaterVolumeMaxLocalThicknessMetres { get; set; } = 0.05;
	public static double WaterVolumeMinFootprintMetres { get; set; } = 4.0;
	public static bool WaterVolumeRequireWaterLayer { get; set; } = false;
	public static int WaterVolumeUnityWaterLayer { get; set; } = 4;

	// Developer-tweakable Sandbox.WaterBody component defaults.
	public static double WaterVolumeDefaultDepthInches { get; set; } = 512.0;
	public static double WaterVolumeMinDepthMetres { get; set; } = 2.0;
	public static string WaterVolumeReflections { get; set; } = "ScreenSpace";
	public static string WaterVolumeReflectionEnvironment { get; set; } = "Sky";
	public static bool WaterVolumeEnableWaves { get; set; } = false;
	public static bool WaterVolumeEnableEffects { get; set; } = true;
	public static bool WaterVolumeEnableUnderwater { get; set; } = true;

	// Developer-tweakable shader/material routing and visual mapping scales.
	public static string WaterVolumeShader { get; set; } = "shaders/water.shader";
	public static string WaterMeshFallbackShader { get; set; } = "shaders/complex.shader";
	public static string WaterMeshFallbackAlbedo { get; set; } = "materials/dev/primary_white_color.tga";
	public static double WaterSurfaceOpacityScale { get; set; } = 0.25;
	public static double WaterSurfaceColorScale { get; set; } = 0.5;
	public static double WaterRoughnessScale { get; set; } = 0.35;
	public static double WaterDetailScaleInches { get; set; } = 450.0;
	public static double WaterDetailSpeedScale { get; set; } = 1.0;
	public static double WaterDetailStrengthScale { get; set; } = 2.0;
	public static double WaterRefractionStrength { get; set; } = 2.0;
	public static double WaterFogColorScale { get; set; } = 1.0;
	public static double WaterFogAttenuationInches { get; set; } = 250.0;
	public static double WaterFogDepthCurve { get; set; } = 1.0;
	public static bool WaterFogDistanceEnabled { get; set; } = true;
	public static double WaterFallbackOpacityScale { get; set; } = 0.70;

	/// <summary>True when a Shader Graph asset path resolves to a Water graph (e.g. PNB_Core/Shaders/Water.shadergraph).</summary>
	internal static bool IsWaterShaderGraphPath( string graphPath ) =>
		!string.IsNullOrEmpty( graphPath ) &&
		string.Equals( Path.GetFileName( graphPath ), "Water.shadergraph", StringComparison.OrdinalIgnoreCase );

	/// <summary>True when <paramref name="material"/> is a translucent Shader Graph water material that needs water conversion.</summary>
	internal static bool IsWaterMaterial( UnityMaterial material ) =>
		material != null && material.IsWaterShaderGraph && material.IsTranslucent;

	/// <summary>Deterministic companion *.water.vmat resource path next to <paramref name="baseVmatPath"/>.</summary>
	internal static string CompanionWaterVmatPath( string baseVmatPath ) =>
		baseVmatPath.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase )
			? baseVmatPath[..^5] + ".water.vmat"
			: baseVmatPath + ".water.vmat";

	/// <summary>Synthetic horizontal bounds for Unity built-in primitives usable as water surfaces.</summary>
	internal static UnityModel.Bounds3D PrimitiveBoundsMetres( UnityPrimitives.Shape primitive ) => primitive?.Kind switch
	{
		UnityPrimitives.RenderKind.Plane => new UnityModel.Bounds3D( -5, 5, 0, 0, -5, 5 ),
		UnityPrimitives.RenderKind.Box => new UnityModel.Bounds3D( -0.5, 0.5, -0.5, 0.5, -0.5, 0.5 ),
		_ => null
	};

	/// <summary>
	/// Tier 1 fallback .vmat for non-volume water surfaces (streams, sloped canals, water materials on generic meshes).
	/// Uses non-additive complex.shader translucency with the Unity material's water tint rather than opaque-white GlassVmat.
	/// </summary>
	internal static string ToTranslucentWaterMeshVmat( UnityMaterial material, Func<string, string> resolve )
	{
		var shallow = PickColor( material,
			"_Shallow_Color", "_Water_Shallow_Color", "_Deep_Color", "_Water_Deep_Color", "_BaseColor", "_Color" );
		var normal = material.ResolveTexture( resolve, UnityMaterial.NormalPropertyNames ) ?? "materials/default/default_normal.tga";
		var metal = Math.Clamp( material.Number( "_Metallic", 0 ), 0, 1 );
		var smoothness = Math.Clamp( material.Number( "_Smoothness", material.Number( "_Glossiness", 0.9 ) ), 0, 1 );
		var rough = Math.Clamp( 1.0 - smoothness, 0.02, 1.0 );
		var rawOpacity = material.Number( "_Base_Opacity", material.Number( "_Overall_Alpha", shallow[3] > 0 ? shallow[3] : 0.7 ) );
		var opacity = Math.Clamp( rawOpacity * WaterFallbackOpacityScale, 0.08, 0.95 );
		var normalTiling = Math.Max( 0.05, Math.Abs( material.Number( "_Water_Normal_Tiling", 1.0 ) ) );

		var features = new List<string> { "F_TRANSLUCENT 1" };
		if ( material.IsBackfaces ) features.Add( "F_RENDER_BACKFACES 1" );

		var shader = string.IsNullOrWhiteSpace( WaterMeshFallbackShader ) ? "shaders/complex.shader" : WaterMeshFallbackShader.Trim();
		var albedo = string.IsNullOrWhiteSpace( WaterMeshFallbackAlbedo ) ? "materials/dev/primary_white_color.tga" : WaterMeshFallbackAlbedo.Trim();
		var text = new StringBuilder( "// THIS FILE IS AUTO-GENERATED\n\nLayer0\n{\n	shader " + UnityMaterial.Quote( shader ) + "\n" );
		text.Append( "\n	//---- PBR ----\n" );
		foreach ( var feature in features ) text.Append( '	' ).Append( feature ).Append( '\n' );

		void Section( string name, params (string Key, string Value)[] entries )
		{
			text.Append( $"\n	//---- {name} ----\n" );
			foreach ( var (k, v) in entries ) text.Append( '	' ).Append( k ).Append( ' ' ).Append( v ).Append( '\n' );
		}

		Section( "Ambient Occlusion",
			("g_flAmbientOcclusionDirectDiffuse", UnityMaterial.Quote( UnityMaterial.FormatFloat( 0 ) )),
			("g_flAmbientOcclusionDirectSpecular", UnityMaterial.Quote( UnityMaterial.FormatFloat( 0 ) )),
			("TextureAmbientOcclusion", UnityMaterial.Quote( "materials/default/default_ao.tga" )) );
		// complex.shader converts g_vColorTint via SrgbGammaToLinear in vertex shading, so emit sRGB source channels directly.
		Section( "Color",
			("g_flModelTintAmount", UnityMaterial.Quote( UnityMaterial.FormatFloat( 1 ) )),
			("g_vColorTint", UnityMaterial.Quote( $"[{UnityMaterial.FormatColor( shallow[0] )} {UnityMaterial.FormatColor( shallow[1] )} {UnityMaterial.FormatColor( shallow[2] )} {UnityMaterial.FormatColor( 1 )}]" )),
			("TextureColor", UnityMaterial.Quote( albedo )) );
		Section( "Fade",
			("g_flFadeExponent", UnityMaterial.Quote( UnityMaterial.FormatFloat( 1 ) )) );
		Section( "Fog",
			("g_bFogEnabled", UnityMaterial.Quote( "1" )) );
		Section( "Metalness",
			("g_flMetalness", UnityMaterial.Quote( UnityMaterial.FormatFloat( metal ) )) );
		Section( "Normal",
			("TextureNormal", UnityMaterial.Quote( normal )) );
		Section( "Roughness",
			("TextureRoughness", UnityMaterial.Quote( $"[{UnityMaterial.FormatColor( rough )} {UnityMaterial.FormatColor( rough )} {UnityMaterial.FormatColor( rough )} {UnityMaterial.FormatColor( 0 )}]" )) );
		Section( "Texture Coordinates",
			("g_vTexCoordOffset", UnityMaterial.Quote( "[0.000 0.000]" )),
			("g_vTexCoordScale", UnityMaterial.Quote( $"[{UnityMaterial.FormatFloat( normalTiling )} {UnityMaterial.FormatFloat( normalTiling )}]" )),
			("g_vTexCoordScrollSpeed", UnityMaterial.Quote( "[0.000 0.000]" )) );
		Section( "Translucent",
			("TextureTranslucency", UnityMaterial.Quote( $"[{UnityMaterial.FormatColor( opacity )} {UnityMaterial.FormatColor( opacity )} {UnityMaterial.FormatColor( opacity )} {UnityMaterial.FormatColor( 0 )}]" )) );

		return text.Append( '}' ).ToString();
	}

	/// <summary>
	/// Companion *.water.vmat targeting s&amp;box shaders/water.shader for Sandbox.WaterBody.
	/// Converts Unity sRGB water color properties into linear floats expected by shaders/water.shader.
	/// </summary>
	internal static string ToWaterVolumeVmat( UnityMaterial material, Func<string, string> resolve )
	{
		var shallowSrgb = PickColorOr( material,
			new[] { "_Shallow_Color", "_Water_Shallow_Color", "_Deep_Color", "_Water_Deep_Color", "_BaseColor", "_Color" },
			0.47451, 0.54118, 0.27451 );
		var deepSrgb = PickColorOr( material,
			new[] { "_Very_Deep_Color", "_Water_Very_Deep_Color", "_Deep_Color", "_Water_Deep_Color", "_Shallow_Color" },
			0.14902, 0.20784, 0.12157 );

		var surfaceColor = ToScaledLinear( shallowSrgb, WaterSurfaceColorScale );
		var fogColor = ToScaledLinear( deepSrgb, WaterFogColorScale );

		var normal = material.ResolveTexture( resolve, UnityMaterial.NormalPropertyNames ) ?? "materials/default/default_normal.tga";
		var tiling = Math.Max( 0.001, Math.Abs( material.Number( "_Water_Normal_Tiling", 0.04 ) ) );
		var detailScale = Math.Clamp( WaterDetailScaleInches * (0.04 / tiling), 32.0, 4096.0 );
		var detailSpeed = Math.Clamp( Math.Abs( material.Number( "_Water_Normal_Pan_Speed", 1.0 ) ) * WaterDetailSpeedScale, 0.0, 10.0 );
		var normalIntensity = Math.Max( material.Number( "_Water_Normal_Intensity", 1.0 ), material.Number( "_Normal_Intensity", 1.0 ) );
		var detailStrength = Math.Clamp( normalIntensity * 0.25 * WaterDetailStrengthScale, 0.05, 4.0 );

		var smoothness = Math.Clamp( material.Number( "_Smoothness", material.Number( "_Glossiness", 0.92 ) ), 0.0, 1.0 );
		var roughness = Math.Clamp( (1.0 - smoothness) * WaterRoughnessScale, 0.0, 1.0 );
		var baseOpacity = material.Number( "_Base_Opacity", material.Number( "_Overall_Alpha", 0.941 ) );
		var opacity = Math.Clamp( baseOpacity * WaterSurfaceOpacityScale, 0.0, 0.85 );

		var deepHeightMetres = Math.Clamp( material.Number( "_Deep_Height", material.Number( "_Depth_Height", 2.34 ) ), 0.05, 50.0 );
		var fogDepthEnd = Math.Clamp( deepHeightMetres * UnityPrefabExport.UnitsPerMetre, 4.0, 4096.0 );
		var attenuation = Math.Clamp( WaterFogAttenuationInches, 1.0, 4096.0 );
		var curve = Math.Clamp( WaterFogDepthCurve, 0.1, 4.0 );
		var refraction = Math.Clamp( WaterRefractionStrength, 0.0, 10.0 );

		var shader = string.IsNullOrWhiteSpace( WaterVolumeShader ) ? "shaders/water.shader" : WaterVolumeShader.Trim();
		var text = new StringBuilder( "// THIS FILE IS AUTO-GENERATED\n\nLayer0\n{\n	shader " + UnityMaterial.Quote( shader ) + "\n" );
		text.Append( "\n	//---- Caustics ----\n	F_CAUSTICS 0\n" );

		void Section( string name, params (string Key, string Value)[] entries )
		{
			text.Append( $"\n	//---- {name} ----\n" );
			foreach ( var (k, v) in entries ) text.Append( '	' ).Append( k ).Append( ' ' ).Append( v ).Append( '\n' );
		}

		string Color4( double[] rgb ) => UnityMaterial.Quote( $"[{UnityMaterial.FormatColor( rgb[0] )} {UnityMaterial.FormatColor( rgb[1] )} {UnityMaterial.FormatColor( rgb[2] )} {UnityMaterial.FormatColor( 0 )}]" );

		Section( "Detail",
			("DetailNormal", UnityMaterial.Quote( normal )),
			("DetailScale", UnityMaterial.Quote( UnityMaterial.FormatFloat( detailScale ) )),
			("DetailSpeed", UnityMaterial.Quote( UnityMaterial.FormatFloat( detailSpeed ) )),
			("DetailStrength", UnityMaterial.Quote( UnityMaterial.FormatFloat( detailStrength ) )) );
		Section( "Fog",
			("g_bFogEnabled", UnityMaterial.Quote( "1" )) );
		Section( "Refraction",
			("RefractionStrength", UnityMaterial.Quote( UnityMaterial.FormatFloat( refraction ) )) );
		Section( "Surface",
			("g_fRoughness", UnityMaterial.Quote( UnityMaterial.FormatFloat( roughness ) )),
			("Opacity", UnityMaterial.Quote( UnityMaterial.FormatFloat( opacity ) )),
			("SurfaceColor", Color4( surfaceColor )) );
		Section( "Through-Surface Fog",
			("WaterFogAttenuationDistance", UnityMaterial.Quote( UnityMaterial.FormatFloat( attenuation ) )),
			("WaterFogColor", Color4( fogColor )),
			("WaterFogDepthCurve", UnityMaterial.Quote( UnityMaterial.FormatFloat( curve ) )),
			("WaterFogDepthRange", UnityMaterial.Quote( $"[0.000 {UnityMaterial.FormatFloat( fogDepthEnd )}]" )),
			("WaterFogDistance", UnityMaterial.Quote( WaterFogDistanceEnabled ? "1" : "0" )) );
		Section( "Underside",
			("UndersideColor", Color4( fogColor )),
			("UndersideOpacity", UnityMaterial.Quote( "0.000" )) );

		return text.Append( '}' ).ToString();
	}

	/// <summary>
	/// Evaluates the deterministic Tier 3 heuristic for a single-mesh water object in scene conversion and,
	/// when qualified, constructs the Sandbox.WaterBody component plus adjusted local position and scale.
	/// </summary>
	internal static bool TryBuildWaterVolume(
		Guid componentId,
		bool enabled,
		int unityLayer,
		UnityMaterial material,
		string waterVmatPath,
		UnityModel.Bounds3D localBoundsMetres,
		UnityPrefabExport.UnityTransform worldUnity,
		UnityPrefabExport.UnityTransform emittedLocalUnity,
		out JsonObject waterBodyComponent,
		out UnityPrefabExport.UnityTransform adjustedSboxTransform,
		out string reason )
	{
		waterBodyComponent = null;
		adjustedSboxTransform = null;
		reason = null;

		if ( !EnableWaterVolumeHeuristic ) { reason = "disabled"; return false; }
		if ( string.IsNullOrEmpty( waterVmatPath ) || localBoundsMetres == null ) { reason = "missing water material or bounds"; return false; }

		var isWaterMaterial = IsWaterMaterial( material );
		var isWaterLayer = unityLayer == WaterVolumeUnityWaterLayer;
		if ( WaterVolumeRequireWaterLayer && !isWaterLayer ) { reason = $"layer {unityLayer} != {WaterVolumeUnityWaterLayer}"; return false; }
		if ( !isWaterMaterial && !isWaterLayer ) { reason = "neither a water material nor Unity water layer"; return false; }

		if ( localBoundsMetres.SizeY > WaterVolumeMaxLocalThicknessMetres )
		{
			reason = $"local thickness {localBoundsMetres.SizeY:0.###}m > {WaterVolumeMaxLocalThicknessMetres:0.###}m";
			return false;
		}
		if ( localBoundsMetres.SizeX <= 0 || localBoundsMetres.SizeZ <= 0 )
		{
			reason = "zero horizontal extent";
			return false;
		}

		// Local +Y normal rotated to Unity world space must point upward within WaterVolumeMaxTiltDegrees.
		var worldUp = Normalize( Rotate( worldUnity.Rotation, new[] { 0.0, 1.0, 0.0 } ) );
		var cosTilt = Math.Clamp( worldUp[1], -1.0, 1.0 );
		var tiltDegrees = Math.Acos( cosTilt ) * (180.0 / Math.PI);
		if ( tiltDegrees > WaterVolumeMaxTiltDegrees )
		{
			reason = $"tilt {tiltDegrees:0.##} deg > {WaterVolumeMaxTiltDegrees:0.##} deg";
			return false;
		}

		var worldSizeX = localBoundsMetres.SizeX * Math.Abs( worldUnity.Scale[0] );
		var worldSizeZ = localBoundsMetres.SizeZ * Math.Abs( worldUnity.Scale[2] );
		if ( worldSizeX < WaterVolumeMinFootprintMetres || worldSizeZ < WaterVolumeMinFootprintMetres )
		{
			reason = $"footprint {worldSizeX:0.##}m x {worldSizeZ:0.##}m < {WaterVolumeMinFootprintMetres:0.##}m";
			return false;
		}

		// Shift the WaterBody origin to the local top-center of the plane mesh so off-center meshes align accurately.
		var localCenterUnity = new[] { localBoundsMetres.CenterX, localBoundsMetres.MaxY, localBoundsMetres.CenterZ };
		var localWithCenter = UnityPrefabExport.Compose(
			emittedLocalUnity,
			new UnityPrefabExport.UnityTransform( localCenterUnity, new[] { 0.0, 0.0, 0.0, 1.0 }, new[] { 1.0, 1.0, 1.0 } ) );
		adjustedSboxTransform = UnityPrefabExport.ToSbox( localWithCenter );

		// WaterBody rejects any zero WorldScale axis; enforce positive Z scale matching non-degenerate depth.
		var scaleZ = Math.Abs( adjustedSboxTransform.Scale[2] ) > 1e-4 ? adjustedSboxTransform.Scale[2] : 1.0;
		if ( Math.Abs( adjustedSboxTransform.Scale[2] ) <= 1e-4 )
		{
			var fixedScale = (double[])adjustedSboxTransform.Scale.Clone();
			fixedScale[2] = scaleZ;
			adjustedSboxTransform = new UnityPrefabExport.UnityTransform( adjustedSboxTransform.Position, adjustedSboxTransform.Rotation, fixedScale );
		}

		// Unity (x, y, z) maps to s&box (z, -x, y), so Size.x tracks Unity Z and Size.y tracks Unity X.
		var sizeXInches = (float)Math.Clamp( localBoundsMetres.SizeZ * UnityPrefabExport.UnitsPerMetre, 1.0, 131072.0 );
		var sizeYInches = (float)Math.Clamp( localBoundsMetres.SizeX * UnityPrefabExport.UnitsPerMetre, 1.0, 131072.0 );

		double targetWorldDepthInches = WaterVolumeDefaultDepthInches;
		if ( material != null && material.Numbers.TryGetValue( "_Very_Deep_Height", out var veryDeepMetres ) && veryDeepMetres > 0 && double.IsFinite( veryDeepMetres ) )
			targetWorldDepthInches = Math.Max( WaterVolumeMinDepthMetres, veryDeepMetres ) * UnityPrefabExport.UnitsPerMetre;
		var worldScaleY = Math.Max( 1e-3, Math.Abs( worldUnity.Scale[1] ) );
		var localDepthInches = (float)Math.Clamp( targetWorldDepthInches / worldScaleY, 1.0, 16384.0 );

		var deepSrgb = PickColorOr( material,
			new[] { "_Very_Deep_Color", "_Water_Very_Deep_Color", "_Deep_Color", "_Water_Deep_Color", "_Shallow_Color" },
			0.14902, 0.20784, 0.12157 );
		var underwaterFog = ToScaledLinear( deepSrgb, WaterFogColorScale );
		var underwaterFogStr = string.Join( ",", underwaterFog.Select( v => Math.Round( v, 5 ).ToString( CultureInfo.InvariantCulture ) ).Append( "1" ) );

		var reflections = string.IsNullOrWhiteSpace( WaterVolumeReflections ) ? "ScreenSpace" : WaterVolumeReflections.Trim();
		var reflectionEnv = string.IsNullOrWhiteSpace( WaterVolumeReflectionEnvironment ) ? "Sky" : WaterVolumeReflectionEnvironment.Trim();

		waterBodyComponent = UnitySceneExport.Component( "Sandbox.WaterBody", componentId, enabled, new()
		{
			["Depth"] = JsonValue.Create( localDepthInches ),
			["DetailTimeOffset"] = 0,
			["DetailTimeSpeed"] = 1,
			["Effects"] = WaterVolumeEnableEffects,
			["Material"] = waterVmatPath,
			["Ocean"] = false,
			["OverrideUnderwaterFogColor"] = true,
			["ReflectionEnvironment"] = reflectionEnv,
			["ReflectionEnvmap"] = null,
			["Reflections"] = reflections,
			["Size"] = $"{sizeXInches.ToString( "R", CultureInfo.InvariantCulture )},{sizeYInches.ToString( "R", CultureInfo.InvariantCulture )}",
			["Underwater"] = WaterVolumeEnableUnderwater,
			["UnderwaterBlur"] = 0.5f,
			["UnderwaterColorGrade"] = 0.5f,
			["UnderwaterDistortion"] = 1,
			["UnderwaterDistortionSpeed"] = 1,
			["UnderwaterDistortionTimeOffset"] = 0,
			["UnderwaterFogAttenuationDistance"] = 128,
			["UnderwaterFogColor"] = underwaterFogStr,
			["UnderwaterFogMaximumOpacity"] = 1,
			["UnderwaterFogNearDistance"] = 0,
			["UnderwaterParticleColor"] = "0.55,0.62,0.58,1",
			["UnderwaterParticleDensity"] = 4,
			["UnderwaterParticleDriftSpeed"] = 1.5f,
			["UnderwaterParticleSizeRange"] = "0.325,0.975",
			["UnderwaterParticleTimeOffset"] = 0,
			["UnderwaterVignette"] = 0.5f,
			["WaveDirection"] = 0,
			["WaveHeight"] = 24,
			["WaveLength"] = 600,
			["Waves"] = WaterVolumeEnableWaves,
			["WaveSpeed"] = 1,
			["WaveSteepness"] = 0.5f,
			["WaveTimeOffset"] = 0,
			["WaveWidth"] = 1200,
		} );

		return true;
	}

	static double[] PickColor( UnityMaterial material, params string[] names ) =>
		PickColorOr( material, names, 0.25, 0.45, 0.35 );

	static double[] PickColorOr( UnityMaterial material, string[] names, double fallbackR, double fallbackG, double fallbackB )
	{
		if ( material != null )
		{
			foreach ( var n in names )
			{
				if ( material.Colors.TryGetValue( n, out var c ) && c.Length >= 3 )
					return new[] { c[0], c[1], c[2], c.Length >= 4 ? c[3] : 1.0 };
			}
		}
		return new[] { fallbackR, fallbackG, fallbackB, 1.0 };
	}

	static double[] ToScaledLinear( double[] srgb, double scale ) => new[]
	{
		Math.Clamp( UnitySceneExport.ToLinear( Math.Clamp( srgb[0], 0, 1 ) ) * scale, 0.0, 1.0 ),
		Math.Clamp( UnitySceneExport.ToLinear( Math.Clamp( srgb[1], 0, 1 ) ) * scale, 0.0, 1.0 ),
		Math.Clamp( UnitySceneExport.ToLinear( Math.Clamp( srgb[2], 0, 1 ) ) * scale, 0.0, 1.0 ),
	};

	static double[] Rotate( double[] q, double[] v )
	{
		var t = new[] { 2 * (q[1] * v[2] - q[2] * v[1]), 2 * (q[2] * v[0] - q[0] * v[2]), 2 * (q[0] * v[1] - q[1] * v[0]) };
		return new[]
		{
			v[0] + q[3] * t[0] + (q[1] * t[2] - q[2] * t[1]),
			v[1] + q[3] * t[1] + (q[2] * t[0] - q[0] * t[2]),
			v[2] + q[3] * t[2] + (q[0] * t[1] - q[1] * t[0]),
		};
	}

	static double[] Normalize( double[] v )
	{
		var len = Math.Sqrt( v[0] * v[0] + v[1] * v[1] + v[2] * v[2] );
		return len > 1e-8 ? new[] { v[0] / len, v[1] / len, v[2] / len } : new[] { 0.0, 1.0, 0.0 };
	}
}
