using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static ImportUnityPackage.UnityPrefabExport;

namespace ImportUnityPackage;

/// <summary>
/// Converts a Unity scene (.unity) into an s&amp;box scene (.scene): every root object in Unity's order, prefab
/// instances as stubs of the prefabs generated in the same run (with their overrides, and the objects and
/// components Unity added to or removed from them), plain objects with their models, colliders, cameras,
/// lights and reflection probes, the scene's sky, ambient light and fog, and one post-process volume per
/// global Volume profile. Scripts, terrain, lightmaps, light probes, navigation, planar probes, decal
/// projectors and light-layer masks are listed in the report, not converted.
/// </summary>
internal static class UnitySceneExport
{
	/// <summary>A scene is read whole; city-sized scenes run to tens of megabytes of YAML.</summary>
	internal const long TextLimit = 256L * 1024 * 1024;

	/// <summary>
	/// Objects Unity parents under an object of a prefab instance (nested instances, added objects and
	/// components) are written as AddedObjects of that instance's patch, the mechanism the editor itself uses.
	/// False flattens them to the scene root with their world transform instead, which renders the same and
	/// only loses the parent link (added components cannot be flattened and are reported).
	/// </summary>
	static readonly bool NestAddedObjects = true;

	const string DefaultSky = "materials/skybox/skybox_day_01.vmat";

	/// <summary>
	/// Exposure biases carried for SCHEMA PARITY with engine sky materials (engine skybox_dark_01.vmat
	/// uses -1.500 / -0.500). TWO full Q4 render rounds with freshly recompiled .vmat_c and identical
	/// camera pose produced byte-identical sky bands at -1.500 and -2.800, proving these fields do NOT
	/// affect the visible sky. SkyBox2D.Tint is the render lever; no calibration of these biases worked.
	/// </summary>
	internal static string SkyBrightnessExposureBias { get; set; } = "-1.500";
	internal static string SkyRenderOnlyExposureBias { get; set; } = "-0.500";

	/// <summary>
	/// Developer-tweakable SkyBox2D.Tint channels for the generated EXR sky. Derived channel-wise from
	/// the measured s&box EXR top-12% sky band 164.75/171.20/165.02 into the Unity Camera-1 (away-from-sun)
	/// band 56.21/68.06/78.72: 56.21/164.75 = 0.3412, 68.06/171.20 = 0.3975, 78.72/165.02 = 0.4770.
	/// Calibrated to Camera-1 ONLY and MUST be validated across all four cameras before any LOOK claim.
	/// This is a NEW mapping, not a recovered source value; it does not claim the LOOK is matched.
	/// </summary>
	internal static double SkyTintR { get; set; } = 0.3412;
	internal static double SkyTintG { get; set; } = 0.3975;
	internal static double SkyTintB { get; set; } = 0.4770;

	/// <summary>
	/// Rotation applied to the generated SkyBox2D, in degrees. ONLY a rotation the SOURCE SCENE authored
	/// belongs here; it defaults to 0 because the importer currently cannot read one. MergeV2's HDRP
	/// Volume authors `rotation: m_Value: 23` (Scene Settings Profile MergeV2.asset:1829-1831; the baking
	/// profile agrees at :1765-1767), and transcribing that value into this default yawed EVERY scene -
	/// including URP scenes that author no sky rotation at all - by 23 degrees, which is how the engine
	/// fallback sky's baked sun ended up ~106 degrees from the scene's DirectionalLight. Reading the
	/// Volume's sky rotation is the follow-up that lets an authored value come back through this property.
	/// It rotates the SkyBox2D parent's transform, because SkyBox2D has no rotation property of its own:
	/// it consumes Component.WorldRotation (engine Scene/Components/Render/SkyBox2D.cs:100-107).
	/// s&amp;box yaw is Z-up: Rotation.FromYaw(yaw) = Rotation.From(0, yaw, 0)
	/// (engine Sandbox.System/Math/Rotation.cs:202-205) and Rotation.From with pitch=roll=0 writes
	/// z=sin(yaw/2), w=cos(yaw/2) (:170-186).
	/// </summary>
	internal static double SkyRotationDegrees { get; set; } = 0.0;
	/// <summary>Developer calibration offset added to <see cref="SkyRotationDegrees"/> before emitting yaw.</summary>
	internal static double SkyRotationOffsetDegrees { get; set; } = 0.0;

	/// <summary>
	/// The generated equirect gradient sky used when the scene's authored sky cannot be converted. It is a
	/// SUNLESS texture on purpose: the engine day sky this replaces (materials/skybox/skybox_day_01.vmat)
	/// bakes a sun into its EXR - measured at u=0.6006, v=0.3379 (row 346 of 1024), mean luminance 145306
	/// against a 2.3 p99.9 - so it reflects a second sun in water beside the scene's one DirectionalLight.
	/// A gradient carries no disc, so the light is the only sun.
	///
	/// RESOLUTION IS A LOOK PARAMETER, not an economy knob. The gradient is constant in longitude, so a small
	/// image still costs almost nothing compressed, but the VERTICAL texel count is the only thing separating
	/// a real sky gradient from two flat bands: 16 rows leaves eight texels for the whole upper hemisphere, so
	/// with the old sqrt ramp (see <see cref="SkyGradientExponent"/>) rows 0-2 already carried the horizon
	/// colour and the visible sky read as one flat cyan-blue plate with a hard white stop at the horizon row
	/// (the Director's "sky/skybox is cut in half, white and blue" of 2026-12-01). 128x64 keeps a 2:1
	/// equirect layout and gives 32 texels above the horizon, which is a smooth ramp at any FOV.
	/// </summary>
	internal static int SkyGradientWidth { get; set; } = 128;
	internal static int SkyGradientHeight { get; set; } = 64;
	/// <summary>Row fraction of the equirect image where zenith meets ground: 0.5 is the horizon line.</summary>
	internal static double SkyGradientHorizonFraction { get; set; } = 0.5;
	/// <summary>
	/// Taste exponent applied to the zenith-to-horizon ramp AFTER the elevation term, 1.0 = the plain
	/// per-latitude ramp. It stays developer-tweakable, but it must never be used to "fix" a banded sky:
	/// the old default of 0.5 (sqrt) pulled the horizon colour down to row 2 of 8, which flattened the whole
	/// upper hemisphere into one colour while every serialized field still looked plausible.
	/// </summary>
	internal static double SkyGradientExponent { get; set; } = 1.0;

	/// <summary>
	/// Post-processing values transcribed from the engine's default camera template
	/// `game/core/templates/gameobject/Camera.prefab:15-66`. The four effects live on the camera's own
	/// GameObject: PostProcessSystem collects effects from that object and its descendants.
	/// Sandbox.ScreenSpaceReflections is [Obsolete]/[Hide] and a no-op in this engine checkout; it is
	/// emitted for template parity only. The PostProcessVolume children carry the same values so they
	/// cannot override the camera stack with disabled effects.
	/// </summary>
	internal static double TonemappingExposureCompensation { get; set; } = 0.0;
	internal static string TonemappingMode { get; set; } = "AgX";

	/// <summary>
	/// NEW MAPPINGS for URP global Volumes. Every number/choice below is a deliberate approximation of
	/// a URP override into an s&amp;box engine effect, not a recovered source value:
	/// - URP Tonemapping Neutral (mode 1) -> HableFilmic plus this measured +1.58 EV (unity_6_7_to_sbox.md:38).
	/// - URP Tonemapping None (mode 0) -> this s&amp;box mode (doc:37), with auto exposure off.
	/// - URP SSAO m_Intensity (0..1) -> engine AmbientOcclusion.Intensity, scaled by this factor.
	/// - URP ColorAdjustments contrast/saturation (-100..100, neutral 0) -> engine 0..2, neutral 1,
	///   by 1 + source / this divisor (doc:48).
	/// - Engine-range clamps below are the documented engine property ranges; a source value outside
	///   them would be altered, so each bound is developer-tweakable and named here as a NEW MAPPING.
	/// The source value itself is always reported verbatim alongside the emitted value.
	/// </summary>
	internal static double UrpNeutralExposureCompensationEv { get; set; } = 1.58;
	internal static string UrpNoneTonemapMode { get; set; } = "Linear";
	internal static bool UrpTonemapAutoExposureEnabled { get; set; } = false;
	internal static double UrpSsaoIntensityScale { get; set; } = 1.0;
	internal static double UrpColorAdjustmentDivisor { get; set; } = 100.0;
	internal static double UrpBloomStrengthMax { get; set; } = 10.0;
	internal static double UrpBloomThresholdMax { get; set; } = 2.0;
	internal static double UrpNeutralExposureClampEv { get; set; } = 5.0;

	/// <summary>Unity's built-in resources (Default-Skybox among them) share this guid.</summary>
	const string BuiltInGuid = "0000000000000000f000000000000000";

	/// <summary>
	/// What a scene conversion placed and what it could not resolve. <see cref="Instances"/> is the number of
	/// prefab stubs written; <see cref="TotalInstances"/> every prefab instance placement the scene refers to
	/// (the file's PrefabInstance blocks plus any stripped object naming one the file has lost), and
	/// <see cref="LostInstances"/> the ones that could not be placed, grouped by <see cref="Skips"/>' causes.
	/// </summary>
	internal sealed record Statistics( int Roots, int Instances, int Nested, int AddedComponents, int RemovedObjects, int Skipped,
		int TotalInstances, int LostInstances, SkipCollector Skips );

	internal sealed class SceneResult
	{
		public string Json;
		public Statistics Statistics;
		/// <summary>The HDRP components this scene declares, for the import's one-line summary.</summary>
		public HdrpCounts Hdrp;
		public List<string> Information;
		public List<string> Warnings;
		/// <summary>Report issues that already carry a code (code-identity-mismatch), filed by the importer.</summary>
		public List<(string Code, string Message)> Issues;
		/// <summary>Generated sky material document for the scene's authored HDRI sky or generated gradient, or null.</summary>
		public string SkyMaterialPath;
		public string SkyMaterialText;
		/// <summary>Generated equirect gradient TGA for a scene whose authored sky is not convertible, or null.</summary>
		public string SkyTexturePath;
		public byte[] SkyTextureBytes;
	}

	/// <summary>
	/// Builds the sky .vmat that displays a source-authored HDRI texture. The exposure biases are the
	/// developer-tweakable properties above; the texture reference is content-relative like every other
	/// generated document reference. The staged EXR (and its .vtex) is copied by UnityImport.PrepareFiles.
	/// </summary>
	internal static string SkyVmat( string texturePath, out string documentPath, out string reference )
	{
		var relative = UnityImport.GeneratedPath( Path.ChangeExtension( texturePath, null ) + "_iup_sky.vmat" );
		documentPath = relative;
		reference = UnityImport.DocumentPath( "Imported/" + relative );
		var texture = UnityImport.DocumentPath( "Imported/" + texturePath );
		return $$"""
			// THIS FILE IS AUTO-GENERATED

			Layer0
			{
				shader "shaders/sky.shader"

				//---- Format ----
				F_TEXTURE_FORMAT2 6 // BC6H (HDR compressed - recommended)

				//---- Texture ----
				g_flBrightnessExposureBias "{{SkyBrightnessExposureBias}}"
				g_flRenderOnlyExposureBias "{{SkyRenderOnlyExposureBias}}"
				SkyTexture "{{texture}}"
			}
			""";
	}

	/// <summary>The guid of the scene's skybox material, or an empty string.</summary>
	internal static string SkyboxMaterialGuid( string sceneText ) => GuidOf( Field( sceneText, "m_SkyboxMaterial" ) );

	/// <summary>Output paths for a scene's generated gradient sky; the .vmat sits beside the .tga it displays.</summary>
	internal static (string Material, string Texture) SkyGradientPaths( string scenePath )
	{
		var texture = UnityImport.GeneratedPath( Path.ChangeExtension( scenePath, null ) + "_iup_sky_gradient.tga" );
		return (Path.ChangeExtension( texture, ".vmat" ), texture);
	}

	/// <summary>
	/// The three colours a generated sky interpolates, taken from what the scene itself authored, in this
	/// order of authority:
	/// 1. the authored skybox material's own gradient (<c>_Top_Color</c> / <c>_Bottom_Color</c>, the Synty
	///    sky Shader Graphs), with the horizon at their midpoint;
	/// 2. Unity's trilight ambient (m_AmbientMode 1), which is a sky/equator/ground gradient in the scene;
	/// 3. a flat ambient (m_AmbientMode 3), where the sky colour is used for zenith and horizon and half of
	///    it for the ground, because a flat ambient has no gradient to recover.
	/// Values are used verbatim as Unity serialises them (sRGB 0..1) - the same convention the ambient-light
	/// mapping above uses - and are NOT multiplied by m_AmbientIntensity, which scales illumination rather
	/// than the sky's own colour. <c>Source</c> names the field the gradient came from for the report.
	/// </summary>
	static (double[] Zenith, double[] Horizon, double[] Ground, string Source) SkyGradientColours( string renderSettings, UnityAsset skybox )
	{
		if ( skybox != null )
		{
			try
			{
				var material = UnityMaterial.Parse( UnityImport.ReadText( skybox.Source ) );
				if ( material.Colors.TryGetValue( "_Top_Color", out var top ) && material.Colors.TryGetValue( "_Bottom_Color", out var bottom ) )
				{
					var zenith = Triple( top );
					var ground = Triple( bottom );
					var horizon = Enumerable.Range( 0, 3 ).Select( c => (zenith[c] + ground[c]) / 2 ).ToArray();
					return (zenith, horizon, ground, $"the skybox material's own _Top_Color/_Bottom_Color");
				}
			}
			catch ( InvalidDataException ) { }
		}
		var sky = Triple( Vector( renderSettings, "m_AmbientSkyColor", "r", "g", "b" ).ToArray() );
		var equator = Triple( Vector( renderSettings, "m_AmbientEquatorColor", "r", "g", "b" ).ToArray() );
		var groundAmbient = Triple( Vector( renderSettings, "m_AmbientGroundColor", "r", "g", "b" ).ToArray() );
		var trilight = Scalar( renderSettings, "m_AmbientMode" ) == "1";
		// Ambient mode 0 is Unity's "skybox" mode, not a flat colour: SampleScene authors distinct
		// equator/ground colours in that mode. Use the authored gradient whenever the three ambient
		// colours actually differ, and fall back to flat only when they are identical.
		var hasAmbientGradient = Enumerable.Range( 0, 3 ).Any( c =>
		Math.Abs( equator[c] - sky[c] ) > 1e-4 || Math.Abs( groundAmbient[c] - sky[c] ) > 1e-4 );
		return trilight || hasAmbientGradient
		? (sky, equator, groundAmbient, "the scene's trilight ambient sky/equator/ground colours")
		: (sky, sky, Enumerable.Range( 0, 3 ).Select( c => sky[c] / 2 ).ToArray(), "the scene's flat ambient sky colour, with the ground at half of it");
	}

	/// <summary>First three channels of an sRGB colour, clamped, defaulting to white when absent.</summary>
	static double[] Triple( double[] colour ) => Enumerable.Range( 0, 3 )
		.Select( c => colour.Length > c ? Math.Clamp( colour[c], 0, 1 ) : 1 ).ToArray();

	/// <summary>The generated .vmat that displays <paramref name="texturePath"/> as the scene's sky.</summary>
	internal static string SkyGradientVmat( string texturePath, out string documentPath, out string reference )
	{
		documentPath = Path.ChangeExtension( texturePath, ".vmat" );
		reference = UnityImport.DocumentPath( "Imported/" + documentPath );
		var texture = UnityImport.DocumentPath( "Imported/" + texturePath );
		// No F_TEXTURE_FORMAT2 line: the gradient is 8-bit sRGB and its .vtex states BC7, so the compiler
		// should take the format from the resource rather than from the BC6H hint the engine's EXR skies
		// carry. Exposure biases are 0 because this material does not reproduce a calibrated EXR.
		return $$"""
			// THIS FILE IS AUTO-GENERATED

			Layer0
			{
				shader "shaders/sky.shader"

				//---- Texture ----
				g_flBrightnessExposureBias "0.000"
				g_flRenderOnlyExposureBias "0.000"
				SkyTexture "{{texture}}"
			}
			""";
	}

	/// <summary>
	/// Uncompressed 32-bit BGRA TGA, top-left origin (descriptor 0x28), which is the layout s&amp;box's TGA
	/// loader accepts and the one UnityTgaRewrite produces. Equirect: row 0 is the zenith, the horizon sits
	/// at <see cref="SkyGradientHorizonFraction"/>, the last row is the ground. Longitude is constant, so a
	/// generated sky has no sun disc and no seam.
	///
	/// The ramp is driven by ELEVATION ANGLE, not by the row index: for row y, theta = (0.5 - v) * PI where
	/// v = y / (height - 1), so zenith is +PI/2 and the horizon is 0. The blend weight is 1 - sin(theta), which
	/// is the vertical component of the view direction - the natural latitude weight of a sky - and it is
	/// CONTINUOUS through theta = 0. A row-indexed ramp with a `y &lt;= split ? a : b` branch (the previous shape)
	/// puts an unblended step at the horizon row and, combined with a sub-1 exponent, spends the whole upper
	/// hemisphere on the horizon colour: the sky then renders as two flat plates that a viewer reads as a
	/// hard seam rather than as a gradient.
	/// </summary>
	internal static byte[] SkyGradientTga( double[] zenith, double[] horizon, double[] ground )
	{
		var width = Math.Max( 4, SkyGradientWidth );
		var height = Math.Max( 4, SkyGradientHeight );
		var header = new byte[18];
		header[2] = 2; // uncompressed true-colour
		header[12] = (byte)(width & 0xFF); header[13] = (byte)(width >> 8);
		header[14] = (byte)(height & 0xFF); header[15] = (byte)(height >> 8);
		header[16] = 32; // BGRA
		header[17] = 0x28; // top-left origin, 8 alpha bits
		var pixels = new byte[width * height * 4];
		var exponent = SkyGradientExponent <= 0 ? 1.0 : SkyGradientExponent;
		for ( var y = 0; y < height; y++ )
		{
			// v = 0 at the zenith row, 0.5 at the horizon, 1 at the ground row. The horizon fraction is a
			// developer knob, so keep theta relative to it rather than assuming the exact middle.
			var v = height == 1 ? 0.0 : (double)y / (height - 1);
			var horizonFraction = Math.Clamp( SkyGradientHorizonFraction, 0.05, 0.95 );
			var elevation = v <= horizonFraction
				? (horizonFraction - v) / horizonFraction * (Math.PI / 2)
				: -(v - horizonFraction) / (1 - horizonFraction) * (Math.PI / 2);
			// Weight is the vertical component of the view direction: 0 at the zenith, 1 at the horizon,
			// then 0 again at the horizon and 1 at the nadir for the ground half. Using 1 - sin on BOTH
			// halves would clamp the whole ground to a flat plate (sin goes negative below the horizon).
			var weight = Math.Clamp( elevation >= 0 ? 1.0 - Math.Sin( elevation ) : -Math.Sin( elevation ), 0, 1 );
			if ( exponent != 1.0 ) weight = Math.Pow( weight, exponent );
			var rgb = elevation >= 0
				? SkyGradientMix( zenith, horizon, weight )
				: SkyGradientMix( horizon, ground, weight );
			for ( var x = 0; x < width; x++ )
			{
				var offset = (y * width + x) * 4;
				pixels[offset] = SkyGradientByte( rgb[2] );
				pixels[offset + 1] = SkyGradientByte( rgb[1] );
				pixels[offset + 2] = SkyGradientByte( rgb[0] );
				pixels[offset + 3] = 255;
			}
		}
		var tga = new byte[header.Length + pixels.Length];
		header.CopyTo( tga, 0 );
		pixels.CopyTo( tga, header.Length );
		return tga;
	}

	/// <summary>Channel-wise lerp of two sRGB triples; a missing channel falls back to the other colour's.</summary>
	static double[] SkyGradientMix( double[] from, double[] to, double t ) =>
		Enumerable.Range( 0, 3 )
			.Select( c => (from.Length > c ? Math.Clamp( from[c], 0, 1 ) : 1) * (1 - t) + (to.Length > c ? Math.Clamp( to[c], 0, 1 ) : 1) * t )
			.ToArray();

	static byte SkyGradientByte( double channel ) => (byte)Math.Round( Math.Clamp( channel, 0, 1 ) * 255 );

	internal static SceneResult Convert( UnityAsset scene, Context context )
	{
		var result = new Result();
		var byGuid = context.ByGuid;
		// Every prefab instance this scene cannot place, by cause: threaded through the root loop and both
		// layers of nesting, because Node and Instance otherwise discard the null where an instance is dropped.
		var skips = new SkipCollector();
		var text = UnityImport.ReadText( scene.Source, TextLimit );
		var c = new Converter( scene, text, context, result ) { ConvertsAdditions = true, ConvertsRendererMaterials = true };
		// Before Unity 2018.3 a scene serialized every object of an instance in full next to a Prefab block.
		if ( c.Instances.Values.Any( i => Scalar( i.Body, "m_IsPrefabParent" ) == "0" || Field( i.Body, "m_SourcePrefab" ).Length == 0 && Field( i.Body, "m_ParentPrefab" ).Length > 0 ) )
			throw new InvalidDataException( "The scene stores prefab instances in the Unity 2018.2 (and earlier) format, which is not supported yet." );
		var objects = new JsonArray();
		var additions = new List<(long Owner, JsonObject Entry, string Name)>();
		int roots = 0, nested = 0, addedComponents = 0, removed = 0, skipped = 0;
		string skyMaterialPath = null, skyMaterialText = null;
		string skyTexturePath = null;
		byte[] skyTextureBytes = null;

		// 1. Roots, in Unity's order. Instances under plain objects come out of Node through their stripped transforms.
		foreach ( var id in RootOrder( c ) )
		{
			var block = c.ById[id];
			var node = block.Type == "1001" ? c.Instance( block, null, null, skips ) : c.Node( block, false, null, null, skips );
			if ( node == null ) { skipped++; continue; }
			objects.Add( node );
			roots++;
		}

		// Where an object of a prefab instance lives: the instance, its converted source prefab and the source object.
		(Block Instance, Converter.Source Source, long Object)? Owner( Block stripped, string childName, bool quiet = false )
		{
			if ( !c.Instances.TryGetValue( IdOf( Field( stripped.Body, "m_PrefabInstance" ) ), out var instance ) )
			{
				if ( !quiet ) result.Warnings.Add( $"{childName}: belongs to a prefab instance the scene does not contain; skipped." );
				return null;
			}
			// The stub decides which variant of the source prefab the object lives in; without a stub yet, the plain one.
			var source = c.SourceOf( GuidOf( Field( instance.Body, "m_SourcePrefab" ) ), c.StubMirror.GetValueOrDefault( instance.Id, -1 ) );
			if ( source.Problem != null )
			{
				if ( !quiet ) result.Warnings.Add( $"{childName}: its prefab instance {c.InstanceName( instance )} was not converted; skipped." );
				return null;
			}
			var correspondingId = IdOf( Field( stripped.Body, "m_CorrespondingSourceObject" ) );
			if ( stripped.Type == "1" ) return (instance, source, correspondingId);
			// A stripped transform names the source prefab's transform; the object is that transform's GameObject.
			if ( source.ById.GetValueOrDefault( correspondingId ) is not { Type: "4" or "224", Stripped: false } sourceTransform )
			{
				if ( !quiet ) result.Warnings.Add( $"{childName}: parented to an object of a prefab nested inside {source.Asset.Path}; skipped." );
				return null;
			}
			return (instance, source, IdOf( Field( sourceTransform.Body, "m_GameObject" ) ));
		}

		// The patch target for object g of a source prefab (the GUID the generated prefab gave it; the engine applies the
		// patch before mapping prefab GUIDs to instance GUIDs), the Unity placement a child of g must fold in (the
		// chain g lost to its model, or, when the converted prefab dropped g, the path from the root to g) and the
		// mirror g's children are owed (see UnityPrefabExport.Unmirror).
		(Guid Parent, UnityTransform Prepend, int[] Pending) Anchor( Converter.Source source, long g, string childName )
		{
			var prefabGuid = StableGuid( $"{source.Key}:{g}" );
			if ( source.Ids.Contains( prefabGuid ) ) return (prefabGuid, source.Chains.GetValueOrDefault( g ), source.PendingOut( g ));
			result.Information.Add( $"{childName}: object {source.NameOf( g )} of {Path.GetFileName( source.Asset.Path )} is not in the converted prefab; attached to the instance root instead." );
			return (source.Ids[0], PathTo( source, g ), source.PendingIn( source.RootObject ));
		}

		// Unity world transforms, for flattening only.
		UnityTransform ParentWorld( long transformId )
		{
			if ( transformId == 0 || c.ById.GetValueOrDefault( transformId ) is not Block parent ) return NoTransform;
			if ( !parent.Stripped ) return Compose( ParentWorld( IdOf( Field( parent.Body, "m_Father" ) ) ), Local( parent.Body ) );
			if ( Owner( parent, null, quiet: true ) is not var (instance, source, g) ) return NoTransform;
			return Compose( Compose( ParentWorld( IdOf( Field( instance.Body, "m_TransformParent" ) ) ), c.InstanceRootTransform( instance, source ) ), PathTo( source, g ) );
		}

		// 2. Objects Unity hangs under an object of a prefab instance: the instance's own m_AddedGameObjects, seen from the
		// child's side. A child needs its owner's stub first (the owner may itself be nested), so owners go before children.
		void Nest( Block instance, Block transform )
		{
			var child = instance ?? transform;
			var childName = instance != null ? c.InstanceName( instance ) : NameOf( c, transform );
			var strippedId = IdOf( Field( child.Body, instance != null ? "m_TransformParent" : "m_Father" ) );
			if ( Owner( c.ById[strippedId], childName ) is not var (owner, source, g) ) { skipped++; return; }
			var parent = Guid.Empty;
			UnityTransform prepend;
			int[] pending = null;
			if ( NestAddedObjects ) (parent, prepend, pending) = Anchor( source, g, childName );
			else prepend = Compose( ParentWorld( strippedId ), NoTransform );
			var parentWorld = ParentWorld( strippedId );
			var data = instance != null ? c.Instance( instance, prepend, pending, skips, parentWorld ) : c.Node( transform, false, prepend, pending, skips, parentWorld );
			if ( data == null ) { skipped++; return; }
			if ( NestAddedObjects ) additions.Add( (owner.Id, AddedObject( "GameObject", Guid.Parse( data["__guid"].GetValue<string>() ), parent, "Children", data ), childName) );
			else { objects.Add( data ); nested++; }
		}
		var waiting = new List<(Block Instance, Block Transform, long Owner)>();
		foreach ( var block in c.Blocks )
		{
			if ( block.Type == "1001" )
			{
				var parentId = IdOf( Field( block.Body, "m_TransformParent" ) );
				if ( parentId != 0 && c.ById.GetValueOrDefault( parentId ) is { Stripped: true, Type: "4" or "224" } ) waiting.Add( (block, null, c.StrippedInstance[parentId]) );
			}
			else if ( block.Type is "4" or "224" && !block.Stripped )
			{
				var father = IdOf( Field( block.Body, "m_Father" ) );
				if ( father == 0 || c.ById.GetValueOrDefault( father ) is not { Type: "4" or "224" } parent ) { if ( father != 0 ) { result.Warnings.Add( $"{NameOf( c, block )}: its parent object is missing from the scene; skipped." ); skipped++; } }
				else if ( parent.Stripped ) waiting.Add( (null, block, c.StrippedInstance[father]) );
			}
		}
		for ( var progress = true; progress && waiting.Count > 0; )
		{
			progress = false;
			foreach ( var entry in waiting.ToArray() )
			{
				if ( !c.Stubs.ContainsKey( entry.Owner ) ) continue;
				waiting.Remove( entry );
				progress = true;
				Nest( entry.Instance, entry.Transform );
			}
		}
		// Whatever is left hangs under an instance that was never converted; Nest reports each one.
		foreach ( var entry in waiting ) Nest( entry.Instance, entry.Transform );

		// 3. Components Unity added to an object of an instance (m_AddedComponents): colliders convert, the rest is reported.
		var reportedRotation = false;
		var unconvertedAdded = new Dictionary<string, int>();
		foreach ( var component in c.Blocks )
		{
			if ( component.Stripped || component.Type is "1" or "4" or "224" or "1001" ) continue;
			var objectId = IdOf( Field( component.Body, "m_GameObject" ) );
			if ( objectId == 0 || c.ById.GetValueOrDefault( objectId ) is not { Type: "1", Stripped: true } strippedObject ) continue;
			if ( Owner( strippedObject, $"added {TypeName( component.Type, component.Body )}" ) is not var (owner, source, g) ) continue;
			var label = $"{c.InstanceName( owner )} / {source.NameOf( g )}";
			if ( component.Type is not ("64" or "65" or "135" or "136") )
			{
				var name = TypeName( component.Type, component.Body );
				unconvertedAdded[name] = unconvertedAdded.GetValueOrDefault( name ) + 1;
				continue;
			}
			if ( !NestAddedObjects ) { result.Information.Add( $"{label}: added {TypeName( component.Type, component.Body )} not converted; the instance was flattened." ); continue; }
			var id = StableGuid( $"{c.Key}:{component.Id}" );
			var enabled = Scalar( component.Body, "m_Enabled" ) != "0";
			var (parent, chain, pending) = Anchor( source, g, label );
			JsonObject data;
			if ( component.Type == "64" )
			{
				// Unity bakes the collider's mesh into an asset of its own; only a package FBX mesh has a model to point at.
				var mesh = Field( component.Body, "m_Mesh" );
				var meshName = byGuid.TryGetValue( GuidOf( mesh ), out var asset ) && asset.Kind == UnityAssetKind.Model ? MeshName( asset, IdOf( mesh ) ) : null;
				// A built-in primitive is not a package model either, but it has a generated model of its own.
				var model = UnityPrimitives.Find( GuidOf( mesh ), IdOf( mesh ) ) is UnityPrimitives.Shape primitiveShape
					? context.PrimitiveModelFor?.Invoke( primitiveShape.Name )
					: meshName == null ? null : context.ModelFor( asset, meshName );
				if ( asset != null && model != null && MirrorAxis( pending ) is int axis && axis >= 0 ) model = context.MirroredModelFor?.Invoke( asset, meshName, axis ) ?? model;
				if ( model == null ) { result.Warnings.Add( $"{label}: added MeshCollider uses a mesh that is not a converted model; skipped." ); continue; }
				data = ModelCollider( id, model, enabled );
			}
			else data = c.PrimitiveCollider( component, id, enabled, chain, label, ref reportedRotation, pending );
			additions.Add( (owner.Id, AddedObject( "Component", id, parent, "Components", data ), label) );
		}
		foreach ( var (type, count) in unconvertedAdded.OrderBy( u => u.Key, StringComparer.Ordinal ) )
			result.Information.Add( $"{count} {type} component(s) added to prefab instances not converted." );

		// 4. Attach the additions. Every instance stub exists by now, whichever order the scene listed them in.
		foreach ( var (owner, entry, name) in additions )
		{
			if ( !c.Stubs.TryGetValue( owner, out var stub ) ) { result.Warnings.Add( $"{name}: its prefab instance is not in the scene; skipped." ); skipped++; continue; }
			((JsonArray)stub["__PrefabInstancePatch"]["AddedObjects"]).Add( entry );
			if ( entry["ContainerProperty"].GetValue<string>() == "Children" ) nested++; else addedComponents++;
		}

		// 5. Components and objects Unity removed from an instance (m_RemovedComponents / m_RemovedGameObjects).
		foreach ( var instance in c.Instances.Values )
		{
			if ( !c.Stubs.TryGetValue( instance.Id, out var stub ) ) continue;
			var source = c.SourceOf( GuidOf( Field( instance.Body, "m_SourcePrefab" ) ), c.StubMirror.GetValueOrDefault( instance.Id, -1 ) );
			var list = (JsonArray)stub["__PrefabInstancePatch"]["RemovedObjects"];
			foreach ( var (field, type) in new[] { ("m_RemovedComponents", "Component"), ("m_RemovedGameObjects", "GameObject") } )
				foreach ( Match reference in Regex.Matches( Section( instance.Body, field ), @"\{[^}]*\}" ) )
				{
					var prefabGuid = StableGuid( $"{source.Key}:{IdOf( reference.Value )}" );
					if ( !GuidOf( reference.Value ).Equals( source.Asset.Guid, StringComparison.OrdinalIgnoreCase ) || !source.Ids.Contains( prefabGuid ) )
					{
						result.Information.Add( $"{c.InstanceName( instance )}: a removed {(type == "Component" ? "component" : "object")} is not part of the converted prefab; nothing to remove." );
						continue;
					}
					list.Add( new JsonObject { ["Id"] = new JsonObject { ["Type"] = type, ["IdValue"] = prefabGuid.ToString() } } );
					removed++;
				}
		}

		// 5b. Instances conversion never reached. Every path above stubs the instances it walks to, so one that
		// has no stub hangs under content that was lost and no root or child loop ever visited it. Counting it
		// here makes TotalInstances and LostInstances partition the scene's placements instead of understating it.
		foreach ( var instance in c.Instances.Values )
			if ( !c.Stubs.ContainsKey( instance.Id ) && !c.ConvertedWaterInstances.Contains( instance.Id ) && !skips.Has( instance.Id ) )
				skips.Loss( instance.Id, SkipCause.Unreached, c.InstanceName( instance ) );

		// 6. Sky, ambient light and fog: HDRP's Volume overrides first, then Unity's RenderSettings.
		var pipeline = UnityVolume.ScenePipeline( c.Blocks );
		// One sunless gradient sky, generated on demand by whichever fallback needs it. The engine day sky
		// this replaces bakes a sun into its EXR, so any scene that fell back to it showed two suns; a
		// gradient carries no disc and leaves the scene's one DirectionalLight as the only sun. The colours
		// come from the scene itself (see SkyGradientColours), never from a constant.
		var render = c.Blocks.FirstOrDefault( b => b.Type == "104" );
		string GradientSky( string reason, UnityAsset skybox )
		{
			var gradient = SkyGradientColours( render?.Body ?? "", skybox );
			( skyMaterialPath, skyTexturePath ) = SkyGradientPaths( scene.Path );
			skyMaterialText = SkyGradientVmat( skyTexturePath, out _, out var reference );
			skyTextureBytes = SkyGradientTga( gradient.Zenith, gradient.Horizon, gradient.Ground );
			result.Information.Add( $"{reason} A sunless gradient sky (colours from {gradient.Source}) replaces the engine day sky, whose EXR bakes a sun that would reflect beside the scene's DirectionalLight." );
			return reference;
		}
		// The shared Core Volume guid is in HDRP's component table too. On a URP scene the HDRP reader
		// must not consume those MonoBehaviours (sky/fog/exposure are HDRP profile overrides); the URP
		// reader below owns them. HDRP and Unknown scenes keep the exact unfiltered call.
		var hdrpBlocks = pipeline == UnityPipeline.Urp
			? c.Blocks.Where( b => !GuidOf( Field( b.Body, "m_Script" ) ).Equals( UnityUrp.VolumeScriptGuid, StringComparison.OrdinalIgnoreCase ) ).ToList()
			: c.Blocks;
		var environment = UnityVolume.Read( hdrpBlocks, byGuid );
		if ( pipeline == UnityPipeline.Urp )
		{
			var urpEnvironment = UnityVolume.ReadUrp( c.Blocks, byGuid );
			environment.UrpPostVolumes.AddRange( urpEnvironment.UrpPostVolumes );
			environment.Information.AddRange( urpEnvironment.Information );
		}
		result.Information.AddRange( environment.Information );
		// Exposure is a Volume override, so its EV range belongs to the scene's report, not to a camera.
		if ( environment.Exposure != null ) result.Information.Add( environment.Exposure.Note );
		// DirectionalLight.SkyColor is the ambient sky contribution (DirectionalLight.cs:16-21). Unity keeps
		// it in RenderSettings or an HDRP Volume, never on the light block, so carry that source-derived
		// colour into every generated directional light (including lights added to prefab instances).
		string sceneSkyColour = environment.Ambient != null ? Colour( environment.Ambient ) : null;
		if ( sceneSkyColour == null && c.Blocks.FirstOrDefault( b => b.Type == "104" ) is Block skyRender )
		{
			var ambient = Scalar( skyRender.Body, "m_AmbientIntensity" ).Length == 0 ? 1 : Number( skyRender.Body, "m_AmbientIntensity" );
			sceneSkyColour = Colour( Vector( skyRender.Body, "m_AmbientSkyColor", "r", "g", "b" ).Select( v => Linear( v ) * ambient ) );
		}
		if ( sceneSkyColour != null )
		{
			void SkyColour( JsonNode node )
			{
				if ( node is JsonObject obj )
				{
					if ( obj["__type"]?.GetValue<string>() == "Sandbox.DirectionalLight" ) obj["SkyColor"] = sceneSkyColour;
					foreach ( var property in obj.ToArray() )
						if ( property.Value is { } child && ( child is JsonObject || child is JsonArray ) ) SkyColour( child );
				}
				else if ( node is JsonArray array )
					foreach ( var child in array.ToArray() ) SkyColour( child );
			}
			foreach ( var node in objects.ToArray() ) SkyColour( node );
		}
		if ( environment.Sky is UnityVolume.Sky volumeSky )
		{
			result.Information.Add( volumeSky.Note );
			var skyMaterial = DefaultSky;
			var skyTint = volumeSky.Tint;
			if ( !string.IsNullOrEmpty( volumeSky.Texture ) )
			{
				skyMaterialText = SkyVmat( volumeSky.Texture, out skyMaterialPath, out var skyReference );
				skyMaterial = skyReference;
				skyTint = new[] { SkyTintR, SkyTintG, SkyTintB };
				result.Information.Add( $"Authored HDRP HDRI sky {volumeSky.Texture} is displayed by generated sky material {skyReference}; exposure biases are developer-tweakable." );
			}
			else skyMaterial = GradientSky( "The scene's Volume declares a sky that carries no texture (procedural or gradient), which s&box cannot reproduce.", null );
			objects.Add( SceneObject( $"{c.Key}:skybox", "2D Skybox", "skybox", Component( "Sandbox.SkyBox2D", StableGuid( $"{c.Key}:skybox:component" ), true, new()
			{
				["SkyIndirectLighting"] = true,
				["SkyMaterial"] = skyMaterial,
				["Tint"] = Colour( skyTint )
			} ), SkyTransform() ) );
		}
		if ( environment.Ambient != null )
			objects.Add( SceneObject( $"{c.Key}:ambient", "Ambient Light", "", Component( "Sandbox.AmbientLight", StableGuid( $"{c.Key}:ambient:component" ), true, new()
			{
				["Color"] = Colour( environment.Ambient )
			} ) ) );
		if ( environment.Fog is UnityVolume.Fog volumeFog )
		{
			result.Information.Add( "HDRP Volume fog is not emitted: the Director observed no visible fog at scene scale, and the authored Volume fog is long-range/volumetric, so it is intentionally omitted per the 2026-11-24 decision and the imported scene carries no Sandbox.Fog component." );
		}
		if ( render != null )
		{
			if ( environment.Sky == null && IdOf( Field( render.Body, "m_SkyboxMaterial" ) ) != 0 )
			{
				var guid = GuidOf( Field( render.Body, "m_SkyboxMaterial" ) );
				var builtIn = guid.Equals( BuiltInGuid, StringComparison.OrdinalIgnoreCase );
				var authored = !builtIn && byGuid.TryGetValue( guid, out var material ) ? material : null;
				var reason = authored != null
					? $"Unity skybox material {authored.Path} is not convertible to an s&box sky (its shader is not a sky shader)."
					: builtIn
						? "Unity's built-in Default-Skybox is a procedural sky whose tint is not serialized in the scene."
						: "The scene's skybox material is not in the package.";
				var gradientReference = GradientSky( reason, authored );
				objects.Add( SceneObject( $"{c.Key}:skybox", "2D Skybox", "skybox", Component( "Sandbox.SkyBox2D", StableGuid( $"{c.Key}:skybox:component" ), true, new()
				{
					["SkyIndirectLighting"] = true,
					["SkyMaterial"] = gradientReference,
					["Tint"] = "1,1,1,1"
				} ), SkyTransform() ) );
			}
			var intensity = Scalar( render.Body, "m_AmbientIntensity" ).Length == 0 ? 1 : Number( render.Body, "m_AmbientIntensity" );
			var ambientMode = Scalar( render.Body, "m_AmbientMode" );
			if ( environment.Ambient == null && ambientMode is "3" or "1" )
			{
				// Flat ambient maps directly; a trilight gradient has no counterpart, its equator colour is the middle of it.
				var colour = Vector( render.Body, ambientMode == "3" ? "m_AmbientSkyColor" : "m_AmbientEquatorColor", "r", "g", "b" ).Select( v => Linear( v ) * intensity );
				if ( ambientMode == "1" ) result.Information.Add( "Unity's gradient (trilight) ambient has no s&box equivalent; its equator colour is used as a flat ambient light." );
				objects.Add( SceneObject( $"{c.Key}:ambient", "Ambient Light", "", Component( "Sandbox.AmbientLight", StableGuid( $"{c.Key}:ambient:component" ), true, new()
				{
					["Color"] = Colour( colour )
				} ) ) );
			}
			if ( environment.Fog == null && Scalar( render.Body, "m_Fog" ) == "1" )
			{
				var mode = Scalar( render.Body, "m_FogMode" );
				var density = Number( render.Body, "m_FogDensity" );
				var start = Number( render.Body, "m_LinearFogStart" );
				// Unity's density is an extinction per metre; s&box's fog takes the distance that removes 63 %.
				var attenuation = mode == "1" ? (Number( render.Body, "m_LinearFogEnd" ) - start) / 2.15 : density <= 0 ? 0 : 1 / density;
				result.Information.Add( mode == "1"
					? "Unity's linear fog converts to Sandbox.Fog's exponential mode at the same fade distance; check its look in the editor."
					: "Unity fog converts to Sandbox.Fog's exponential mode at the same density; check its look in the editor." );
				objects.Add( SceneObject( $"{c.Key}:fog", "Fog", "", Component( "Sandbox.Fog", StableGuid( $"{c.Key}:fog:component" ), true, new()
				{
					["AttenuationDistance"] = Single( attenuation * UnitsPerMetre ),
					["Color"] = Colour( Vector( render.Body, "m_FogColor", "r", "g", "b" ).Select( Linear ) ),
					["ColorSource"] = "Constant",
					["DistanceEnabled"] = true,
					["DistanceRange"] = FogDistanceRange( Math.Max( 0, start ), attenuation ),
					["FalloffExponent"] = 1,
					["FogEnabled"] = true,
					["HeightEnabled"] = false,
					["MaximumOpacity"] = 1,
					["Mode"] = "Exponential",
					["StartDistance"] = Single( Math.Max( 0, start ) * UnitsPerMetre )
				} ) ) );
			}
		}

		// 6a-URP. URP global Volumes: one PostProcessVolume per distinct profile, with nested effects that
		// carry the SOURCE override values. This branch is entered only when the scene itself shows URP
		// evidence, so HDRP and non-URP scenes keep their existing byte-for-byte output.
		if ( pipeline == UnityPipeline.Urp )
		{
			var urpPosts = new List<UnityVolume.UrpPost>();
			foreach ( var post in environment.UrpPostVolumes )
				if ( !urpPosts.Any( p => p.ProfilePath.Equals( post.ProfilePath, StringComparison.OrdinalIgnoreCase ) ) ) urpPosts.Add( post );
			for ( var index = 0; index < urpPosts.Count; index++ )
			{
				var post = urpPosts[index];
				var key = $"{c.Key}:urppostprocessing:{index}";
				var volume = Component( "Sandbox.PostProcessVolume", StableGuid( $"{key}:component" ), true, new()
				{
					["BlendWeight"] = Single( Math.Clamp( post.Weight, 0, 1 ) ),
					["Priority"] = post.Priority,
					["SceneVolume"] = new JsonObject { ["Type"] = "Infinite" }
				} );
				// The Volume's GameObject already exists in the output; its fileID (not the MonoBehaviour's)
				// keys c.Transforms, so attaching there keeps Unity's authored placement exactly.
				var node = Find( objects, StableGuid( $"{c.Key}:{post.ObjectId}" ).ToString() );
				if ( node is { } existing && existing["__PrefabInstancePatch"] == null && existing["Components"] is JsonArray existingComponents )
				{
					existingComponents.Add( volume );
					if ( string.IsNullOrEmpty( existing["Tags"]?.GetValue<string>() ) ) existing["Tags"] = "postprocess";
				}
				else
				{
					var place = c.Transforms.GetValueOrDefault( post.ObjectId ) is Block volumeTransform ? ToSbox( Local( volumeTransform.Body ) ) : ToSbox( NoTransform );
					node = SceneObject( key, post.Name, "postprocess", volume, place );
					objects.Add( node );
				}
				var children = (JsonArray)node["Children"];
				foreach ( var effect in UrpEffects( $"{key}:effect", post ) )
				{
					var type = effect["__type"]?.GetValue<string>();
					children.Add( SceneObject( $"{key}:effect:{type}", type[(type.LastIndexOf( '.' ) + 1)..], "", (JsonObject)effect ) );
				}
				result.Information.Add( $"Post-process volume {post.Name} ({post.ProfileName}) emits URP SOURCE override values on nested effect objects: " +
					$"Bloom Strength {post.BloomStrength?.ToString( "R", CultureInfo.InvariantCulture ) ?? "not overridden"} (engine Camera.prefab template default 1), " +
					$"Vignette Intensity {post.VignetteIntensity?.ToString( "R", CultureInfo.InvariantCulture ) ?? "not overridden"}, " +
					$"AmbientOcclusion Intensity {post.AoIntensity?.ToString( "R", CultureInfo.InvariantCulture ) ?? "not overridden"} (template default 1), " +
					$"{( post.TonemapMode >= 0
						? $"Tonemapping mode {post.TonemapMode} -> {UrpTonemap( post.TonemapMode )} with {UrpNeutralExposureCompensationEv} EV for Neutral (template {TonemappingMode} / {TonemappingExposureCompensation} EV)"
						: "Tonemapping not overridden" )}. Template values were NOT copied onto this volume." );
				UnityVolume.AddUrpPostNotes( post, result.Information );
			}
		}

		// 6b. Post-processing: one PostProcessVolume per distinct global profile, with the mapped effects on child
		// objects. PostProcessSystem collects effects from the volume object and its descendants, so the volume
		// itself carries only Priority, BlendWeight and an infinite (global) SceneVolume.
		var posts = new List<UnityVolume.VolumePost>();
		foreach ( var post in environment.PostVolumes )
			if ( !posts.Any( p => p.ProfilePath.Equals( post.ProfilePath, StringComparison.OrdinalIgnoreCase ) ) ) posts.Add( post );
		for ( var index = 0; index < posts.Count; index++ )
		{
			var post = posts[index];
			var key = $"{c.Key}:postprocessing:{index}";
			var volume = Component( "Sandbox.PostProcessVolume", StableGuid( $"{key}:component" ), true, new()
			{
				["BlendWeight"] = Single( Math.Clamp( post.Weight, 0, 1 ) ),
				["Priority"] = post.Priority,
				["SceneVolume"] = new JsonObject { ["Type"] = "Infinite" }
			} );
			// The Unity Volume's own object is already in the output (its script was not converted), so the volume
			// component attaches to it: one object per volume, at the transform Unity gave it. A Volume inside a
			// prefab instance has no plain node to attach to and keeps a root of its own.
			var node = Find( objects, StableGuid( $"{c.Key}:{post.ObjectId}" ).ToString() );
			if ( node is { } existing && existing["__PrefabInstancePatch"] == null && existing["Components"] is JsonArray existingComponents )
			{
				existingComponents.Add( volume );
				if ( string.IsNullOrEmpty( existing["Tags"]?.GetValue<string>() ) ) existing["Tags"] = "postprocess";
			}
			else
			{
				var place = c.Transforms.GetValueOrDefault( post.ObjectId ) is Block volumeTransform ? ToSbox( Local( volumeTransform.Body ) ) : ToSbox( NoTransform );
				node = SceneObject( key, post.Name, "postprocess", volume, place );
				objects.Add( node );
			}
			var children = (JsonArray)node["Children"];
			void Effect( string name, string type, Dictionary<string, JsonNode> properties ) =>
				children.Add( SceneObject( $"{key}:{type}", name, "", Component( type, StableGuid( $"{key}:{type}:component" ), true, properties ) ) );
			// The camera GameObject now carries the engine template's four enabled effects. The volume's
			// children use the SAME values: PostProcessSystem collects effects from the camera and its
			// descendants as well as from volumes, so a disabled Hable/Bloom/SSAO child would fight the
			// enabled camera stack. The source's post values are still reported by AddPostNotes below.
			var effectNames = new Dictionary<string, string>( StringComparer.Ordinal )
			{
				["Sandbox.Bloom"] = "Bloom",
				["Sandbox.ScreenSpaceReflections"] = "Screen Space Reflections",
				["Sandbox.AmbientOcclusion"] = "Ambient Occlusion",
				["Sandbox.Tonemapping"] = "Tonemapping"
			};
			foreach ( var effect in CameraPostEffects( $"{key}:volume" ) )
			{
				var type = effect["__type"]?.GetValue<string>();
				children.Add( SceneObject( $"{key}:volume:{type}", effectNames[type], "", (JsonObject)effect ) );
			}
			if ( post.Dof ) Effect( "Depth of Field", "Sandbox.DepthOfField", new()
			{
				["FocalDistance"] = Single( post.FocalDistance * UnitsPerMetre ),
				["FocusRange"] = Single( post.FocusRange * UnitsPerMetre )
			} );
			result.Information.Add( $"Post-process volume {post.Name} emits the engine Camera.prefab template effect values (Bloom Strength/Threshold 1, SSAO Intensity 1, Tonemapping {TonemappingMode} with ExposureCompensation {TonemappingExposureCompensation}); the source's authored post values are reported below, not applied." );
			// Reported per emitted volume, so two Unity Volumes sharing a profile (one PostProcessVolume) are one line.
			UnityVolume.AddPostNotes( post, result.Information );
		}

		// 7. What the scene's own objects carry that has no conversion.
		var unconverted = new Dictionary<string, List<string>>();
		// Ported scripts that became real components, counted per generated type for one report line.
		var portedScripts = new Dictionary<string, int>( StringComparer.Ordinal );
		foreach ( var block in c.Blocks )
		{
			if ( block.Stripped || block.Type is "1" or "4" or "224" or "1001" or "29" or "104" or "157" or "196" or "1660057539" || Convertible( block.Type ) ) continue;
			if ( block.Type is "218" or "154" && c.Context.TerrainFor?.Invoke( GuidOf( Field( block.Body, "m_TerrainData" ) ) ) != null ) continue;
			// HDRP light and camera components are read by the light and camera conversion, Volume and
			// StaticLightingSky by the environment step, and planar probes and decal projectors by the HDRP
			// report, which name them in their own lines; counting them here would report them twice as
			// anonymous scripts.
			// URP volumes are read by the environment step above; without this they would also appear
			// as anonymous "MonoBehaviour (script)" components on the same object. HDRP counts unchanged.
			if ( pipeline == UnityPipeline.Urp && GuidOf( Field( block.Body, "m_Script" ) ).Equals( UnityUrp.VolumeScriptGuid, StringComparison.OrdinalIgnoreCase ) ) continue;
			if ( block.Type == "114" && UnityHdrp.Component( GuidOf( Field( block.Body, "m_Script" ) ) )?.Kind is HdrpComponentKind.Volume or HdrpComponentKind.StaticLightingSky or HdrpComponentKind.Light or HdrpComponentKind.Camera or HdrpComponentKind.PlanarReflectionProbe or HdrpComponentKind.DecalProjector or HdrpComponentKind.ReflectionProbe ) continue;
			if ( c.ById.GetValueOrDefault( IdOf( Field( block.Body, "m_GameObject" ) ) ) is not { Type: "1", Stripped: false } go ) continue;
			// A ported script became a real component on the object, so it is not an unconverted block.
			if ( block.Type == "114" && UnityScriptPort.Resolve( GuidOf( Field( block.Body, "m_Script" ) ) ) is { } port && c.Context.CodePorted?.Invoke( port.Guid ) == true )
			{
				portedScripts[port.EmittedType] = portedScripts.GetValueOrDefault( port.EmittedType ) + 1;
				continue;
			}
			var name = TypeName( block.Type, block.Body );
			if ( !unconverted.TryGetValue( name, out var owners ) ) unconverted[name] = owners = new();
			owners.Add( Scalar( go.Body, "m_Name" ) );
		}
		foreach ( var (type, owners) in unconverted.OrderBy( u => u.Key, StringComparer.Ordinal ) )
		{
			var names = owners.Distinct().ToArray();
			result.Information.Add( $"{owners.Count} {type} component(s) on scene objects not converted ({string.Join( ", ", names.Take( 5 ) )}{(names.Length > 5 ? ", …" : "")})." );
		}
		result.Information.Add( "Lightmaps, light probes, the navigation mesh and occlusion culling data are not converted." );
		if ( portedScripts.Count > 0 )
			result.Information.Add( $"{portedScripts.Values.Sum()} ported script component(s) are generated components on scene objects: " +
				string.Join( ", ", portedScripts.OrderBy( p => p.Key, StringComparer.Ordinal ).Select( p => $"{p.Key} x{p.Value}" ) ) + "." );
		// Reflection probes do convert; planar probes, decal projectors and light-layer masks do not, and are
		// named once per scene with their counts rather than turned into a component s&box does not have.
		UnityHdrpProbes.Report( c.Blocks, byGuid, result.Information );
		c.ReportBuiltins();
		c.ReportHdrp();
		// Counted here from every non-stripped type-114 block. The census names only blocks it can attribute
		// to a GameObject, so on a lossy scene its component lines can be lower than this total; HDRP keeps
		// light units, probe settings and Volume overrides in these MonoBehaviours, not in the Unity components.
		var hdrp = UnityHdrp.Count( c.Blocks.Where( b => !b.Stripped && b.Type == "114" ).Select( b => GuidOf( Field( b.Body, "m_Script" ) ) ) );

		var properties = SceneProperties();
		((JsonObject)properties["Metadata"])["Title"] = Path.GetFileNameWithoutExtension( scene.Path );
		var document = new JsonObject
		{
			["__guid"] = StableGuid( $"scene:{c.Key}" ).ToString(),
			["GameObjects"] = objects,
			["SceneProperties"] = properties,
			["ResourceVersion"] = 3,
			["Title"] = null,
			["Description"] = null,
			["__references"] = new JsonArray(),
			["__version"] = 3
		};
		// Every placement the scene refers to: the PrefabInstance blocks it holds, plus a stripped object naming an
		// instance the file lost (that placement is still in the scene, and conversion reports it as lost).
		var placements = c.Instances.Keys.ToHashSet();
		placements.UnionWith( c.StrippedInstance.Values.Where( id => id != 0 && !placements.Contains( id ) ) );
		return new SceneResult
		{
			Json = document.ToJsonString( new JsonSerializerOptions { WriteIndented = true } ),
			Statistics = new( roots, c.Stubs.Count, nested, addedComponents, removed, skipped, placements.Count, skips.Count, skips ),
			Hdrp = hdrp,
			Information = result.Information,
			Warnings = result.Warnings,
			Issues = result.Issues,
			SkyMaterialPath = skyMaterialPath,
			SkyMaterialText = skyMaterialText,
			SkyTexturePath = skyTexturePath,
			SkyTextureBytes = skyTextureBytes
		};
	}

	/// <summary>The scene's root objects (PrefabInstance and Transform fileIDs) in Unity's order: SceneRoots (2022+),
	/// else m_RootOrder (as a transform field or an instance override), else file order. Anything the list misses follows.</summary>
	static List<long> RootOrder( Converter c )
	{
		var candidates = c.Instances.Values.Where( i => IdOf( Field( i.Body, "m_TransformParent" ) ) == 0 ).Select( i => i.Id ).Concat( c.Roots.Select( t => t.Id ) ).ToHashSet();
		var fileOrder = c.Blocks.Where( b => candidates.Contains( b.Id ) ).Select( b => b.Id ).Distinct().ToList();
		List<long> order;
		if ( c.Blocks.FirstOrDefault( b => b.Type == "1660057539" ) is Block sceneRoots )
			order = Regex.Matches( Section( sceneRoots.Body, "m_Roots" ), @"fileID:\s*(-?[0-9]+)" ).Select( m => long.Parse( m.Groups[1].Value, CultureInfo.InvariantCulture ) ).Where( candidates.Contains ).Distinct().ToList();
		else
		{
			double RootOrderOf( long id )
			{
				var block = c.ById[id];
				if ( block.Type != "1001" ) return Number( block.Body, "m_RootOrder" );
				var order = Regex.Match( block.Body, @"(?m)^\s*propertyPath:\s*m_RootOrder\s*\r?\n\s*value:[ \t]*([-0-9.eE+]+)" );
				return order.Success && double.TryParse( order.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v ) ? v : 0;
			}
			order = fileOrder.Select( ( id, index ) => (id, index) ).OrderBy( x => RootOrderOf( x.id ) ).ThenBy( x => x.index ).Select( x => x.id ).ToList();
		}
		var listed = order.ToHashSet();
		order.AddRange( fileOrder.Where( id => !listed.Contains( id ) ) );
		return order;
	}

	/// <summary>The Unity placement of a source prefab's object relative to the prefab root: the composition of the
	/// locals from the root's child down to the object.</summary>
	static UnityTransform PathTo( Converter.Source source, long objectId )
	{
		var locals = new List<UnityTransform>();
		var seen = new HashSet<long>();
		for ( var id = objectId; id != 0 && id != source.RootObject && seen.Add( id ); id = source.Parents.GetValueOrDefault( id ) )
			if ( source.Transforms.TryGetValue( id, out var transform ) ) locals.Add( Local( transform.Body ) );
		var path = NoTransform;
		for ( var i = locals.Count - 1; i >= 0; i-- ) path = Compose( path, locals[i] );
		return path;
	}

	static string NameOf( Converter c, Block transform ) => c.ById.GetValueOrDefault( IdOf( Field( transform.Body, "m_GameObject" ) ) ) is { Type: "1" } go ? Scalar( go.Body, "m_Name" ) : transform.Id.ToString( CultureInfo.InvariantCulture );

	static JsonObject AddedObject( string type, Guid id, Guid parent, string container, JsonObject data ) => new()
	{
		["Id"] = new JsonObject { ["Type"] = type, ["IdValue"] = id.ToString() },
		["Parent"] = new JsonObject { ["Type"] = "GameObject", ["IdValue"] = parent.ToString() },
		["PreviousElement"] = null,
		["ContainerProperty"] = container,
		["IsContainerArray"] = true,
		["Data"] = data
	};

	static JsonObject SceneObject( string key, string name, string tags, JsonObject component ) =>
		SceneObject( key, name, tags, component, ToSbox( NoTransform ) );

	static JsonObject SceneObject( string key, string name, string tags, JsonObject component, UnityTransform transform )
	{
		var node = GameObject( StableGuid( key ), name, transform, true );
		node["Tags"] = tags;
		((JsonArray)node["Components"]).Add( component );
		return node;
	}

	/// <summary>A fresh identity-space transform whose yaw is the source-authored sky rotation.
	/// Never mutates the shared NoTransform record's arrays.</summary>
	static UnityTransform SkyTransform()
	{
		var halfTurn = ( SkyRotationDegrees + SkyRotationOffsetDegrees ) * Math.PI / 360.0;
		return new UnityTransform( new double[3],
			new[] { 0d, 0d, Math.Sin( halfTurn ), Math.Cos( halfTurn ) }, new[] { 1d, 1d, 1d } );
	}

	/// <summary>URP 17.7 TonemappingMode -> s&amp;box Tonemapping.Mode (unity_6_7_to_sbox.md:37-40).
	/// All four cases are NEW MAPPINGS: only ACES/AgX are name matches; Neutral and None are the
	/// documented closest s&amp;box curves, not recovered source values.</summary>
	static string UrpTonemap( int mode ) => mode switch
	{
		0 => UrpNoneTonemapMode,
		1 => "HableFilmic",
		2 => "ACES",
		3 => "AgX",
		_ => "HableFilmic"
	};

	/// <summary>
	/// The engine effect components for one URP profile. Returns a FRESH UNPARENTED list: JsonNode has
	/// exactly one parent, and the caller adds each component to a generated GameObject. A field whose
	/// m_OverrideState was 0 is absent from the source and is NOT written here; the engine's own default
	/// applies and the report says the field was not overridden.
	/// </summary>
	static List<JsonObject> UrpEffects( string key, UnityVolume.UrpPost post )
	{
		var effects = new List<JsonObject>();
		if ( post.Bloom )
		{
			var properties = new Dictionary<string, JsonNode>();
			if ( post.BloomStrength.HasValue ) properties["Strength"] = Single( Math.Clamp( post.BloomStrength.Value, 0, UrpBloomStrengthMax ) );
			if ( post.BloomThreshold.HasValue ) properties["Threshold"] = Single( Math.Clamp( post.BloomThreshold.Value, 0, UrpBloomThresholdMax ) );
			if ( post.BloomTint != null ) properties["Tint"] = Colour( post.BloomTint );
			effects.Add( Component( "Sandbox.Bloom", StableGuid( $"{key}:bloom" ), true, properties ) );
		}
		if ( post.Vignette )
		{
			var properties = new Dictionary<string, JsonNode>();
			if ( post.VignetteIntensity.HasValue ) properties["Intensity"] = Single( Math.Clamp( post.VignetteIntensity.Value, 0, 1 ) );
			if ( post.VignetteColor != null ) properties["Color"] = Colour( post.VignetteColor );
			if ( post.VignetteCenter != null ) properties["Center"] = Join( post.VignetteCenter );
			// NEW MAPPING: engine Smoothness/Roundness share URP's 0..1 units; URP's rounded is 0/1.
			if ( post.VignetteSmoothness.HasValue ) properties["Smoothness"] = Single( Math.Clamp( post.VignetteSmoothness.Value, 0, 1 ) );
			if ( post.VignetteRounded.HasValue ) properties["Roundness"] = Single( Math.Clamp( post.VignetteRounded.Value, 0, 1 ) );
			effects.Add( Component( "Sandbox.Vignette", StableGuid( $"{key}:vignette" ), true, properties ) );
		}
		if ( post.Ao )
		{
			var properties = new Dictionary<string, JsonNode>();
			// NEW MAPPING: URP SSAO intensity is already 0..1 and means the same thing as the engine's;
			// the scale factor exists so a developer can retune it without touching source reading.
			if ( post.AoIntensity.HasValue ) properties["Intensity"] = Single( Math.Clamp( post.AoIntensity.Value * UrpSsaoIntensityScale, 0, 1 ) );
			effects.Add( Component( "Sandbox.AmbientOcclusion", StableGuid( $"{key}:ao" ), true, properties ) );
		}
		if ( post.ColorAdjustments )
		{
			var properties = new Dictionary<string, JsonNode>();
			var divisor = Math.Max( 1e-9, UrpColorAdjustmentDivisor );
			// NEW MAPPING range remap: URP -100..100 (neutral 0) -> engine 0..2 (neutral 1).
			if ( post.ColorContrast.HasValue ) properties["Contrast"] = Single( Math.Clamp( 1 + post.ColorContrast.Value / divisor, 0, 2 ) );
			if ( post.ColorSaturation.HasValue ) properties["Saturation"] = Single( Math.Clamp( 1 + post.ColorSaturation.Value / divisor, 0, 2 ) );
			effects.Add( Component( "Sandbox.ColorAdjustments", StableGuid( $"{key}:coloradjustments" ), true, properties ) );
		}
		if ( post.TonemapMode >= 0 )
		{
			var properties = new Dictionary<string, JsonNode>
			{
				["Mode"] = UrpTonemap( post.TonemapMode ),
				["AutoExposureEnabled"] = UrpTonemapAutoExposureEnabled,
				["ExposureMethod"] = "RGB"
			};
			// NEW MAPPING from unity_6_7_to_sbox.md:38: Neutral matches with +1.58 EV.
			if ( post.TonemapMode == 1 ) properties["ExposureCompensation"] = Single( Math.Clamp( UrpNeutralExposureCompensationEv, -UrpNeutralExposureClampEv, UrpNeutralExposureClampEv ) );
			effects.Add( Component( "Sandbox.Tonemapping", StableGuid( $"{key}:tonemapping" ), true, properties ) );
		}
		return effects;
	}

	/// <summary>The engine Camera.prefab's four post effects, with identical values on the camera and on
	/// PostProcessVolume children. `key` makes each instance's GUID deterministic and unique.</summary>
	static List<JsonObject> CameraPostEffects( string key )
	{
		var effects = new List<JsonObject>();
		effects.Add( Component( "Sandbox.Bloom", StableGuid( $"{key}:bloom" ), true, new()
		{
			["Mode"] = "Additive",
			["Strength"] = Single( 1 ),
			["Threshold"] = Single( 1 ),
			["Tint"] = "1,1,1,1"
		} ) );
		effects.Add( Component( "Sandbox.ScreenSpaceReflections", StableGuid( $"{key}:ssr" ), true, new() ) );
		effects.Add( Component( "Sandbox.AmbientOcclusion", StableGuid( $"{key}:ao" ), true, new()
		{
			["FalloffRange"] = Single( 1 ),
			["Intensity"] = Single( 1 ),
			["Radius"] = Single( 128 ),
			["ThinCompensation"] = Single( 5 )
		} ) );
		effects.Add( Component( "Sandbox.Tonemapping", StableGuid( $"{key}:tonemapping" ), true, new()
		{
			["AutoExposureEnabled"] = true,
			["ExposureCompensation"] = Single( TonemappingExposureCompensation ),
			["ExposureMethod"] = "RGB",
			["MaximumExposure"] = Single( 3 ),
			["MinimumExposure"] = Single( 1 ),
			["Mode"] = TonemappingMode,
			["Rate"] = Single( 1 )
		} ) );
		return effects;
	}

	static bool Convertible( string type ) => type is "33" or "23" or "64" or "65" or "135" or "136" or "137" or "95" or "20" or "81" or "108" or "215";

	/// <summary>The node with this GUID anywhere in a scene's tree, or null. A prefab instance stub has no
	/// Components array of its own, so a caller attaching a component must still check for one.</summary>
	static JsonObject Find( JsonArray nodes, string guid )
	{
		foreach ( var entry in nodes )
		{
			if ( entry is not JsonObject node ) continue;
			if ( node["__guid"]?.GetValue<string>() == guid ) return node;
			if ( node["Children"] is JsonArray children && Find( children, guid ) is { } found ) return found;
		}
		return null;
	}

	/// <summary>
	/// A Unity class id as the report names it. A MonoBehaviour only means something through the script
	/// it names, so <paramref name="body"/> is consulted for the known pipeline components; without it
	/// the line stays the generic one.
	/// </summary>
	static string TypeName( string type, string body = null ) => type switch
	{
		"114" => (body == null ? null : ScriptName( body )) ?? "MonoBehaviour (script)", "124" => "Behaviour (flare layer)", "215" => "ReflectionProbe", "82" => "AudioSource",
		"198" => "ParticleSystem", "199" => "ParticleSystemRenderer", "223" => "Canvas", "54" => "Rigidbody", "111" => "Animation",
		"218" => "Terrain", "154" => "TerrainCollider", "212" => "SpriteRenderer", "102" => "TextMesh", "120" => "LineRenderer",
		"96" => "TrailRenderer", "146" => "WheelCollider", "143" => "CharacterController", "258" => "LightProbeGroup", "89" => "Cubemap",
		"205" => "LODGroup", "222" => "CanvasRenderer", "224" => "RectTransform", "1" => "GameObject", "4" => "Transform",
		_ => $"Unity type {type}"
	};

	// ---- components ----------------------------------------------------------------------------------------------

	/// <summary>The script a MonoBehaviour names: the ported generated type when one exists, else the known
	/// pipeline component name. Readability only; the component itself is emitted by the converter.</summary>
	static string ScriptName( string body )
	{
		var guid = GuidOf( Field( body, "m_Script" ) );
		return UnityScriptPort.Resolve( guid )?.EmittedType ?? UnityHdrp.ComponentName( guid );
	}

	/// <summary>
	/// Current engine component versions, from Sandbox.Engine/Scene/Components (Light.cs:18, Fog.cs:34,
	/// EnvmapProbe.Upgrade.cs:7, Bloom.cs:110, Tonemapping.cs:101, AmbientOcclusion.cs:16). Components
	/// absent from this table have version 0 and the editor writes no __version key for them.
	/// </summary>
	static readonly IReadOnlyDictionary<string, int> ComponentVersions = new Dictionary<string, int>( StringComparer.Ordinal )
	{
		["Sandbox.AmbientOcclusion"] = 1,
		["Sandbox.Bloom"] = 1,
		["Sandbox.DirectionalLight"] = 1,
		["Sandbox.EnvmapProbe"] = 1,
		["Sandbox.Fog"] = 1,
		["Sandbox.PointLight"] = 1,
		["Sandbox.SpotLight"] = 1,
		["Sandbox.Terrain"] = 1,
		["Sandbox.Tonemapping"] = 3,
	};

	/// <summary>A component as the editor writes one: header keys, then every property and callback in name order.</summary>
	internal static JsonObject Component( string type, Guid id, bool enabled, Dictionary<string, JsonNode> properties )
	{
		var component = new JsonObject { ["__type"] = type, ["__guid"] = id.ToString(), ["__enabled"] = enabled, ["Flags"] = 0 };
		// Emit the version the engine currently authors, so a generated component is never fed through
		// the JsonUpgrader chain (Fog's v1 upgrader, for instance, rewrites StartDistance/EndDistance).
		if ( ComponentVersions.TryGetValue( type, out var version ) ) component["__version"] = version;
		foreach ( var callback in new[] { "OnComponentDestroy", "OnComponentDisabled", "OnComponentEnabled", "OnComponentFixedUpdate", "OnComponentStart", "OnComponentUpdate" } ) properties[callback] = null;
		foreach ( var (key, value) in properties.OrderBy( p => p.Key, StringComparer.Ordinal ) ) component[key] = value;
		return component;
	}

	static JsonNode Single( double value ) => JsonValue.Create( (float)value );

	/// <summary>sRGB to linear per channel; s&amp;box colours are linear floats.</summary>
	internal static double ToLinear( double c ) => Linear( c );
	static double Linear( double c ) => c <= 0.04045 ? c / 12.92 : Math.Pow( (c + 0.055) / 1.055, 2.4 );

	/// <summary>r,g,b,a with five decimals, enough for a colour and stable across platforms.</summary>
	static string Colour( IEnumerable<double> rgb ) => Join( rgb.Select( v => Math.Round( v, 5 ) ).Append( 1 ).ToArray() );

	/// <summary>
	/// Fog's current DistanceRange (Fog.cs:96). The importer emits exponential fog, where AttenuationDistance
	/// removes ~63% and three of them ~95%; carrying the start and that endpoint makes the vector meaningful
	/// if an editor user switches modes, and keeps Fog's v1 upgrader from rewriting the component on load.
	/// </summary>
	static string FogDistanceRange( double start, double attenuation ) => Join( new[] { start, start + 3 * attenuation } );

	/// <summary>Unity 6000.3 Mathf.CorrelatedColorTemperatureToRGB sampled every 500 K (fewer steps above 10000 K):
	/// kelvin, r, g, b. Linear interpolation stays within 0.009 of Unity. Not linearised: Unity multiplies the
	/// light's linear colour by this factor as it is.</summary>
	static readonly double[][] Temperatures =
	{
		new[] { 1000, 1, 0.0416116, 0.00333669 }, new[] { 1500, 1, 0.146938, 0 }, new[] { 2000, 1, 0.253856, 0.0133016 }, new[] { 2500, 1, 0.358414, 0.066929 },
		new[] { 3000, 1, 0.457798, 0.147839 }, new[] { 3500, 1, 0.550245, 0.24998 }, new[] { 4000, 1, 0.634856, 0.366719 }, new[] { 4500, 1, 0.711371, 0.491717 },
		new[] { 5000, 1, 0.779967, 0.619521 }, new[] { 5500, 1, 0.841093, 0.745848 }, new[] { 6000, 1, 0.89534, 0.86761 }, new[] { 6500, 1, 0.943362, 0.98279 },
		new[] { 7000, 0.910237, 0.90006, 1 }, new[] { 7500, 0.826545, 0.85172, 1 }, new[] { 8000, 0.76165, 0.812576, 1 }, new[] { 8500, 0.709879, 0.780241, 1 },
		new[] { 9000, 0.667633, 0.753088, 1 }, new[] { 9500, 0.632521, 0.72997, 1 }, new[] { 10000, 0.602889, 0.710056, 1 }, new[] { 11000, 0.555661, 0.677519, 1 },
		new[] { 12000, 0.519747, 0.652082, 1 }, new[] { 13000, 0.491563, 0.631673, 1 }, new[] { 14000, 0.468894, 0.614956, 1 }, new[] { 15000, 0.450297, 0.601027, 1 },
		new[] { 17500, 0.415885, 0.574693, 1 }, new[] { 20000, 0.392443, 0.556273, 1 }, new[] { 25000, 0.36314, 0.532518, 1 }, new[] { 30000, 0.34621, 0.518215, 1 },
		new[] { 40000, 0.329113, 0.502752, 1 },
	};

	static double[] Temperature( double kelvin )
	{
		kelvin = Math.Clamp( kelvin, Temperatures[0][0], Temperatures[^1][0] );
		for ( var i = 0; i < Temperatures.Length - 1; i++ )
		{
			var (a, b) = (Temperatures[i], Temperatures[i + 1]);
			if ( kelvin < a[0] || kelvin > b[0] ) continue;
			var t = (kelvin - a[0]) / (b[0] - a[0]);
			return new[] { a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t, a[3] + (b[3] - a[3]) * t };
		}
		return new double[] { 1, 1, 1 };
	}

	/// <summary>Unity Camera (class 20). Unity's field of view is vertical by default and stays so; near/far planes
	/// convert to inches within the component's ranges; the sky always draws behind, so ClearFlags is All.
	/// An HDRP camera carries HDAdditionalCameraData (<paramref name="hd"/>, null for a non-HDRP camera): its
	/// clear-colour mode picks between the sky and backgroundColorHDR, clearDepth drops the depth clear, and
	/// the antialiasing mode maps to s&amp;box's single on/off flag. The volume mask and physical camera
	/// settings have no CameraComponent counterpart and are reported by <see cref="UnityHdrpLighting.Report"/>.
	/// A URP camera carries UniversalAdditionalCameraData (<paramref name="urp"/>, null on other pipelines):
	/// m_RenderPostProcessing, m_Antialiasing and m_ClearDepth are NEW MAPPINGS, all developer-tweakable in
	/// <see cref="UnityUrp"/> and only applied when the caller has gated on Pipeline == Urp. Every other
	/// URP-only field is reported with its source value, never approximated.
	/// The returned list holds the camera and the four engine-template post effects, all on this GameObject.</summary>
	internal static List<JsonObject> Camera( Guid id, string body, string hd, string urp, string label, bool enabled, bool main, List<string> report )
	{
		var orthographic = Scalar( body, "orthographic" ) == "1";
		// ClearColorMode: 0 Sky, 1 Color, 2 None. Only Color carries an authored background; HDRP stores it linear.
		var solid = hd != null && (int)Number( hd, "clearColorMode" ) == 1;
		var background = solid
			? Vector( hd, "backgroundColorHDR", "r", "g", "b" )
			: Vector( body, "m_BackGroundColor", "r", "g", "b" ).Select( Linear );
		// ClearFlags "Color" clears colour but leaves depth, matching a clearDepth of 0 in either pipeline.
		var colourOnly = hd != null && Scalar( hd, "clearDepth" ) == "0"
			|| urp != null && UnityUrp.MapClearDepth && Scalar( urp, "m_ClearDepth" ) == "0";
		var postProcessing = urp == null || !UnityUrp.MapRenderPostProcessing
			? true
			: UnityPrefabExport.Scalar( urp, "m_RenderPostProcessing" ) is { Length: > 0 } authored && authored != "0";
		var properties = new Dictionary<string, JsonNode>
		{
			["BackgroundColor"] = Colour( background ),
			["ClearFlags"] = colourOnly ? "Color" : "All",
			["EnablePostProcessing"] = postProcessing,
			["FieldOfView"] = Single( Math.Clamp( Scalar( body, "field of view" ).Length == 0 ? 60 : Number( body, "field of view" ), 1, 179 ) ),
			["FovAxis"] = Scalar( body, "m_FOVAxisMode" ) == "1" ? "Horizontal" : "Vertical",
			["IsMainCamera"] = main,
			["Orthographic"] = orthographic,
			["OrthographicHeight"] = Single( orthographic ? Number( body, "orthographic size" ) * 2 * UnitsPerMetre : 1204 ),
			["Priority"] = 1,
			["RenderExcludeTags"] = "",
			["RenderTags"] = "",
			["TargetEye"] = "None",
			["Viewport"] = "0,0,1,1",
			["ZFar"] = Single( Math.Clamp( Number( body, "far clip plane" ) * UnitsPerMetre, 1, 100000 ) ),
			["ZNear"] = Single( Math.Clamp( Number( body, "near clip plane" ) * UnitsPerMetre, 1, 1000 ) )
		};
		// AntialiasingMode: 0 None, 1 FXAA, 2 TAA, 3 SMAA. s&amp;box has one flag, so any non-zero mode enables it.
		// Only an HDRP or a gated URP camera writes the key; a plain Unity camera keeps the editor's own set.
		if ( hd != null ) properties["DisableAntiAliasing"] = Number( hd, "antialiasing" ) == 0;
		else if ( urp != null && UnityUrp.MapAntialiasing ) properties["DisableAntiAliasing"] = Number( urp, "m_Antialiasing" ) == 0;
		if ( urp != null && report != null )
		{
			UnityUrp.ReportUnmapped( urp, label, "Camera", report );
			var antiAliasText = !UnityUrp.MapAntialiasing
				? "DisableAntiAliasing not mapped (MapAntialiasing off)"
				: (Number( urp, "m_Antialiasing" ) == 0).ToString();
			report.Add( $"{label}: URP m_RenderPostProcessing={UnityPrefabExport.Scalar( urp, "m_RenderPostProcessing" )} -> EnablePostProcessing={postProcessing}; m_Antialiasing={UnityPrefabExport.Scalar( urp, "m_Antialiasing" )} -> DisableAntiAliasing={antiAliasText}; m_ClearDepth={UnityPrefabExport.Scalar( urp, "m_ClearDepth" )} -> ClearFlags={(colourOnly ? "Color" : "All")}." );
		}
		var components = new List<JsonObject> { Component( "Sandbox.CameraComponent", id, enabled, properties ) };
		components.AddRange( CameraPostEffects( id.ToString() ) );
		return components;
	}

	/// <summary>Unity AudioListener (class 81).</summary>
	internal static JsonObject AudioListener( Guid id, bool enabled ) => Component( "Sandbox.AudioListener", id, enabled, new() { ["UseCameraDirection"] = true } );

	/// <summary>Unity Light (class 108): directional, point and spot lights. Unity (linear colour space, as every URP
	/// project) lights with linear(m_Color) × colour temperature as the tint, and keeps m_Intensity as a
	/// SEPARATE multiplier: Light.cs:144-172,204-223 applies rendered = LightColor * Intensity *
	/// normalized Temperature. The importer therefore writes the tint into LightColor and the source
	/// intensity into Intensity instead of folding brightness into the colour string. Point and spot
	/// brightness is approximate: Unity's intensity is a unit-based multiplier, s&amp;box attenuates the
	/// colour over Radius. An HDRP light takes its intensity from HDAdditionalLightData through
	/// <see cref="UnityHdrpLighting"/>; <paramref name="hd"/> is that component's body, or null for a
	/// non-HDRP light. Area lights return null. The colour temperature stays baked into the tint so the
	/// engine's 6500 K neutral default does not apply the curve twice.
	/// </summary>
	internal static JsonObject Light( Guid id, string body, string hd, string urp, string label, bool enabled,
		out string tag, out UnityHdrpLighting.Converted converted, List<string> report )
	{
		tag = null;
		if ( urp != null && report != null ) UnityUrp.ReportUnmapped( urp, label, "Light", report );
		var type = (int)Number( body, "m_Type" );
		converted = UnityHdrpLighting.Read( hd, type );
		if ( type is not (0 or 1 or 2) ) return null;
		var colour = Vector( body, "m_Color", "r", "g", "b" ).Select( Linear ).ToArray();
		// Colour temperature is on the Unity Light and is applied exactly once, here; the HD component has none.
		if ( Scalar( body, "m_UseColorTemperature" ) == "1" ) colour = Multiply( colour, Temperature( Number( body, "m_ColorTemperature" ) ) );
		var intensity = converted.Hdrp && !converted.ReportOnly
			? converted.Intensity
			: Scalar( body, "m_Intensity" ).Length == 0 ? 1 : Number( body, "m_Intensity" );
		// The engine setter clamps non-finite intensity to 1 and negative to 0 (Light.cs:166); match it here
		// so the serialized value is the one the editor will show, not a value that changes on load.
		var brightness = double.IsFinite( intensity ) ? Math.Max( 0, intensity ) : 1;
		var lightColour = Colour( colour );
		var shadows = Regex.Match( body, @"(?ms)^\s*m_Shadows:\s*\r?\n\s*m_Type:\s*([0-9]+)" ) is { Success: true } shadow && shadow.Groups[1].Value != "0";
		var radius = Single( Number( body, "m_Range" ) * UnitsPerMetre );
		switch ( type )
		{
			case 1:
				tag = "light_directional,light";
				return Component( "Sandbox.DirectionalLight", id, enabled, new()
				{
					["FogMode"] = "Enabled", ["FogStrength"] = 1, ["Intensity"] = Single( brightness ), ["LightColor"] = lightColour, ["Shadows"] = shadows,
					// Prefab-only conversions have no scene ambient to borrow; the sun's own tint is the
					// source-derived sky contribution. Scene conversion overwrites it with the ambient colour.
					["SkyColor"] = lightColour
				} );
			case 2:
				tag = "light_point,light";
				return Component( "Sandbox.PointLight", id, enabled, new()
				{
					["Attenuation"] = 1, ["FogMode"] = "Enabled", ["FogStrength"] = 1, ["Intensity"] = Single( brightness ), ["LightColor"] = lightColour, ["Radius"] = radius, ["Shadows"] = shadows
				} );
			default:
				tag = "light_spot,light";
				// Unity angles are full cone angles; s&box's are half-angles. Before 2019 there was no inner angle.
				var outer = Math.Clamp( Number( body, "m_SpotAngle" ) / 2, 0, 90 );
				// HDRP states the inner cone as a percentage of the outer one (m_InnerSpotPercent, -1 when unset).
				var hdInner = UnityHdrpLighting.InnerSpotAngle( hd, outer );
				var inner = !double.IsNaN( hdInner ) ? hdInner
					: Scalar( body, "m_InnerSpotAngle" ).Length == 0 ? outer * 0.75 : Math.Clamp( Number( body, "m_InnerSpotAngle" ) / 2, 0, outer );
				return Component( "Sandbox.SpotLight", id, enabled, new()
				{
					["Attenuation"] = 1, ["ConeInner"] = Single( inner ), ["ConeOuter"] = Single( outer ), ["FogMode"] = "Enabled", ["FogStrength"] = 1, ["Intensity"] = Single( brightness ),
					["LightColor"] = lightColour, ["Radius"] = radius, ["Shadows"] = shadows
				} );
		}
	}

	/// <summary>
	/// The indented YAML block under <paramref name="name"/>, e.g. the influence section of an
	/// HDAdditionalReflectionData: its lines are more indented than the key, and the block ends at the first
	/// line that is not. Used instead of <see cref="Section"/>, which stops at any m_ field.
	/// </summary>
	static string Nested( string text, string name )
	{
		if ( string.IsNullOrEmpty( text ) ) return "";
		var match = Regex.Match( text, @"(?m)^(?<indent>[ 	]*)" + Regex.Escape( name ) + @":[ 	]*\r?$" );
		if ( !match.Success ) return "";
		var indent = match.Groups["indent"].Value.Length;
		var lines = new List<string>();
		foreach ( var line in text[(match.Index + match.Length)..].Split( '\n' ) )
		{
			var trimmed = line.TrimEnd( '\r' );
			if ( trimmed.Trim().Length == 0 ) { lines.Add( trimmed ); continue; }
			if ( trimmed.Length - trimmed.TrimStart( ' ', '	' ).Length <= indent ) break;
			lines.Add( trimmed );
		}
		return string.Join( "\n", lines );
	}

	/// <summary>
	/// Unity ReflectionProbe (class 215), with its HDAdditionalReflectionData (<paramref name="hd"/>, null when
	/// the probe has none). HDRP keeps the influence shape, blend distances, intensity multiplier and fade
	/// distance in that component; Unity keeps the box, resolution, importance and clip planes. s&amp;box's
	/// EnvmapProbe takes both, so the bounds are remapped to its basis and scaled to engine units and the
	/// transform stays on the object. Unity's baked cubemap is not in the package, so the probe captures in
	/// real time: the report says so once per scene.
	/// </summary>
	internal static JsonObject EnvmapProbe( Guid id, string body, string hd, bool enabled )
	{
		var size = Vector( body, "m_BoxSize", "x", "y", "z" );
		var offset = Vector( body, "m_BoxOffset", "x", "y", "z" );
		var projection = Scalar( body, "m_BoxProjection" ) == "1" ? "Box" : "Sphere";
		var resolution = (int)Number( body, "m_Resolution" );
		var near = Number( body, "m_NearClip" );
		var far = Number( body, "m_FarClip" );
		var blend = Number( body, "m_BlendDistance" );
		var priority = (int)Number( body, "m_Importance" );
		var multiplier = 1.0;
		if ( hd != null )
		{
			var settings = Nested( hd, "m_ProbeSettings" );
			var influence = Nested( settings, "influence" );
			var lighting = Nested( settings, "lighting" );
			if ( influence.Length > 0 )
			{
				// HDRP's InfluenceVolume.shape: 0 Box, 1 Sphere.
				var shape = (int)Number( influence, "m_Shape" );
				projection = shape == 1 ? "Sphere" : "Box";
				var box = Vector( influence, "m_BoxSize", "x", "y", "z" );
				if ( box.Any( v => v > 0 ) ) size = box;
				var radius = Number( influence, "m_SphereRadius" );
				if ( shape == 1 && radius > 0 ) size = new[] { radius * 2, radius * 2, radius * 2 };
				var positive = Vector( influence, "m_BoxBlendDistancePositive", "x", "y", "z" );
				if ( positive.Any( v => v > 0 ) ) blend = positive.Max();
			}
			var hdResolution = (int)Number( Nested( settings, "frustum" ), "m_Resolution" );
			if ( hdResolution > 0 ) resolution = hdResolution;
			var hdMultiplier = Number( lighting, "m_Multiplier" );
			if ( hdMultiplier > 0 ) multiplier = hdMultiplier;
			// HDRP's lighting.m_FadeDistance is where a reflection fades out; s&box's MaxDistance instead
			// gates how close the camera must be for a realtime update, so the two are not the same value
			// and the engine's default (512) is kept.
		}
		if ( size.All( v => v <= 0 ) ) size = new double[] { 10, 10, 10 };
		var half = size.Select( v => Math.Abs( v ) / 2 ).ToArray();
		var min = new[] { offset[0] - half[0], offset[1] - half[1], offset[2] - half[2] };
		var max = new[] { offset[0] + half[0], offset[1] + half[1], offset[2] + half[2] };
		// Unity (Y up) to s&box (Z up): (x, y, z) becomes (z, -x, y), so the low corner takes the low Z, the
		// negated high X and the low Y. A local box is scaled, never rotated, by that basis change.
		var mins = new[] { min[2], -max[0], min[1] }.Select( v => v * UnitsPerMetre ).ToArray();
		var maxs = new[] { max[2], -min[0], max[1] }.Select( v => v * UnitsPerMetre ).ToArray();
		return Component( "Sandbox.EnvmapProbe", id, enabled, new()
		{
			["Bounds"] = new JsonObject { ["Mins"] = Join( mins ), ["Maxs"] = Join( maxs ) },
			["Feathering"] = Single( Math.Max( 0, blend ) * UnitsPerMetre ),
			["Mode"] = "Realtime",
			["MultiBounce"] = false,
			["Priority"] = Math.Clamp( priority, 0, 100 ),
			["Projection"] = projection,
			["Resolution"] = resolution switch { <= 128 => "Small", <= 256 => "Medium", <= 512 => "Large", _ => "Huge" },
			["TintColor"] = Colour( new[] { multiplier, multiplier, multiplier } ),
			["UpdateStrategy"] = "OnEnabled",
			["ZFar"] = Single( Math.Max( 1, far * UnitsPerMetre ) ),
			["ZNear"] = Single( Math.Max( 1, near * UnitsPerMetre ) )
		} );
	}
}
