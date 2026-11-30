using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ImportUnityPackage;

/// <summary>URP MonoBehaviours the importer can recognise by their script guid in a scene.</summary>
public enum UrpComponentKind
{
	Camera,
	Light,
	GlobalVolume,
}

/// <summary>A URP component recognised by the guid of the script an archive's MonoBehaviour names.</summary>
public sealed record UrpComponent( string Guid, string Name, UrpComponentKind Kind );

/// <summary>
/// What one import saw of URP. Materials are deduplicated by asset path; there is no per-material
/// line, because a URP project carries hundreds of materials.
/// </summary>
public sealed record UrpCounts( int Materials, int Lit, int ShaderGraphs, int Components )
{
	public const string LitShaderName = "URP/Lit";

	public string Report => $"URP detected: {Materials} URP material(s), {Lit} URP Lit, {ShaderGraphs} Shader Graph material(s), {Components} URP component(s).";
}

/// <summary>
/// The render-pipeline facts the importer cannot read from a .unitypackage: URP 17.x shader guids
/// (their source lives in Packages/ and is never exported) and the script guids of its scene
/// components. Guids are stable across projects; they are verified against the fixture's package
/// cache, not against a particular editor build. Shader Graph materials are recognised by their
/// graph asset's guid and are REPORTED ONLY - graph code is never translated.
/// </summary>
public static class UnityUrp
{
	/// <summary>
	/// UnityEngine.Rendering.Volume (shared Core type, also used by HDRP). A URP Volume is this guid
	/// PLUS m_IsGlobal: 1 PLUS scene-level URP evidence: the guid alone does not discriminate.
	/// Re-resolved against SyntyForest's URP 17.7.0 package cache:
	/// com.unity.render-pipelines.core@7aa87ac5532f/Runtime/Volume/Volume.cs.meta:2.
	/// </summary>
	public const string VolumeScriptGuid = "172515602e62fb746b5d573b38a5fe58";

	/// <summary>URP's project-wide default stack, referenced by UniversalRenderPipelineGlobalSettings.</summary>
	public const string DefaultVolumeProfileGuid = "ab09877e2e707104187f6f83e2f62510";
	// Properties and keywords URP 17's Lit/Unlit shaders declare. A package has no ShaderLab source,
	// so the guid and this serialized evidence are the only available discriminator; tags are not.
	static readonly string[] LitEvidence =
	{
		"_BaseMap", "_BumpMap", "_EmissionMap", "_Normal_Map", "_Metallic", "_Smoothness", "_Glossiness",
		"_Surface", "_AlphaClip", "_Cutoff", "_BumpScale", "_Cull", "_ZWrite", "_SrcBlend", "_DstBlend",
		"_BaseColor", "_Color", "_EmissionColor", "_SpecColor",
		"_ALPHATEST_ON", "_SURFACE_TYPE_TRANSPARENT", "_NORMALMAP", "_EMISSION"
	};

	static readonly string[] ParticlesUnlitEvidence =
	{
		"_BaseMap", "_Color", "_Surface", "_Cutoff", "_Cull", "_ZWrite", "_SrcBlend", "_DstBlend",
		"_ALPHATEST_ON", "_SURFACE_TYPE_TRANSPARENT"
	};

	static readonly UnityPipelineShader[] ShaderTable =
	{
		new( "933532a4fcc9baf4fa0491de14d08ed7", UrpCounts.LitShaderName, LitEvidence ),
		new( "0406db5a14f94604a8c57ccfbc9f3b46", "URP/Particles/Unlit", ParticlesUnlitEvidence ),
	};

	// Developer-tweakable default for a URP/Lit alpha-clipped material that has no serialized _Cutoff.
	public static double AlphaTestReferenceDefault { get; set; } = 0.5;

	// NEW MAPPINGS (task 25). URP's additional camera data has three fields with a grounded s&box
	// counterpart; each mapping is gated on Pipeline == Urp and stays tweakable here.
	// m_RenderPostProcessing -> CameraComponent.PostProcess.cs:35 EnablePostProcessing.
	public static bool MapRenderPostProcessing { get; set; } = true;
	// m_Antialiasing != 0 -> CameraComponent.cs:143 DisableAntiAliasing = false (same rule as HDRP).
	public static bool MapAntialiasing { get; set; } = true;
	// m_ClearDepth: 0 clears colour only -> CameraComponent.cs:27 ClearFlags = Color.
	public static bool MapClearDepth { get; set; } = true;

	/// <summary>A URP sibling is eligible when its script guid maps to the wanted kind and it is enabled.
	/// Unity 6000.7 serializes an empty m_EditorClassIdentifier for package MonoBehaviours, so that field
	/// can only narrow an eligible body when it is actually authored. A "Namespace.Class, Assembly"
	/// identifier is accepted by stripping the assembly suffix before taking the class name.</summary>
	public static bool IsEnabledSibling( string body, UrpComponentKind kind )
	{
		if ( string.IsNullOrEmpty( body ) ) return false;
		if ( UnityPrefabExport.Scalar( body, "m_Enabled" ) == "0" ) return false;
		var script = UnityPrefabExport.GuidOf( UnityPrefabExport.Field( body, "m_Script" ) );
		if ( Component( script ) is not { } component || component.Kind != kind ) return false;
		var identifier = UnityPrefabExport.Scalar( body, "m_EditorClassIdentifier" );
		var comma = identifier.IndexOf( ',' );
		if ( comma >= 0 ) identifier = identifier[..comma];
		var className = identifier.Split( '.' ).LastOrDefault();
		return string.IsNullOrEmpty( className ) || className == component.Name;
	}

	static readonly UrpComponent[] ComponentTable =
	{
		new( "a79441f348de89743a2939f4d699eac1", "UniversalAdditionalCameraData", UrpComponentKind.Camera ),
		new( "474bcb49853aa07438625e644c072ee6", "UniversalAdditionalLightData", UrpComponentKind.Light ),
		// The C# type of this guid is UNVERIFIED; the component is identified by its "Global Volume"
		// GameObject and m_IsGlobal: 1, never by a guessed class name.
		new( "172515602e62fb746b5d573b38a5fe58", "Global Volume", UrpComponentKind.GlobalVolume ),
	};

	static readonly Dictionary<string, UnityPipelineShader> Shaders = Index( ShaderTable, s => s.Guid );
	static readonly Dictionary<string, UrpComponent> Components = Index( ComponentTable, c => c.Guid );

	static Dictionary<string, T> Index<T>( T[] entries, Func<T, string> guid ) where T : class
	{
		var index = new Dictionary<string, T>( StringComparer.OrdinalIgnoreCase );
		foreach ( var entry in entries ) index[guid( entry )] = entry;
		return index;
	}

	/// <summary>The known URP shader <paramref name="guid"/> names, or null for any other shader.</summary>
	public static UnityPipelineShader Shader( string guid ) =>
		!string.IsNullOrEmpty( guid ) && Shaders.TryGetValue( guid, out var shader ) ? shader : null;

	/// <summary>
	/// A shader guid alone can be stale in a material; require at least one serialized URP property
	/// or feature keyword as well. This never consults ShaderLab tags, which a package cannot carry.
	/// </summary>
	public static bool HasShaderEvidence( UnityMaterial material )
	{
		if ( Shader( material.ShaderGuid ) is not { } shader ) return false;
		foreach ( var property in shader.Properties )
			if ( material.Numbers.ContainsKey( property ) || material.Textures.ContainsKey( property ) ||
				 material.Colors.ContainsKey( property ) || material.HasKeyword( property ) ) return true;
		return false;
	}

	/// <summary>The known URP component <paramref name="scriptGuid"/>, or null for any other script.</summary>
	public static UrpComponent Component( string scriptGuid ) =>
		!string.IsNullOrEmpty( scriptGuid ) && Components.TryGetValue( scriptGuid, out var component ) ? component : null;

	static readonly Regex BlockHeader = new( @"^--- !u!(\d+) &(-?\d+)" );
	static readonly Regex ScriptGuid = new( @"m_Script:\s*\{[^}]*guid:\s*([0-9a-fA-F]{32})" );
	static readonly Regex GameObjectRef = new( @"m_GameObject:\s*\{[^}]*fileID:\s*(-?\d+)" );
	static readonly Regex ObjectName = new( @"(?m)^\s*m_Name:\s*(?<name>.*?)\s*$" );
	static readonly Regex IsGlobal = new( @"(?m)^\s*m_IsGlobal:\s*1\s*$" );

	/// <summary>
	/// Count URP components from serialized scenes, line by line so a 44 MiB scene does not need a
	/// single decoded string. A Global Volume needs both the named GameObject and m_IsGlobal: 1.
	/// </summary>
	public static UrpCounts CountComponents( IEnumerable<string> scenePaths )
	{
		int cameras = 0, lights = 0, volumes = 0;
		foreach ( var path in scenePaths )
		{
			if ( !File.Exists( path ) ) continue;
			var gameObjects = new Dictionary<string, string>( StringComparer.Ordinal );
			var candidates = new List<(UrpComponentKind Kind, string GameObjectId)>();
			string type = null, id = null;
			var body = new StringBuilder();
			void Flush()
			{
				if ( type == null ) return;
				var text = body.ToString();
				if ( type == "1" )
					gameObjects[id] = ObjectName.Match( text ).Groups["name"].Value;
				else if ( type == "114" && Component( ScriptGuid.Match( text ).Groups[1].Value ) is { } component )
				{
					var owner = GameObjectRef.Match( text ).Groups[1].Value;
					if ( component.Kind != UrpComponentKind.GlobalVolume || IsGlobal.IsMatch( text ) )
						candidates.Add( (component.Kind, owner) );
				}
				type = null;
				body.Clear();
			}
			foreach ( var line in File.ReadLines( path ) )
			{
				var header = BlockHeader.Match( line );
				if ( !header.Success ) { if ( type != null ) body.AppendLine( line ); continue; }
				Flush();
				type = header.Groups[1].Value;
				id = header.Groups[2].Value;
			}
			Flush();
			foreach ( var (kind, owner) in candidates )
			{
				switch ( kind )
				{
					case UrpComponentKind.Camera: cameras++; break;
					case UrpComponentKind.Light: lights++; break;
					case UrpComponentKind.GlobalVolume:
						if ( gameObjects.TryGetValue( owner, out var name ) && name == "Global Volume" ) volumes++;
						break;
				}
			}
		}
		return new( 0, 0, 0, cameras + lights + volumes );
	}

	// URP-only fields with no Sandbox counterpart (task 25 P4). They are reported with their source
	// value, never approximated; shadow tier, soft quality and cookie size have no engine equivalent.
	static readonly string[] UnmappedLightFields =
	{
		"m_Version", "m_UsePipelineSettings", "m_AdditionalLightsShadowResolutionTier", "m_CustomShadowLayers",
		"m_LightCookieSize", "m_LightCookieOffset", "m_SoftShadowQuality", "m_RenderingLayersMask",
		"m_ShadowRenderingLayersMask", "m_LightLayerMask", "m_RenderingLayers", "m_ShadowLayerMask",
		"m_ShadowRenderingLayers", "m_AffectsVolumetricFog", "m_VolumetricMultiplier", "m_VolumetricShadowDimmer"
	};

	static readonly string[] UnmappedCameraFields =
	{
		"m_RenderShadows", "m_RequiresDepthTextureOption", "m_RequiresOpaqueTextureOption", "m_CameraType",
		"m_Cameras", "m_RendererIndex", "m_VolumeLayerMask", "m_VolumeTrigger",
		"m_VolumeFrameworkUpdateModeOption", "m_AntialiasingQuality", "m_StopNaN", "m_Dithering",
		"m_AllowXRRendering", "m_AllowHDROutput", "m_UseScreenCoordOverride", "m_ScreenSizeOverride",
		"m_ScreenCoordScaleBias", "m_RequiresDepthTexture", "m_RequiresColorTexture", "m_Version"
	};

	static readonly string[][] UnmappedTaaFields =
	{
		// URP 17.7 TemporalAA.cs:76-91 uses the m_ names; the lowercase names are the
		// [FormerlySerializedAs] aliases still written by older bodies (SampleScene).
		new[] { "m_Quality", "quality" },
		new[] { "m_FrameInfluence", "frameInfluence" },
		new[] { "m_JitterScale", "jitterScale" },
		new[] { "m_MipBias", "mipBias" },
		new[] { "m_VarianceClampScale", "varianceClampScale" },
		new[] { "m_ContrastAdaptiveSharpening", "contrastAdaptiveSharpening" }
	};

	static string FieldValue( string body, string name )
	{
		var scalar = UnityPrefabExport.Scalar( body, name );
		if ( scalar.Length > 0 ) return scalar;
		var inline = UnityPrefabExport.Field( body, name );
		var section = inline.Length > 0 ? inline : UnityPrefabExport.Section( body, name );
		return section.Length == 0 ? "" : "{" + Regex.Replace( section.Trim(), @"\s+", " " ) + "}";
	}

	/// <summary>One report line per authored URP-only field, naming its source value verbatim.</summary>
	public static void ReportUnmapped( string body, string objectName, string component, ICollection<string> lines )
	{
		if ( string.IsNullOrEmpty( body ) ) return;
		foreach ( var name in component == "Camera" ? UnmappedCameraFields : UnmappedLightFields )
		{
			var value = FieldValue( body, name );
			if ( value.Length > 0 )
				lines.Add( $"URP-only {name}={value} on {objectName} ({component}) has no Sandbox counterpart; reported, not converted." );
		}
		var taa = UnityPrefabExport.Section( body, "m_TaaSettings" );
		foreach ( var names in UnmappedTaaFields )
			foreach ( var name in names )
			{
				var value = UnityPrefabExport.Scalar( taa, name );
				if ( value.Length == 0 ) continue;
				lines.Add( $"URP-only m_TaaSettings.{name}={value} on {objectName} ({component}) has no Sandbox counterpart; reported, not converted." );
				break; // one value may have two serialized names; never report it twice
			}
	}

	/// <summary>One graph material detected in a URP project and the exact .vmat path the importer writes for it.
	/// GeneratedShader is the project path of the generated .shader this .vmat binds, or null when the
	/// material kept its hand-written route (conversion off or failed).</summary>
	public sealed record ShaderGraphMaterial( string Graph, string GraphPath, string SourcePath, string VmatPath, string GeneratedShader = null );

	/// <summary>
	/// Developer-tweakable classification labels. A Shader Graph's node code is never translated; when the
	/// generated .vmat exists it is only a plausible common-property approximation, not a recovered graph.
	/// </summary>
	public static string MappedGraphClassification { get; set; } =
		"plausible complex .vmat mapping (common properties only; graph code reported, not converted)";

	/// <summary>Classification for a graph whose converted .shader is bound by its generated .vmat (v1.0).</summary>
	public static string GeneratedGraphClassification { get; set; } =
		"generated Shader Graph .shader bound to the .vmat (converted nodes; unsupported content stubbed and reported)";

	/// <summary>Classification used when no generated .vmat can be verified for a graph.</summary>
	public static string ReportOnlyGraphClassification { get; set; } = "report-only (no .vmat mapping)";

	/// <summary>Assertion: a detected graph material must resolve to a real generated .vmat, never the primitive placeholder.</summary>
	public static bool RequireGraphVmatOnDisk { get; set; } = true;

	/// <summary>
	/// URP Screen Space Reflection overrides have no working s&amp;box counterpart. The only generated
	/// Sandbox.ScreenSpaceReflections components come from the engine Camera template and are no-op parity,
	/// never a conversion of a URP Volume override (UnitySceneExport.cs:CameraPostEffects vs UrpEffects).
	/// </summary>
	public static string SsrReport =>
		"URP-only Screen Space Reflections overrides are reported, not converted: Sandbox.ScreenSpaceReflections is obsolete/no-op and its generated components are camera-template parity, not conversions.";

	/// <summary>
	/// Exactly one line per graph asset path, deduped by material asset path. <paramref name="generatedExists"/>
	/// checks each exact generated .vmat path on disk; the placeholder count makes a silent fallback visible.
	/// </summary>
	public static IReadOnlyList<string> ShaderGraphReport( IEnumerable<ShaderGraphMaterial> materials, Func<string, bool> generatedExists )
	{
		var lines = new List<string>();
		foreach ( var group in materials
			.Where( m => m != null && !string.IsNullOrEmpty( m.Graph ) && !string.IsNullOrEmpty( m.GraphPath ) && !string.IsNullOrEmpty( m.SourcePath ) )
			.GroupBy( m => m.GraphPath, StringComparer.OrdinalIgnoreCase )
			.OrderBy( g => g.First().Graph, StringComparer.OrdinalIgnoreCase ) )
		{
			var unique = group.DistinctBy( m => m.SourcePath, StringComparer.OrdinalIgnoreCase )
				.OrderBy( m => m.SourcePath, StringComparer.OrdinalIgnoreCase ).ToArray();
			if ( unique.Length == 0 ) continue;
			var verified = unique.Count( m => generatedExists( m.VmatPath ) );
			var placeholders = unique.Count( m => m.VmatPath.EndsWith( UnityPrimitives.PlaceholderMaterial, StringComparison.OrdinalIgnoreCase ) );
			var bound = unique.Select( m => m.GeneratedShader ).FirstOrDefault( s => !string.IsNullOrEmpty( s ) );
			var classification = verified == 0 ? ReportOnlyGraphClassification
				: bound != null ? GeneratedGraphClassification : MappedGraphClassification;
			lines.Add( $"URP Shader Graph census: {unique[0].Graph} ({group.Key}) - {unique.Length} material(s); {classification}; " +
				$"{verified}/{unique.Length} generated .vmat path(s) verified on disk; primary_white fallbacks {placeholders}; " +
				( bound == null ? $"example generated path {unique[0].VmatPath}." : $"generated shader {bound}; example generated path {unique[0].VmatPath}." ) );
		}
		return lines;
	}

	/// <summary>
	/// One graph's conversion outcome, as the importer measured it. Failure is non-empty when the graph
	/// could not convert; the material kept its hand-written route.
	/// </summary>
	public sealed record ShaderGraphConversion( string Graph, string GraphPath, int Materials, string ShaderPath,
		int Nodes, int Inlined, IReadOnlyList<string> Codes, string Failure = null );

	/// <summary>
	/// One line per graph for the whole import: what was generated, how many materials bind it, and the
	/// grouped diagnostic codes. Per-node spam stays in the converter's own diagnostics list.
	/// </summary>
	public static IReadOnlyList<string> ShaderGraphConversionReport( IEnumerable<ShaderGraphConversion> conversions )
	{
		var lines = new List<string>();
		foreach ( var conversion in conversions
			.Where( c => c != null && !string.IsNullOrEmpty( c.Graph ) )
			.OrderBy( c => c.Graph, StringComparer.OrdinalIgnoreCase )
			.ThenBy( c => c.GraphPath ?? string.Empty, StringComparer.Ordinal ) )
		{
			var count = $"{conversion.Materials} material(s)";
			if ( !string.IsNullOrEmpty( conversion.Failure ) )
			{
				lines.Add( $"ShaderGraph conversion failed: {conversion.Graph} ({conversion.GraphPath}) - {count}; " +
					$"hand-written material route kept; {conversion.Failure}; no generated shader written." );
				continue;
			}
			var codes = conversion.Codes ?? Array.Empty<string>();
			var diagnostics = codes.Count == 0 ? "0 diagnostic(s)"
				: $"{codes.Count} diagnostic(s) (" + string.Join( ", ",
					codes.GroupBy( c => c, StringComparer.Ordinal ).OrderBy( g => g.Key, StringComparer.Ordinal )
						.Select( g => $"{g.Key} {g.Count()}" ) ) + ")";
			lines.Add( $"ShaderGraph conversion: {conversion.Graph} ({conversion.GraphPath}) - {count}; " +
				$"generated shader {conversion.ShaderPath}; {conversion.Nodes} node(s) emitted" +
				( conversion.Inlined > 0 ? $", {conversion.Inlined} subgraph(s) inlined" : "" ) +
				$"; {diagnostics}; bound to generated .vmat" +
				( codes.Count > 0 ? " (unsupported content stubbed and reported)." : "." ) );
		}
		return lines;
	}
}
