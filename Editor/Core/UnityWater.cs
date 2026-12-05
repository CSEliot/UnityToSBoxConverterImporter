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
/// Tiered water conversion shared across pond/lake water bodies and non-volume river/stream meshes:
/// 1) Water shader graphs route away from opaque-white GlassVmat to dedicated water_surface.shader .vmat
///    materials (depth absorption, refraction, scrolling normals, and optional river flow/foam streaks)
///    plus companion *.water.vmat assets targeting s&amp;box's Sandbox.WaterBody shader.
/// 2) Flat horizontal pond/lake planes meeting deterministic heuristic checks emit Sandbox.WaterBody
///    components in scene conversion; non-qualifying or tilted river segments fall back cleanly to Tier 1.
/// </summary>
/// <remarks>
/// MEASURED BEHAVIOUR OF THE VOLUME ROUTE (task 48.3, task_journal/20-lighting-measured.md). Recorded as
/// measurement, NOT as a final verdict and NOT as a routing recommendation - both are the Director's calls.
/// The lift on an imported water body is the scene's exposure and tone curve applied to a faithful albedo,
/// not a wrong value this converter emits: the transfer is linear (L = slope * (SurfaceColor * opacity) +
/// floor, slope 3.13/2.72/4.25) with a specular floor near 50 that survives at albedo zero, below Unity's
/// 100.9. Reaching the Unity band numerically therefore needs an invented ~0.33x exposure derate, which this
/// code does not apply. The refraction composite being flat at opacity 0 (ablation B5, teal field) was later
/// explained in source (task_journal/23-bed-revealed.md, 24-fog-mechanism.md): the captured bed IS present, and
/// our own emitted through-surface fog overwrote it before composite - the engine's distance term we switched on
/// over an engine that ships it off, plus a height range that saturated to 1 over the whole bed. ToWaterVolumeVmat
/// now emits WaterFogDistance 0 and a _Very_Deep_Height range end, so that conclusion does not stand. What the
/// measurements cannot do is decide what the importer should ship for qualifying water. The Director ruled on
/// 2026-12-05 ("close enough to unity for now") and this shipped state reflects that ruling; the residual gap
/// (surface ripples, refraction distortion, caustics, cool channel balance) is recorded as known, not open.
/// </remarks>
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

	// Developer-tweakable shader/material routing and visual mapping scales for WaterVolume (*.water.vmat).
	public static string WaterVolumeShader { get; set; } = "shaders/water.shader";

	// Which authored Unity palette feeds the body/fog/underside colours (see ResolveBodyRamp).
	// "Depth"   - the near-depth ramp _Shallow_Color -> _Deep_Color -> _Very_Deep_Color. This is the ramp
	//             Synty's PNB_Core/Shaders/Water.shadergraph actually declares and wires into
	//             SurfaceDescription.BaseColor (verified by an edge trace of the .shadergraph).
	// "Distant" - the near/far/distant ramp _Water_Near_Color -> _Water_Far_Color -> _Distant_Water_Color
	//             blended by _Water_Near_Far_Balance, for graphs that declare that palette.
	public static string WaterBodyPaletteSource { get; set; } = "Depth";

	// Colour/opacity scales are 1.0 by default; the authors' colours are fed through unchanged. Opacity is the
	// exception on the volume path: it is the derived Unity alpha scaled by WaterVolumeSurfaceCoverageScale
	// below, because the engine treats that scalar as bed COVERAGE rather than as one sample of Unity's
	// per-pixel blend. The former 0.5 colour and 0.25 opacity scales were invented (no Unity source) and are
	// removable here.
	public static double WaterSurfaceOpacityScale { get; set; } = 1.0;
	public static double WaterSurfaceColorScale { get; set; } = 1.0;
	// LOOK TUNABLE, NOT A DERIVATION (task 48.3, task_journal/27-surface-sweep.md). The derived Unity alpha
	// is a PER-PIXEL depth ramp that alpha-blends over the scene; Sandbox.WaterBody takes Opacity as ONE scalar
	// and water.shader:275 turns it into straight COVERAGE - "transmission = 1 - Opacity" - so the captured bed
	// reaches the frame multiplied by (1 - Opacity). Measured on the live body at one camera pose, with the fog
	// already off and everything else fixed (patch std / span as the bed-contrast read):
	//   Opacity 0.768 (derived)  std 2.9  span 6.3   - flat opaque sheet, no bed
	//   Opacity 0.768, SurfaceColor x0.5  std 4.1  span 9.0  - still no bed: brightness is not the lever
	//   Opacity 0.768, g_fRoughness 0.6  std 4.4  span 11.5 - still no bed: specular is not the lever
	//   Opacity 0.300 open std 10.9 span 25.1;  0.150 open std 14.8 span 34.9;  0.000 std 20.6 span 49.9
	//   Unity reference (same camera)     std 18.4 span 43.0
	// i.e. the bed's contrast through the surface is about (1 - Opacity) x the open-bed contrast, so the
	// derived 0.768 removes ~77 percent of it. This scale maps the derived alpha onto the engine's coverage
	// term; it has NO Unity source (Unity authors no such scale) and it is not derived from the .mat - the
	// Director judges the look. 0.2 -> 0.1536 for Water_Lake. The sweep's closest numeric match to Unity's
	// std 18.35 is opacity 0.0 (std 20.6), not 0.15; 0.2 was chosen as a lower bound that still shows the bed
	// rather than as a fitted value.
	public static double WaterVolumeSurfaceCoverageScale { get; set; } = 0.2;
	// NEW MAPPING: _Distant_Water_Intensity multiplier when the distant palette is selected.
	public static double WaterDistantIntensityScale { get; set; } = 1.0;
	public static double WaterRoughnessScale { get; set; } = 0.35;
	public static double WaterDetailScaleInches { get; set; } = 450.0;
	public static double WaterDetailSpeedScale { get; set; } = 1.0;
	public static double WaterDetailStrengthScale { get; set; } = 2.0;
	public static double WaterRefractionStrength { get; set; } = 2.0;
	public static double WaterFogColorScale { get; set; } = 1.0;
	// Distance fog has NO Unity source: Water.shadergraph authors no distance/depth-from-surface fog at all,
	// and the engine ships WaterFogDistance < Default(0) > OFF (water.shader:215). The converter used to switch
	// it on, which alone put ~0.75 opacity over the pond (attenuation over the view distance). Measured
	// (task_journal/26-reference-comparison.md): it was the dominant cause of the PALE MILKY LIFT, not of the
	// flatness - with distance fog already off the plate was still flat, and journal 27 isolated opacity as the
	// lever. Emit the engine default. The property is kept so an A/B can re-enable it.
	public static bool WaterFogDistanceEnabled { get; set; } = false;
	// Inert while WaterFogDistance is off (Fog.cs only builds the distance term when the bool is set). 128 is the
	// ENGINE default (water.shader:216); the former 250 had no source in Unity or in the engine.
	public static double WaterFogAttenuationInches { get; set; } = 128.0;
	public static double WaterFogDepthCurve { get; set; } = 1.0;

	// Developer-tweakable routing and NEW MAPPING scales for non-volume water meshes (rivers/streams/canals).
	public static string WaterSurfaceShader { get; set; } = "shaders/water_surface.shader";
	public static double WaterMeshOpacityScale { get; set; } = 0.75;
	public static double WaterMeshDepthVerticalWeight { get; set; } = 0.65;
	// Water.shadergraph remaps _Normal_Tiling through [0..1] -> [0..0.04] cycles/metre.
	public static double WaterMeshNormalTilingScale { get; set; } = 0.04;
	public static double WaterMeshNormalPanSpeedScale { get; set; } = 0.04;
	public static double WaterMeshNormalIntensityScale { get; set; } = 1.0;
	public static bool WaterMeshWorldSpaceNormals { get; set; } = true;
	public static double WaterMeshRefractionStrength { get; set; } = 0.25;
	public static double WaterMeshFresnelStrength { get; set; } = 0.65;
	public static double WaterMeshShoreEdgeOpacityScale { get; set; } = 0.60;
	public static double WaterMeshScrollingOpacityScale { get; set; } = 1.0;
	public static double WaterMeshScrollingSpeedScale { get; set; } = 1.0;
	public static bool WaterMeshColorUniformsAreSrgb { get; set; } = true;

	/// <summary>
	/// Shared extracted Unity Water.shadergraph material parameters reused by both WaterVolume and WaterSurface emitters.
	/// <see cref="ShallowSrgb"/>/<see cref="DeepSrgb"/>/<see cref="VeryDeepSrgb"/> are the RESOLVED body ramp from
	/// <see cref="ResolveBodyRamp"/> (near-depth palette by default, near/far/distant when selected and present);
	/// the Water*/Distant* fields are the raw near/far/distant reads kept for reporting and for that opt-in path.
	/// </summary>
	internal sealed record WaterProfile(
		double[] ShallowSrgb,
		double[] DeepSrgb,
		double[] VeryDeepSrgb,
		double[] WaterNearSrgb,
		double[] WaterFarSrgb,
		double[] DistantWaterSrgb,
		double WaterNearFarBalance,
		double WaterDistanceMultiplier,
		double WaterDistancePower,
		double DistantWaterIntensity,
		bool HasDistantWaterPalette,
		double[] ShoreFoamSrgb,
		string NormalTexture,
		double NormalTiling,
		double WaterNormalTiling,
		double NormalIntensity,
		double NormalPanSpeed,
		double WaterNormalPanSpeed,
		double Smoothness,
		double ShallowsOpacity,
		double BaseOpacity,
		double WaterDepthMetres,
		double DepthVisibilityMetres,
		double DeepHeightMetres,
		double VeryDeepHeightMetres,
		double ShoreEdgeThicknessMetres,
		double ShoreEdgeOpacity,
		bool EnableFresnel,
		double FresnelPower,
		bool EnableScrolling,
		string ScrollingTexture,
		double ScrollingOpacity,
		double[] ScrollingDirection,
		double[] ScrollingTiling,
		double[] ScrollingTintSrgb );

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

	/// <summary>Extracts all shared Water.shadergraph properties once for both volume and mesh water emitters (DRY).</summary>
	internal static WaterProfile ExtractProfile( UnityMaterial material, Func<string, string> resolve )
	{
		var bodyRamp = ResolveBodyRamp( material );
		var shallowSrgb = bodyRamp.Shallow;
		var deepSrgb = bodyRamp.Deep;
		var veryDeepSrgb = bodyRamp.VeryDeep;

		// Raw near/far/distant palette. Present in Synty's Water_Lake/Water_Stream/Water_Mat_Basic .mat files but
		// declared by no Water graph, so it is dead serialized data unless WaterBodyPaletteSource selects it.
		var waterNearSrgb = PickColorOr( material, new[] { "_Water_Near_Color" }, shallowSrgb[0], shallowSrgb[1], shallowSrgb[2] );
		var waterFarSrgb = PickColorOr( material, new[] { "_Water_Far_Color" }, deepSrgb[0], deepSrgb[1], deepSrgb[2] );
		var distantWaterSrgb = PickColorOr( material, new[] { "_Distant_Water_Color" }, veryDeepSrgb[0], veryDeepSrgb[1], veryDeepSrgb[2] );
		var waterNearFarBalance = Math.Clamp( material.Number( "_Water_Near_Far_Balance", 0.0 ), 0.0, 1.0 );
		var waterDistanceMultiplier = Math.Max( 0.0, material.Number( "_Distance_multiplier", 1.0 ) );
		var waterDistancePower = Math.Max( 0.0, material.Number( "_Distance_power", 1.0 ) );
		var distantWaterIntensity = Math.Max( 0.0, material.Number( "_Distant_Water_Intensity", 1.0 ) );

		var shoreFoamSrgb = PickColorOr( material,
			new[] { "_Shore_Foam_Color_Tint", "_Foam_Color", "_Shore_Wave_Color_Tint" },
			0.61711, 0.69811, 0.56310 );

		var normalTexture = material.ResolveTexture( resolve, UnityMaterial.NormalPropertyNames ) ?? "materials/default/default_normal.tga";
		var normalTiling = Math.Max( 0.001, Math.Abs( material.Number( "_Normal_Tiling", material.Number( "_Water_Normal_Tiling", 5.0 ) ) ) );
		var waterNormalTiling = Math.Max( 0.001, Math.Abs( material.Number( "_Water_Normal_Tiling", 0.04 ) ) );
		var normalIntensity = material.Numbers.ContainsKey( "_Normal_Intensity" )
			? Math.Max( 0.0, material.Number( "_Normal_Intensity", 0.152 ) )
			: Math.Max( 0.0, material.Number( "_Water_Normal_Intensity", 1.0 ) );
		var normalPanSpeed = Math.Abs( material.Number( "_Normal_Pan_Speed", 1.0 ) );
		var waterNormalPanSpeed = Math.Abs( material.Number( "_Water_Normal_Pan_Speed", 1.0 ) );

		var smoothness = Math.Clamp( material.Number( "_Smoothness", material.Number( "_Glossiness", 0.776 ) ), 0.0, 1.0 );
		var shallowsOpacity = Math.Clamp( material.Number( "_Shallows_Opacity", 0.819 ), 0.0, 1.0 );
		var baseOpacity = Math.Clamp( material.Number( "_Base_Opacity", material.Number( "_Overall_Alpha", 0.941 ) ), 0.0, 1.0 );
		// The graph's fragment alpha is a depth ramp, not a constant: it lerps _Shallows_Opacity -> 1 over the
		// water thickness measured by the DepthFade subgraph, i.e. it needs the authored depth and its divisor.
		var waterDepthMetres = Math.Clamp( material.Number( "_Water_Depth", 0.0 ), 0.0, 50.0 );
		var depthVisibilityMetres = Math.Clamp( material.Number( "_Depth_Visiblity", material.Number( "_Depth_Visibility", 15.0 ) ), 0.05, 1000.0 );
		var deepHeightMetres = Math.Clamp( material.Number( "_Deep_Height", material.Number( "_Depth_Height", 2.34 ) ), 0.05, 50.0 );
		var veryDeepHeightMetres = Math.Clamp( material.Number( "_Very_Deep_Height", 5.85 ), deepHeightMetres + 0.05, 100.0 );

		var shoreEdgeThicknessMetres = Math.Max( 0.0, material.Number( "_Shore_Edge_Thickness", 0.233 ) );
		var shoreEdgeOpacity = Math.Clamp( material.Number( "_Shore_Edge_Opacity", 0.429 ), 0.0, 1.0 );
		var enableFresnel = material.Number( "_Enable_Fresnel", 1.0 ) != 0;
		var fresnelPower = Math.Clamp( material.Number( "_Fresnel_Power", 1.59 ), 0.2, 8.0 );

		var enableScrolling = material.Number( "_Enable_Top_Scrolling_Texture", 0.0 ) != 0;
		var scrollingTexture = enableScrolling ? material.ResolveTexture( resolve, "_Scrolling_Texture" ) : null;
		var scrollingOpacity = Math.Max( 0.0, material.Number( "_Scrolling_Texture_Opacity", 0.098 ) );
		var scrollingDir = PickVec2( material, "_Scrolling_Texture_Direction", 0.03, 0.22 );
		var scrollingTiling = PickVec2( material, "_Scrolling_Texture_Tiling", 1.28, 2.95 );
		var scrollingTint = PickColorOr( material, new[] { "_Scrolling_Texture_Tint", "_Top_Scroll_Color" }, 1.0, 1.0, 1.0 );

		return new WaterProfile(
			shallowSrgb, deepSrgb, veryDeepSrgb,
			waterNearSrgb, waterFarSrgb, distantWaterSrgb,
			waterNearFarBalance, waterDistanceMultiplier, waterDistancePower, distantWaterIntensity,
			UsesDistantWaterPalette( material ),
			shoreFoamSrgb,
			normalTexture, normalTiling, waterNormalTiling, normalIntensity, normalPanSpeed, waterNormalPanSpeed,
			smoothness, shallowsOpacity, baseOpacity,
			waterDepthMetres, depthVisibilityMetres,
			deepHeightMetres, veryDeepHeightMetres,
			shoreEdgeThicknessMetres, shoreEdgeOpacity,
			enableFresnel, fresnelPower,
			enableScrolling && scrollingTexture != null, scrollingTexture, scrollingOpacity, scrollingDir, scrollingTiling, scrollingTint );
	}

	/// <summary>
	/// Tier 1 water surface .vmat for non-volume water meshes (sloped/curved rivers, streams, canals, generic planes).
	/// Targets WaterSurfaceShader (shaders/water_surface.shader) with depth-based shallow/deep absorption,
	/// background refraction, scrolling normals, and optional top scrolling flow/foam streaks.
	/// </summary>
	internal static string ToWaterSurfaceVmat( UnityMaterial material, Func<string, string> resolve )
	{
		var p = ExtractProfile( material, resolve );
		var shader = string.IsNullOrWhiteSpace( WaterSurfaceShader ) ? "shaders/water_surface.shader" : WaterSurfaceShader.Trim();
		var features = new List<string>();
		if ( material.IsBackfaces ) features.Add( "F_RENDER_BACKFACES 1" );
		if ( p.EnableScrolling ) features.Add( "F_SCROLLING_OVERLAY 1" );

		var metresToInches = UnityPrefabExport.UnitsPerMetre;
		var deepHeightInches = Math.Clamp( p.DeepHeightMetres * metresToInches, 1.0, 4096.0 );
		var veryDeepHeightInches = Math.Clamp( p.VeryDeepHeightMetres * metresToInches, deepHeightInches + 1.0, 8192.0 );
		var shoreEdgeInches = Math.Clamp( p.ShoreEdgeThicknessMetres * metresToInches, 0.0, 256.0 );
		var shoreEdgeOpacity = Math.Clamp( p.ShoreEdgeOpacity * WaterMeshShoreEdgeOpacityScale, 0.0, 1.0 );

		var normalTiling = Math.Clamp( p.NormalTiling * WaterMeshNormalTilingScale, 0.001, 20.0 );
		var normalPanSpeed = Math.Clamp( p.NormalPanSpeed * WaterMeshNormalPanSpeedScale, 0.0, 5.0 );
		var normalScale = Math.Clamp( p.NormalIntensity * WaterMeshNormalIntensityScale, 0.0, 2.0 );
		var roughness = Math.Clamp( 1.0 - p.Smoothness, 0.01, 1.0 );

		var text = new StringBuilder( "// THIS FILE IS AUTO-GENERATED\n\nLayer0\n{\n	shader " + UnityMaterial.Quote( shader ) + "\n" );
		if ( features.Count > 0 )
		{
			text.Append( "\n	//---- Rendering ----\n" );
			foreach ( var feature in features ) text.Append( '	' ).Append( feature ).Append( '\n' );
		}

		void Section( string name, params (string Key, string Value)[] entries )
		{
			text.Append( $"\n	//---- {name} ----\n" );
			foreach ( var (k, v) in entries ) text.Append( '	' ).Append( k ).Append( ' ' ).Append( v ).Append( '\n' );
		}

		string Color3( double[] rgb ) => UnityMaterial.Quote( $"[{UnityMaterial.FormatColor( rgb[0] )} {UnityMaterial.FormatColor( rgb[1] )} {UnityMaterial.FormatColor( rgb[2] )}]" );
		string Vec2( double x, double y ) => UnityMaterial.Quote( $"[{UnityMaterial.FormatFloat( x )} {UnityMaterial.FormatFloat( y )}]" );

		Section( "Depth",
			("g_flDeepHeight", UnityMaterial.Quote( UnityMaterial.FormatFloat( deepHeightInches ) )),
			("g_flDepthVerticalWeight", UnityMaterial.Quote( UnityMaterial.FormatFloat( WaterMeshDepthVerticalWeight ) )),
			("g_flShoreEdgeOpacity", UnityMaterial.Quote( UnityMaterial.FormatFloat( shoreEdgeOpacity ) )),
			("g_flShoreEdgeThickness", UnityMaterial.Quote( UnityMaterial.FormatFloat( shoreEdgeInches ) )),
			("g_flVeryDeepHeight", UnityMaterial.Quote( UnityMaterial.FormatFloat( veryDeepHeightInches ) )),
			("g_vShoreFoamColor", Color3( p.ShoreFoamSrgb )) );

		if ( p.EnableScrolling )
		{
			Section( "Flow",
				("g_flScrollingOpacity", UnityMaterial.Quote( UnityMaterial.FormatFloat( Math.Clamp( p.ScrollingOpacity * WaterMeshScrollingOpacityScale, 0.0, 2.0 ) ) )),
				("g_vScrollingDirection", Vec2( p.ScrollingDirection[0] * WaterMeshScrollingSpeedScale, p.ScrollingDirection[1] * WaterMeshScrollingSpeedScale )),
				("g_vScrollingTiling", Vec2( p.ScrollingTiling[0], p.ScrollingTiling[1] )),
				("g_vScrollingTint", Color3( p.ScrollingTintSrgb )),
				("TextureScrolling", UnityMaterial.Quote( p.ScrollingTexture )) );
		}

		Section( "Fog",
			("g_bFogEnabled", UnityMaterial.Quote( "1" )) );

		Section( "Normal",
			("g_bWorldSpaceNormals", UnityMaterial.Quote( WaterMeshWorldSpaceNormals ? "1" : "0" )),
			("g_flNormalMapScaleFactor", UnityMaterial.Quote( UnityMaterial.FormatFloat( normalScale ) )),
			("g_flNormalPanSpeed", UnityMaterial.Quote( UnityMaterial.FormatFloat( normalPanSpeed ) )),
			("g_flNormalTiling", UnityMaterial.Quote( UnityMaterial.FormatFloat( normalTiling ) )),
			("g_flWorldMetersPerUnit", UnityMaterial.Quote( "0.0254" )),
			("TextureNormal", UnityMaterial.Quote( p.NormalTexture )) );

		Section( "Surface",
			("g_bEnableFresnel", UnityMaterial.Quote( p.EnableFresnel ? "1" : "0" )),
			("g_flFresnelPower", UnityMaterial.Quote( UnityMaterial.FormatFloat( p.FresnelPower ) )),
			("g_flFresnelStrength", UnityMaterial.Quote( UnityMaterial.FormatFloat( WaterMeshFresnelStrength ) )),
			("g_flRefractionStrength", UnityMaterial.Quote( UnityMaterial.FormatFloat( WaterMeshRefractionStrength ) )),
			("g_flRoughness", UnityMaterial.Quote( UnityMaterial.FormatFloat( roughness ) )) );

		Section( "Water Color",
			("g_bColorUniformsAreSrgb", UnityMaterial.Quote( WaterMeshColorUniformsAreSrgb ? "1" : "0" )),
			("g_flBaseOpacity", UnityMaterial.Quote( UnityMaterial.FormatFloat( p.BaseOpacity ) )),
			("g_flShallowsOpacity", UnityMaterial.Quote( UnityMaterial.FormatFloat( p.ShallowsOpacity ) )),
			("g_flWaterOpacityScale", UnityMaterial.Quote( UnityMaterial.FormatFloat( WaterMeshOpacityScale ) )),
			("g_vDeepColor", Color3( p.DeepSrgb )),
			("g_vShallowColor", Color3( p.ShallowSrgb )),
			("g_vVeryDeepColor", Color3( p.VeryDeepSrgb )) );

		return text.Append( '}' ).ToString();
	}

	/// <summary>
	/// Companion *.water.vmat targeting s&amp;box shaders/water.shader for Sandbox.WaterBody.
	/// Converts Unity sRGB water color properties into linear floats expected by shaders/water.shader.
	/// </summary>
	internal static string ToWaterVolumeVmat( UnityMaterial material, Func<string, string> resolve )
	{
		var p = ExtractProfile( material, resolve );

		// Source-faithful by default: the author's sRGB colours pass through at scale 1.0 and the source alpha is
		// carried into the .vmat instead of being forced to 0.
		var surfaceColor = ToScaledLinearRgba( p.ShallowSrgb, WaterSurfaceColorScale );
		// Unity's ramp is shallow -> deep -> very deep over _Deep_Height / _Very_Deep_Height. The engine's
		// through-surface fog is a ONE-colour depth fog, so it can carry a single stop of that ramp: the fog colour
		// is the MIDDLE stop (_Deep_Color). See the range comment below for why the range end is _Very_Deep_Height
		// and not _Water_Depth.
		var fogColor = ToScaledLinearRgba( p.DeepSrgb, WaterFogColorScale );

		var detailScale = Math.Clamp( WaterDetailScaleInches * (0.04 / p.WaterNormalTiling), 32.0, 4096.0 );
		var detailSpeed = Math.Clamp( p.WaterNormalPanSpeed * WaterDetailSpeedScale, 0.0, 10.0 );
		var volumeNormalIntensity = Math.Max( material.Number( "_Water_Normal_Intensity", 1.0 ), material.Number( "_Normal_Intensity", 1.0 ) );
		var detailStrength = Math.Clamp( volumeNormalIntensity * 0.25 * WaterDetailStrengthScale, 0.05, 4.0 );

		var smoothness = Math.Clamp( material.Number( "_Smoothness", material.Number( "_Glossiness", 0.92 ) ), 0.0, 1.0 );
		var roughness = Math.Clamp( (1.0 - smoothness) * WaterRoughnessScale, 0.0, 1.0 );
		// OPACITY IS A NOMINAL SINGLE-DEPTH PROXY, NOT THE GRAPH'S RAMP. Edge trace of Synty
		// PNB_Core/Shaders/Water.shadergraph (fragment SurfaceDescription.Alpha, block 273a9497, traced in
		// task_journal/15-alpha-trace.md):
		//   Saturate( Subtract( Add( Remap( Saturate( DepthFade / 15 ), 0..1 -> _Shallows_Opacity..1 ),
		//                             shoreFoam ),
		//                        OneMinus( _Base_Opacity ) ) )
		// DepthFade (subgraph abf4c2b1) is SceneDepth - screen position, i.e. PER-PIXEL view-space water
		// thickness, and the divide divisor is a LITERAL 15.0 node in the graph, not a property. The material's
		// _Depth_Visiblity (15) and _Water_Depth (0.697) are values the alpha chain does NOT read: the graph's 77
		// reference names include _Shallows_Opacity, _Base_Opacity and _Enable_Shore_Foam but neither depth key
		// (verified: 77 refnames, both absent). Sandbox.WaterBody takes Opacity as ONE scalar, so this derivation
		// collapses that per-pixel ramp to a single point - the authored body depth over the same literal:
		//   alpha_nominal = saturate( _Shallows_Opacity + (1 - _Shallows_Opacity) * saturate(depth/15)
		//                             - (1 - _Base_Opacity) )
		// A defensible single-depth proxy, not a reconstruction. _Base_Opacity 0.941 is the ramp's CEILING at
		// full depth, never the coverage. The divisor below reads _Depth_Visiblity rather than the graph's
		// literal 15 so the proxy tracks the material: the three shipped materials all author 15, and if one
		// ever authors another value this diverges from the graph deliberately, which is why the number is
		// named here rather than inlined. The shore/foam term is additive and shore-masked, so it is zero
		// across the body of the water and is not modelled here (the engine shader has no foam term at all).
		// For Water_Lake: 0.819 + 0.181 * saturate(0.697/15) - 0.059 = 0.768.
		//
		// WHAT THE ENGINE DOES WITH THAT NUMBER IS NOT WHAT UNITY DOES WITH IT (measured, task_journal/27-surface-sweep.md).
		// Unity alpha-blends a per-pixel ramp; water.shader:275 uses the single scalar as COVERAGE
		// (transmission = 1 - Opacity, water.shader:283 coveredColor = SurfaceColor * (1 - transmission)), so a
		// 0.768 puts 77 percent of the pixel on the surface colour and passes only 23 percent of the captured bed.
		// A live in-session sweep at camera 2 held everything else fixed and moved only the surface: 0.768 -> flat
		// sheet (patch std 2.9), SurfaceColor halved -> still flat (4.1), roughness 0.6 -> still flat (4.4),
		// opacity 0.30 -> bed reads (10.9), 0.15 -> reads clearly (14.8), 0.0 -> open bed (20.6); Unity's own
		// frame measures 18.4. Opacity is the ONLY lever of the three, and the response is linear in (1 - Opacity).
		// That is a real engine-shader difference, not a value error, so the derived alpha is kept as the source
		// value and mapped through WaterVolumeSurfaceCoverageScale - a LOOK tunable with no Unity source, not a
		// derivation. Fudging the derivation itself would hide the difference; this way the numbers are visible.
		var depthRamp01 = Math.Clamp( p.WaterDepthMetres / p.DepthVisibilityMetres, 0.0, 1.0 );
		var derivedOpacity = p.ShallowsOpacity + ( 1.0 - p.ShallowsOpacity ) * depthRamp01 - ( 1.0 - p.BaseOpacity );
		var opacity = Math.Clamp( derivedOpacity * WaterSurfaceOpacityScale * WaterVolumeSurfaceCoverageScale, 0.0, 1.0 );

		// Fog end is the far stop of Unity's authored ramp: _Very_Deep_Height (5.85 m, 230.315 in here), where the
		// shallow -> deep -> very-deep gradient finishes. The mapping is BaseHeight = SurfaceOrigin.z - end with
		// HeightFalloff = end - start, and Fog.hlsl:CalculateHeightOpacity gives
		// gradient = saturate( 1 - (height - BaseHeight) / falloff ) - i.e. it is 0 at the surface and SATURATES TO 1
		// at or below BaseHeight, which is `end` inches under the surface.
		// THIS IS WHY THE EARLIER CHANGE TO _Water_Depth WAS WRONG, not a tuning preference: at end = _Water_Depth
		// (27.441 in) the BaseHeight sits ABOVE the measured bed (Terrain 34.0 in below the surface), so the whole
		// bed is at 100 percent fog colour. The best-fit range end is _Very_Deep_Height, which gives about 15 percent
		// at 34 in instead of 100 percent. The in-session A/B/A on the live body (end 27.441 <-> 230.315) moved the
		// patch only about one level (183.1 -> 184.3 -> 183.2, task_journal/18-fog-measured.md) precisely because
		// the DISTANCE term was still on and had already covered ~75 percent of the composite, leaving the height
		// product only the remaining ~25 percent; that is why the fog looked inert and why this task also emits
		// WaterFogDistance 0 (the engine's own default). See task_journal/24-fog-mechanism.md.
		// HONEST LIMITATION: the visible water depth is a SCENE fact (terrain under the surface), not a value in the
		// .mat, so the importer cannot derive the bed distance. _Very_Deep_Height is an authored-value BEST FIT for
		// the ramp, not a derivation from the geometry, and it is stated as such rather than presented as measured.
		var fogDepthEnd = Math.Clamp( p.VeryDeepHeightMetres * UnityPrefabExport.UnitsPerMetre, 4.0, 4096.0 );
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

		string Color4( double[] rgba ) => UnityMaterial.Quote( $"[{UnityMaterial.FormatColor( rgba[0] )} {UnityMaterial.FormatColor( rgba[1] )} {UnityMaterial.FormatColor( rgba[2] )} {UnityMaterial.FormatColor( rgba[3] )}]" );

		Section( "Detail",
			("DetailNormal", UnityMaterial.Quote( p.NormalTexture )),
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
		// SUPPRESSED ON PURPOSE - do not add keys back here without a consumer in shaders/water.shader:
		//  * Shore-foam values. WaterProfile still extracts _Shore_Foam_Color_Tint, _Shore_Edge_* and
		//    _Shore_Foam_Intensity for the plane port (g_vShoreFoamColor / g_flShoreEdge* on
		//    shaders/water_surface.shader), but the engine's water shader has NO foam term anywhere in
		//    water.shader or water/*.hlsl, so emitting foam keys into this sidecar would be dead data that
		//    reads like a look decision. Unity's foam is simply not reproducible on the volume route.
		//  * UndersideColor / UndersideOpacity. The engine DOES consume both: water.shader:201-202 declare them
		//    and :275,:283 read them on the flipped-winding underside draw. They are suppressed because Unity's
		//    Water graph authors no underside colour anywhere, so any value here would be invented - and because
		//    the engine default UndersideOpacity 0 already equals what we emitted, so omitting the keys changes
		//    nothing on screen. The reason is "no authored Unity source", not "no consumer".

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

		// One authority (task 48.1): the volume path asks the replacement library, exactly like the
		// plane's .vmat and the .water.vmat gate do. The old name-equality predicate here was the last
		// place a graph's file name still decided part of water.
		var isWaterMaterial = UnityShaderHeuristic.IsWaterSurface( material );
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

		// Same resolved body ramp the *.water.vmat uses, so the WaterBody's underwater fog matches its fog colour.
		var underwaterFog = ToScaledLinearRgba( ResolveBodyRamp( material ).VeryDeep, WaterFogColorScale );
		var underwaterFogStr = string.Join( ",", underwaterFog.Select( v => Math.Round( v, 5 ).ToString( CultureInfo.InvariantCulture ) ) );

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

	static double[] PickVec2( UnityMaterial material, string name, double fallbackX, double fallbackY )
	{
		if ( material != null && material.Colors.TryGetValue( name, out var v ) && v.Length >= 2 )
			return new[] { v[0], v[1] };
		return new[] { fallbackX, fallbackY };
	}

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

	/// <summary>
	/// True when the near/far/distant palette should feed the body colours. Presence alone is NOT enough: Synty's
	/// PNB_Core/Shaders/Water.shadergraph declares only _Shallow_Color/_Deep_Color/_Very_Deep_Color and wires all
	/// three into SurfaceDescription.BaseColor, so the _Water_Near/Far/Distant entries left in these .mat files are
	/// stale serialized data the compiled shader never reads. A graph that genuinely declares them opts in through
	/// WaterBodyPaletteSource.
	/// </summary>
	static bool UsesDistantWaterPalette( UnityMaterial material ) =>
		material != null &&
		string.Equals( WaterBodyPaletteSource?.Trim(), "Distant", StringComparison.OrdinalIgnoreCase ) &&
		material.Colors.ContainsKey( "_Water_Near_Color" ) &&
		material.Colors.ContainsKey( "_Water_Far_Color" );

	/// <summary>
	/// Resolves the three body colours both water emitters feed into s&amp;box's shallow/deep/very-deep slots.
	/// Default is Unity's near-depth ramp (surface -> at _Deep_Height -> at _Very_Deep_Height); the near/far/distant
	/// palette substitutes near -> near/far blend -> distant (x _Distant_Water_Intensity) when selected.
	/// </summary>
	static (double[] Shallow, double[] Deep, double[] VeryDeep) ResolveBodyRamp( UnityMaterial material )
	{
		var shallow = PickColorOr( material,
			new[] { "_Shallow_Color", "_Water_Shallow_Color", "_Deep_Color", "_Water_Deep_Color", "_BaseColor", "_Color" },
			0.47451, 0.54118, 0.27451 );
		var deep = PickColorOr( material,
			new[] { "_Deep_Color", "_Water_Deep_Color", "_Very_Deep_Color", "_Shallow_Color" },
			0.14118, 0.33725, 0.16471 );
		var veryDeep = PickColorOr( material,
			new[] { "_Very_Deep_Color", "_Water_Very_Deep_Color", "_Deep_Color", "_Water_Deep_Color", "_Shallow_Color" },
			0.14902, 0.20784, 0.12157 );

		if ( !UsesDistantWaterPalette( material ) ) return (shallow, deep, veryDeep);

		var near = PickColorOr( material, new[] { "_Water_Near_Color" }, shallow[0], shallow[1], shallow[2] );
		var far = PickColorOr( material, new[] { "_Water_Far_Color" }, deep[0], deep[1], deep[2] );
		var distant = PickColorOr( material, new[] { "_Distant_Water_Color" }, veryDeep[0], veryDeep[1], veryDeep[2] );
		var balance = Math.Clamp( material.Number( "_Water_Near_Far_Balance", 0.0 ), 0.0, 1.0 );
		// NEW MAPPING: _Distant_Water_Intensity has no s&box counterpart, so it scales the distant colour only.
		var intensity = Math.Max( 0.0, material.Number( "_Distant_Water_Intensity", 1.0 ) ) * WaterDistantIntensityScale;
		return (near, ColorMix( near, far, balance ), ScaleRgb( distant, intensity ));
	}

	static double[] ColorMix( double[] from, double[] to, double t ) => new[]
	{
		from[0] + (to[0] - from[0]) * t,
		from[1] + (to[1] - from[1]) * t,
		from[2] + (to[2] - from[2]) * t,
		from[3] + (to[3] - from[3]) * t,
	};

	static double[] ScaleRgb( double[] rgba, double scale ) => new[]
	{
		Math.Clamp( rgba[0] * scale, 0.0, 1.0 ),
		Math.Clamp( rgba[1] * scale, 0.0, 1.0 ),
		Math.Clamp( rgba[2] * scale, 0.0, 1.0 ),
		Math.Clamp( rgba[3], 0.0, 1.0 ),
	};

	/// <summary>
	/// Unity sRGB colour to linear RGBA. The source alpha is carried through instead of being forced to zero:
	/// Unity serializes an unused alpha as 0 on a Color property (Water_Mat_Basic's _Very_Deep_Color), which is an
	/// unauthored channel rather than an opacity, so only a positive authored alpha is treated as opacity.
	/// </summary>
	static double[] ToScaledLinearRgba( double[] srgb, double scale ) => new[]
	{
		Math.Clamp( UnitySceneExport.ToLinear( Math.Clamp( srgb[0], 0, 1 ) ) * scale, 0.0, 1.0 ),
		Math.Clamp( UnitySceneExport.ToLinear( Math.Clamp( srgb[1], 0, 1 ) ) * scale, 0.0, 1.0 ),
		Math.Clamp( UnitySceneExport.ToLinear( Math.Clamp( srgb[2], 0, 1 ) ) * scale, 0.0, 1.0 ),
		AlphaOf( srgb ),
	};

	static double AlphaOf( double[] srgb ) =>
		srgb.Length >= 4 && srgb[3] > 0.0 ? Math.Clamp( srgb[3], 0.0, 1.0 ) : 1.0;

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
