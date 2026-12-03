using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ImportUnityPackage;

/// <summary>Best-effort conversion of text-serialized Standard/URP material properties.</summary>
public sealed class UnityMaterial
{
	/// <summary>
	/// Shader emitted for every non-glass generated .vmat (GlassVmat uses shaders/glass.shader).
	/// Explicit importer-side knob: a wind-capable shader must be opted into at GENERATION time,
	/// never by patching generated assets. complex.shader is REQUIRED for tree/leaf materials
	/// because it consumes TextureTranslucency (the _iup_opacity map). The project-authored
	/// foliage.shader ignores that map, so with F_ALPHA_TEST 1 it clips on the leaf atlas's
	/// own alpha channel and discards the trunk geometry while the branches still render.
	/// </summary>
	static string defaultShader = "shaders/complex.shader";
	public static string DefaultShader
	{
		get => defaultShader;
		set => defaultShader = string.IsNullOrWhiteSpace( value ) ? "shaders/complex.shader" : value.Trim();
	}

	/// <summary>
	/// Shader emitted for materials driven by Unity's Foliage.shadergraph (dual leaf/trunk
	/// vertex-color split, flat-colour replacement + two-frequency noise, separate trunk colour/opacity).
	/// Explicit importer-side knob; leaves DefaultShader untouched for all non-foliage materials.
	/// The project hand port lives at shaders/foliage_synty.shader, NOT shaders/foliage.shader: the latter
	/// is the engine's own core foliage shader and a same-named project asset shadows it.
	/// </summary>
	static string foliageShader = "shaders/foliage_synty.shader";
	public static string FoliageShader
	{
		get => foliageShader;
		set => foliageShader = string.IsNullOrWhiteSpace( value ) ? "shaders/foliage_synty.shader" : value.Trim();
	}

	/// <summary>
	/// World size of one terrain splat texture repeat in s&box, in inches. The engine terrain
	/// shader divides local position by this constant; a Unity TerrainLayer's m_TileSize is in
	/// metres, so UVScale = tileSizeMetres * 39.37 / TerrainTileUnitsInches. Exposed for projects
	/// that deliberately use a different engine terrain tiling.
	/// </summary>
	static double terrainTileUnitsInches = 32.0;
	public static double TerrainTileUnitsInches
	{
		get => terrainTileUnitsInches;
		set => terrainTileUnitsInches = value > 0 ? value : 32.0;
	}

	public Dictionary<string, string> Textures { get; } = new();
	public Dictionary<string, double> Numbers { get; } = new();
	public Dictionary<string, double[]> Colors { get; } = new();
	public List<string> Warnings { get; } = new();
	public List<string> Information { get; } = new();
	readonly Dictionary<string, string> channelImages = new();
	readonly Dictionary<string, double[]> textureScale = new();
	readonly Dictionary<string, double[]> textureOffset = new();
	// Keyword state is THREE serialized forms. m_ValidKeywords and the older m_ShaderKeywords are ON;
	// m_InvalidKeywords is explicitly OFF and is never merged into the ON sets. `keywords` stays the
	// merged ON set used by the pipeline guid tables and by HDRP behaviour, so those stay unchanged.
	readonly HashSet<string> keywords = new( StringComparer.Ordinal );
	readonly HashSet<string> validKeywords = new( StringComparer.Ordinal );
	readonly HashSet<string> invalidKeywords = new( StringComparer.Ordinal );
	readonly HashSet<string> legacyKeywords = new( StringComparer.Ordinal );
	bool shaderAlphaTest;
	bool shaderBackfaces;
	bool shaderTranslucent;
	bool terrainLayer;
	HashSet<string> declaredProperties;
	static readonly string[] PrimaryColorProperties =
	{
		"_BaseMap", "_Diffuse", "_MainTex", "_Albedo", "_BaseColorMap"
	};
	static readonly string[] ColorProperties =
	{
		"_BaseMap", "_Diffuse", "_MainTex", "_Albedo", "_BaseColorMap",
		"_Albedo_Map", "_Base_Map", "_Leaf_Texture", "_Trunk_Texture",
		"_Main_Texture", "_Base_Albedo", "_Base_Texture", "_Top_Albedo",
		"_Triplanar_Texture_Top", "_Triplanar_Texture_Side", "_Triplanar_Texture_Bottom"
	};
	static readonly string[] NormalProperties =
	{
		"_BumpMap", "_Normal", "_NormalMap",
		"_Normal_Map", "_Leaf_Normal", "_Trunk_Normal", "_Normal_Texture",
		"_Base_Normal", "_Top_Normal",
		"_Triplanar_Normal_Texture_Top", "_Triplanar_Normal_Texture_Side", "_Triplanar_Normal_Texture_Bottom"
	};
	internal static string[] NormalPropertyNames => NormalProperties;
	internal bool IsTranslucent => Translucent;
	internal bool IsBackfaces => Backfaces;
	public IEnumerable<string> ColorTextureGuids => ColorProperties.Where( Textures.ContainsKey ).Select( p => Textures[p] );
	/// <summary>Serialized valid/legacy shader keywords; pipeline tables use this as guid evidence.</summary>
	public bool HasKeyword( string keyword ) => keywords.Contains( keyword );
	/// <summary>True only when the keyword was serialized ON (valid or legacy form), never from the OFF list.</summary>
	public bool HasValidKeyword( string keyword ) => !invalidKeywords.Contains( keyword )
		&& ( validKeywords.Contains( keyword ) || legacyKeywords.Contains( keyword ) );
	public bool HasInvalidKeyword( string keyword ) => invalidKeywords.Contains( keyword );
	bool Hdrp => Pipeline == UnityPipeline.Hdrp;
	bool Urp => Pipeline == UnityPipeline.Urp;
	// HDRP writes its surface flags as a property pair plus a feature keyword; either one enables the
	// feature, and the property is the authority when they disagree. A material from another pipeline
	// never consults the HDRP pair, so a stale keyword of its own cannot turn a feature on.
	bool HdrpFeature( string keyword, string property ) => Hdrp && (keywords.Contains( keyword ) || Number( property, 0 ) == 1);
	// URP/Lit carries these surface features as local keywords; a Shader Graph material stays
	// report-only because its shader guid is not in the URP pipeline table (Pipeline == Unknown).
	bool AlphaTest => shaderAlphaTest || Number( "_Mode", 0 ) == 1 || Number( "_AlphaClip", 0 ) == 1 || HdrpFeature( "_ALPHATEST_ON", "_AlphaCutoffEnable" )
		|| Urp && HasKeyword( "_ALPHATEST_ON" ) || IsShaderGraph && HasValidKeyword( "_ALPHATEST_ON" );
	bool Translucent => shaderTranslucent || Number( "_Mode", 0 ) >= 2 || Number( "_Surface", 0 ) == 1 || HdrpFeature( "_SURFACE_TYPE_TRANSPARENT", "_SurfaceType" )
		|| Urp && (HasKeyword( "_SURFACE_TYPE_TRANSPARENT" ) || Number( "_SurfaceType", 0 ) == 1);
	// HDRP has no Cull Off ShaderLab state: _CullMode 0 is CullMode.Off, and _DoubleSidedEnable mirrors
	// the keyword. _CullMode defaults to 2 (back-face culling) when the property is absent.
	bool Backfaces => shaderBackfaces || Number( "_Cull", 2 ) == 0 || HdrpFeature( "_DOUBLESIDED_ON", "_DoubleSidedEnable" ) || Hdrp && Number( "_CullMode", 2 ) == 0;
	/// <summary>HDRP keeps the authored cutoff in _AlphaCutoff and mirrors it to _Cutoff for GI baking;
	/// prefer the original, and fall back to Standard's _Cutoff for everything else.</summary>
	double AlphaCutoff => Hdrp && Numbers.ContainsKey( "_AlphaCutoff" ) ? Numbers["_AlphaCutoff"]
		: IsShaderGraph && Numbers.ContainsKey( "_Alpha_Clip_Threshold" ) ? Numbers["_Alpha_Clip_Threshold"]
		: Urp ? Number( "_Cutoff", UnityUrp.AlphaTestReferenceDefault ) : Number( "_Cutoff", 0.5 );
	// HDRP Lit remaps its mask channels through _MetallicRemapMin/Max and _SmoothnessRemapMin/Max: the
	// authored value is min + (max - min) * channel. A remap within float serialisation noise of the
	// 0..1 default (0.9999999) is the default: it moves a channel by less than one 8-bit step, so
	// baking it would only churn generated bytes.
	const double RemapEpsilon = 1e-6;
	double MetalRemapMin => Hdrp ? Number( "_MetallicRemapMin", 0 ) : 0;
	double MetalRemapMax => Hdrp ? Number( "_MetallicRemapMax", 1 ) : 1;
	double SmoothRemapMin => Hdrp ? Number( "_SmoothnessRemapMin", 0 ) : 0;
	double SmoothRemapMax => Hdrp ? Number( "_SmoothnessRemapMax", 1 ) : 1;
	static bool IsDefaultRemap( double min, double max ) => Math.Abs( min ) <= RemapEpsilon && Math.Abs( max - 1 ) <= RemapEpsilon;
	// A channel can only carry a scale and an inversion, so the remap's offset is expressible only when
	// min is 0; the caller reports the other case instead of pretending the channel holds it.
	static double RemapSpan( double min, double max ) => Math.Clamp( max - min, 0, 1 );
	static double Remap( double value, double min, double max ) => Math.Clamp( min + value * (max - min), 0, 1 );

	// NEW MAPPING (URP Lit): packed-map channel selection. Every knob is developer-tweakable and is
	// consulted only when Pipeline == Urp, so Standard/HDRP keep their original channel choices.
	public int UrpMetallicChannel { get; set; } = 0;
	public int UrpGlossChannel { get; set; } = 3;
	public bool UrpGlossInvert { get; set; } = true;
	public double UrpGlossScale { get; set; } = 1;
	public int UrpOcclusionChannel { get; set; } = 1;
	public int UrpParallaxChannel { get; set; } = 1;
	public double UrpParallaxScale { get; set; } = 1;
	public bool UrpParallaxInvert { get; set; } = false;

	/// <summary>Source face whose texture supplies a Shader Graph triplanar material's single s&box albedo/normal.</summary>
	public enum TriplanarFace { Side, Bottom }

	/// <summary>
	/// NEW MAPPING (Shader Graph triplanar): s&box's complex shader has one TextureColor and one
	/// TextureNormal, while Unity blends Top/Side/Bottom by surface orientation. Prefer the side
	/// face (bottom when the side is absent) so a grass-topped rock is not painted entirely green.
	/// Both properties are developer-tweakable; turning this off restores legacy first-wins Top.
	/// </summary>
	public bool PreferTriplanarSideTextures { get; set; } = true;
	public TriplanarFace TriplanarSingleTextureFace { get; set; } = TriplanarFace.Side;

	/// <summary>
	/// URP/Lit emission that must be REPORTED, not converted: a real emission map and a nonzero colour
	/// exist, but _EMISSION is not serialized ON. URP gates SampleEmission on that keyword, so a
	/// colour-only glow would fabricate illumination the source does not have.
	/// </summary>
	public bool EmissionReportedNotConverted => Urp && ShaderName == UrpCounts.LitShaderName
		&& Textures.ContainsKey( "_EmissionMap" )
		&& Colors.TryGetValue( "_EmissionColor", out var tint ) && tint.Take( 3 ).Any( c => c > 0 )
		&& !HasValidKeyword( "_EMISSION" );
	/// <summary>The exact serialized emission colour, in source precision, for the report line.</summary>
	public string EmissionSourceColor => Colors.TryGetValue( "_EmissionColor", out var tint )
		? string.Join( "/", tint.Take( 3 ).Select( c => c.ToString( "G7", CultureInfo.InvariantCulture ) ) ) : "";
	/// <summary>HDRP's transmission feature; s&box's complex shader has no equivalent. The keyword is
	/// the only evidence: _TransmissionEnable is serialized as 1 on every HDRP Lit material, because
	/// the shader declares it as a passed-in default, so reading it would flag all 98 corpus materials.</summary>
	public bool Transmission => Hdrp && keywords.Contains( "_MATERIAL_FEATURE_TRANSMISSION" );
	/// <summary>HDRP's subsurface-scattering feature. It has no float mirror, only the keyword.</summary>
	public bool Subsurface => Hdrp && keywords.Contains( "_MATERIAL_FEATURE_SUBSURFACE_SCATTERING" );
	public string ShaderName { get; private set; }
	public string ShaderGuid { get; private set; }
	/// <summary>The pipeline the material's shader belongs to. HDRP's shader source lives in Packages/,
	/// which Unity never exports, so its guid in the known-pipeline table is the only evidence there is.</summary>
	public UnityPipeline Pipeline { get; private set; }
	/// <summary>True when the material's shader guid resolves to a .shadergraph asset. Keeps Pipeline == Unknown (report-only), while allowing emission-keyword gating.</summary>
	public bool IsShaderGraph { get; set; }
	/// <summary>Archive asset path of the resolved .shadergraph (when present).</summary>
	public string ShaderGraphPath { get; set; }
	/// <summary>
	/// The converter result UnityImport attached when ShaderGraphSettings.ConversionEnabled is on and
	/// the graph converted. Null means no conversion was attempted or it failed, so the hand-written
	/// route keeps this material exactly as the pre-v1.0 importer did.
	/// </summary>
	public ConvertedGraph ConvertedGraph { get; set; }
	/// <summary>Project path of the generated .shader, e.g. imported/shadergraph/foliage_sg.shader.</summary>
	public string GeneratedShaderPath { get; set; }
	/// <summary>True only when a converted graph AND its generated shader path are both present.</summary>
	public bool HasGeneratedShader => ConvertedGraph is { ShaderText.Length: > 0 } && !string.IsNullOrEmpty( GeneratedShaderPath );
	/// <summary>
	/// True when this material resolves to the recognized breeze/foliage use case. Decided by the
	/// replacement library (task 48.1), not by the graph's file name: the old equality test on
	/// "Foliage.shadergraph" made the graph's name the only thing that could ever route a wind
	/// material, so a copy of the graph under another name was silently routed as generic.
	/// NOT named ...ShaderGraph: the rule deliberately matches a plain shader material that carries the
	/// foliage property vocabulary, not only a Shader Graph one.
	/// </summary>
	public bool IsFoliageUseCase => UnityShaderHeuristic.IsFoliage( this );
	/// <summary>True when this material came from a Unity TerrainLayer asset (it emits a .vmat too).</summary>
	internal bool IsTerrainLayer => terrainLayer;
	static readonly Regex GuidPattern = new( @"guid:\s*([a-fA-F0-9]{32})" );

	public static IEnumerable<string> References( string text ) => GuidPattern.Matches( text )
		.Select( m => m.Groups[1].Value ).Where( g => g.Any( c => c != '0' ) ).Distinct( StringComparer.OrdinalIgnoreCase );

	/// <summary>Equal within 1e-6 on both components; a missing pair reads as the shader default
	/// (1 for a scale, 0 for an offset), so "absent" and "default" compare equal.</summary>
	static bool SameVec2( double[] a, double[] b, double fallback ) =>
		Math.Abs( (a?[0] ?? fallback) - (b?[0] ?? fallback) ) <= 1e-6
		&& Math.Abs( (a?[1] ?? fallback) - (b?[1] ?? fallback) ) <= 1e-6;

	public static UnityMaterial Parse( string text )
	{
		if ( text.Contains( "TerrainLayer:" ) && !text.Contains( '\0' ) ) return ParseTerrainLayer( text );
		if ( !text.Contains( "Material:" ) || text.Contains( '\0' ) )
			throw new InvalidDataException( "Material is not Unity text YAML. Re-export it with Asset Serialization set to Force Text in Unity." );
		var result = new UnityMaterial();
		result.ShaderGuid = Regex.Match( text, @"m_Shader:[^\r\n]*guid:\s*([a-fA-F0-9]{32})" ).Groups[1].Value;
		// An HDRP shader is never in the archive, so it is recognised by guid and named from the table;
		// ConfigureShader cannot run for it and its property parsing below stays exactly as it was.
		// URP shaders are named the same way; neither pipeline has ShaderLab source to read.
		result.Pipeline = UnityHdrp.PipelineOf( result.ShaderGuid );
		if ( (UnityHdrp.Shader( result.ShaderGuid ) ?? UnityUrp.Shader( result.ShaderGuid )) is { } pipeline ) result.ShaderName = pipeline.Name;
		ReadKeywords( text, result.keywords, result.validKeywords, result.invalidKeywords, result.legacyKeywords );
		string property = null;
		foreach ( var line in text.Split( '\n' ) )
		{
			var item = Regex.Match( line, @"^\s*-\s*(_[A-Za-z0-9_]+):\s*(.*)$" );
			if ( item.Success )
			{
				property = item.Groups[1].Value;
				var value = item.Groups[2].Value.Trim();
				if ( double.TryParse( value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) && double.IsFinite( number ) )
					result.Numbers[property] = number;
				if ( value.StartsWith( "{" ) )
				{
					var channels = Regex.Matches( value, @"[rgba]:\s*([-+0-9.eE]+)" );
					if ( channels.Count == 4 ) result.Colors[property] = channels.Select( m => double.Parse( m.Groups[1].Value, CultureInfo.InvariantCulture ) ).ToArray();
				}
			}
			if ( property != null && line.Contains( "m_Texture:" ) )
			{
				var guid = GuidPattern.Match( line );
				if ( guid.Success && guid.Groups[1].Value.Any( c => c != '0' ) ) result.Textures[property] = guid.Groups[1].Value;
			}
			if ( property != null && (line.Contains( "m_Scale:" ) || line.Contains( "m_Offset:" )) )
			{
				var xy = Regex.Match( line, @"x:\s*([-+0-9.eE]+),\s*y:\s*([-+0-9.eE]+)" );
				if ( xy.Success ) (line.Contains( "m_Scale:" ) ? result.textureScale : result.textureOffset)[property] =
					new[] { double.Parse( xy.Groups[1].Value, CultureInfo.InvariantCulture ), double.Parse( xy.Groups[2].Value, CultureInfo.InvariantCulture ) };
			}
		}
		// A .vmat carries ONE UV transform: ToVmat emits g_vTexCoordScale/Offset from the albedo slot
		// (the first colour property whose texture resolves). Unity stores a pair per slot, so the
		// only slots that lose information are BOUND ones whose pair differs from the albedo slot's;
		// an unbound slot (m_Texture {fileID: 0}) has no transform that reaches the vmat, and an
		// identical pair is the albedo transform itself, so neither is a warning.
		if ( result.Textures.Count > 0 )
		{
			var albedo = ColorProperties.FirstOrDefault( p => result.Textures.ContainsKey( p ) ) ?? result.Textures.Keys.First();
			var albedoScale = result.textureScale.GetValueOrDefault( albedo );
			var albedoOffset = result.textureOffset.GetValueOrDefault( albedo );
			var differing = result.Textures.Keys.Where( slot =>
				!SameVec2( result.textureScale.GetValueOrDefault( slot ), albedoScale, 1 )
				|| !SameVec2( result.textureOffset.GetValueOrDefault( slot ), albedoOffset, 0 ) ).ToArray();
			if ( differing.Length > 0 )
				result.Warnings.Add( $"Texture tiling/offset differs from the albedo slot '{albedo}' on {differing.Length} slot(s) ({string.Join( ", ", differing.Take( 3 ) )}{(differing.Length > 3 ? ", ..." : "")}); a .vmat has one g_vTexCoordScale/Offset pair, so those slots keep the albedo transform." );
		}
		if ( result.Textures.ContainsKey( "_MetallicGlossMap" ) || result.Textures.ContainsKey( "_MaskMap" ) )
			result.Warnings.Add( "Packed metallic/smoothness or HDRP mask maps need channel separation; scalar metallic/roughness values were used." );
		result.Information.Add( "Review the converted material: custom shaders, normal-map conventions and advanced Unity settings are not reproduced exactly." );
		return result;
	}

	/// <summary>
	/// HDRP 17 stores feature keywords as a YAML list under m_ValidKeywords and writes no
	/// m_ShaderKeywords line at all; older serializations write one space-separated m_ShaderKeywords
	/// line. m_InvalidKeywords names features that are off, so it is never read.
	/// </summary>
	static void ReadKeywords( string text, HashSet<string> keywords, HashSet<string> valid, HashSet<string> invalid, HashSet<string> legacy )
	{
		void Add( string token, HashSet<string> target, bool alsoMerged )
		{
			if ( token.Length == 0 ) return;
			target?.Add( token );
			if ( alsoMerged ) keywords.Add( token );
		}
		void Inline( string tail, HashSet<string> target, bool alsoMerged )
		{
			foreach ( var token in tail.Trim( '[', ']' ).Split( new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries ) )
				Add( token, target, alsoMerged );
		}
		HashSet<string> list = null;
		bool alsoMerged = false;
		foreach ( var raw in text.Split( '\n' ) )
		{
			var line = raw.Trim();
			if ( line.StartsWith( "m_ValidKeywords:", StringComparison.Ordinal ) )
			{
				list = valid; alsoMerged = true;
				Inline( line["m_ValidKeywords:".Length..], list, alsoMerged );
				continue;
			}
			if ( line.StartsWith( "m_InvalidKeywords:", StringComparison.Ordinal ) )
			{
				// Explicitly OFF: record it, but never let it enable a feature.
				list = invalid; alsoMerged = false;
				Inline( line["m_InvalidKeywords:".Length..], list, alsoMerged );
				continue;
			}
			if ( line.StartsWith( "m_ShaderKeywords:", StringComparison.Ordinal ) )
			{
				list = legacy; alsoMerged = true;
				Inline( line["m_ShaderKeywords:".Length..], list, alsoMerged );
				continue;
			}
			if ( list != null && line.StartsWith( "- ", StringComparison.Ordinal ) )
			{
				Add( line[2..].Trim(), list, alsoMerged );
				continue;
			}
			list = null;
			alsoMerged = false;
		}
	}

	public void ConfigureShader( string source )
	{
		ShaderName = Regex.Match( source, "Shader\\s+\"([^\"]+)\"" ).Groups[1].Value;
		declaredProperties = Regex.Matches( source, "(?m)^\\s*(?:\\[[^\\]\\r\\n]*\\]\\s*)*(_[A-Za-z0-9_]+)\\s*\\(\\s*\"[^\"]*\"\\s*," )
			.Select( m => m.Groups[1].Value ).ToHashSet();
		if ( declaredProperties.Count > 0 )
		{
			// Unity retains old shader properties in materials. Only use properties declared by the active shader.
			foreach ( var stale in Textures.Keys.Where( k => !declaredProperties.Contains( k ) ).ToArray() ) Textures.Remove( stale );
		}
		shaderAlphaTest = Regex.IsMatch( source, "\"RenderType\"\\s*=\\s*\"TransparentCutout\"" );
		shaderBackfaces = Regex.IsMatch( source, @"(?m)^\s*Cull\s+Off\s*$", RegexOptions.IgnoreCase );
		shaderTranslucent = Regex.IsMatch( source, "\"RenderType\"\\s*=\\s*\"Transparent\"" );
		if ( !string.IsNullOrEmpty( ShaderName ) ) Warnings.Add( $"Shader '{ShaderName}' is approximated using s&box's complex shader; shader code and graph behavior are not translated." );
	}

	public void PrepareChannels( Func<string, int, double, bool, string> extract )
	{
		void Channel( string target, string guid, int channel, double scale = 1, bool invert = false )
		{
			var path = extract( guid, channel, scale, invert );
			if ( path != null ) channelImages[target] = path;
		}
		if ( Urp )
		{
			// NEW MAPPING (URP Lit): metalness in the selected _MetallicGlossMap channel,
			// smoothness in its gloss channel, AO in _OcclusionMap and height in _ParallaxMap.
			// Every channel/scale is developer-tweakable; Standard/HDRP never consult these knobs.
			if ( Textures.TryGetValue( "_MetallicGlossMap", out var packed ) )
			{
				Channel( "metal", packed, UrpMetallicChannel );
				Channel( "rough", packed, UrpGlossChannel,
					Number( "_GlossMapScale", Number( "_Smoothness", 1 ) ) * UrpGlossScale, UrpGlossInvert );
			}
			if ( Textures.TryGetValue( "_OcclusionMap", out var urpAo ) ) Channel( "ao", urpAo, UrpOcclusionChannel );
			if ( Textures.TryGetValue( "_ParallaxMap", out var height ) )
				Channel( "height", height, UrpParallaxChannel, UrpParallaxScale, UrpParallaxInvert );
		}
		else if ( Textures.TryGetValue( "_MetallicGlossMap", out var packed ) )
		{
			Channel( "metal", packed, 0 );
			Channel( "rough", packed, 3, Number( "_GlossMapScale", Number( "_Smoothness", 1 ) ), true );
		}
		if ( Textures.TryGetValue( "_MaskMap", out var mask ) )
		{
			// HDRP Lit authors metalness and smoothness through remaps, and the extractor's scale-then-
			// invert order expresses them exactly while the remap starts at 0: metal = max * R and
			// roughness = 1 - max * A. _MetallicRemapMax 0 means the author made the material fully
			// non-metallic, so no metalness texture is generated at all and g_flMetalness stays 0.
			if ( MetalRemapMax > RemapEpsilon )
				Channel( "metal", mask, 0, IsDefaultRemap( MetalRemapMin, MetalRemapMax ) ? 1 : RemapSpan( MetalRemapMin, MetalRemapMax ) );
			Channel( "ao", mask, 1 );
			// TerrainLit stores height in B; HDRP Lit stores a detail mask instead.
			if ( terrainLayer ) Channel( "height", mask, 2 );
			Channel( "rough", mask, 3, IsDefaultRemap( SmoothRemapMin, SmoothRemapMax ) ? 1 : RemapSpan( SmoothRemapMin, SmoothRemapMax ), true );
			if ( MetalRemapMin > RemapEpsilon || SmoothRemapMin > RemapEpsilon )
				Warnings.Add( "HDRP's mask remap minimum cannot be baked into the metalness or roughness channel; the remap was applied from 0. Raise the channel's floor in the material editor." );
		}
		if ( !Urp && Textures.TryGetValue( "_OcclusionMap", out var ao ) ) Channel( "ao", ao, 1 );
		if ( AlphaTest || Translucent )
		{
			// HDRP keeps a _MainTex mirror of the base-colour map for GI baking; the base-colour alpha is
			// the authored opacity, so it is tried first even though both usually name one texture.
			IEnumerable<string> sources = Hdrp ? ColorProperties.Prepend( "_BaseColorMap" ) : ColorProperties;
			foreach ( var property in sources )
			{
				if ( !Textures.TryGetValue( property, out var guid ) ) continue;
				Channel( "opacity", guid, 3 );
				if ( channelImages.ContainsKey( "opacity" ) ) break;
			}
			// Foliage.shadergraph branches VertexColor.b <= 0.5 to _Trunk_Texture for both BaseColor and Alpha.
			if ( IsFoliageUseCase && Textures.TryGetValue( "_Trunk_Texture", out var trunkGuid ) )
				Channel( "trunk_opacity", trunkGuid, 3 );
		}
		if ( channelImages.Count > 0 ) Warnings.RemoveAll( w => w.StartsWith( "Packed metallic/" ) || w.StartsWith( "Unity terrain mask channels" ) );
	}

	static UnityMaterial ParseTerrainLayer( string text )
	{
		var result = new UnityMaterial { terrainLayer = true };
		var tile = Regex.Match( text, @"(?m)^\s*m_TileSize:\s*\{\s*x:\s*([-+0-9.eE]+)\s*,\s*y:\s*([-+0-9.eE]+)\s*\}" );
		if ( tile.Success
			&& double.TryParse( tile.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var tileX )
			&& double.TryParse( tile.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var tileY ) )
		{
			result.Numbers["_TileSizeX"] = tileX;
			result.Numbers["_TileSizeY"] = tileY;
			if ( Math.Abs( tileX - tileY ) > 1e-4 )
				result.Warnings.Add( $"Terrain layer tile size is {tileX}x{tileY} m; s&box terrain uses one UV scale, so the X size was used." );
		}
	foreach ( var (source, target) in new[] { ("m_DiffuseTexture", "_MainTex"), ("m_NormalMapTexture", "_BumpMap"), ("m_MaskMapTexture", "_MaskMap") } )
	{
		var line = text.Split( '\n' ).FirstOrDefault( l => l.TrimStart().StartsWith( source + ":", StringComparison.Ordinal ) );
		if ( line != null && References( line ).FirstOrDefault() is string guid ) result.Textures[target] = guid;
	}
	foreach ( var (source, target) in new[] { ("m_Metallic", "_Metallic"), ("m_Smoothness", "_Smoothness"), ("m_NormalScale", "_BumpScale") } )
	{
		var match = Regex.Match( text, @"(?m)^\s*" + source + @":\s*([-+0-9.eE]+)" );
		if ( match.Success && double.TryParse( match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value ) ) result.Numbers[target] = value;
	}
	result.Warnings.Add( "Terrain layer converted; review world tiling, normal strength and remapping in the terrain material editor." );
	if ( result.Textures.ContainsKey( "_MaskMap" ) ) result.Warnings.Add( "Unity terrain mask channels need separation; packed mask was preserved as a source texture." );
	return result;
}

	internal string ResolveTexture( Func<string, string> resolve, params string[] names ) => Texture( resolve, names );
	string Texture( Func<string, string> resolve, params string[] names )
	{
		foreach ( var name in names )
			if ( Textures.TryGetValue( name, out var guid ) && resolve( guid ) is string path ) return path;
		return null;
	}
	public double Number( string name, double fallback ) => Numbers.GetValueOrDefault( name, fallback );
	// The material editor writes fixed-precision scalars and six-decimal colour channels.
	internal static string FormatFloat( double value ) => F( value );
	internal static string FormatColor( double value ) => C( value );
	static string F( double value ) => (double.IsFinite( value ) ? value : 0).ToString( "0.000", CultureInfo.InvariantCulture );
	static string C( double value ) => (double.IsFinite( value ) ? value : 0).ToString( "0.000000", CultureInfo.InvariantCulture );
	internal static string Quote( string value ) => JsonSerializer.Serialize( value );

	/// <summary>The albedo texture a generated material should be named after, if it has an unambiguous one.</summary>
	public string ColorTextureGuid
	{
		get
		{
			var primary = PrimaryColorProperties.Where( Textures.ContainsKey ).Select( p => Textures[p] )
				.Distinct( StringComparer.OrdinalIgnoreCase ).Take( 2 ).ToArray();
			if ( primary.Length > 0 ) return primary.Length == 1 ? primary[0] : null;
			return ColorProperties.Where( Textures.ContainsKey ).Select( p => Textures[p] )
				.Distinct( StringComparer.OrdinalIgnoreCase ).Take( 2 ).ToArray() is { Length: 1 } single ? single[0] : null;
		}
	}

	/// <summary>
	/// NEW MAPPING (Shader Graph triplanar): when Unity's first-wins property list selects a Top
	/// face for albedo/normal, use the authored Side face (Bottom fallback) for the single s&box
	/// texture instead. Only Shader Graph materials that enable the triplanar path are touched;
	/// the global property arrays, material naming and UV inputs stay exactly as they were.
	/// </summary>
	string ApplyTriplanarSingleFace( Func<string, string> resolve, ref (string Property, string Path) color,
		ref (string Property, string Path) normal )
	{
		if ( !IsShaderGraph || !PreferTriplanarSideTextures ) return null;
		bool useColor = color.Property == "_Triplanar_Texture_Top" && Number( "_Enable_Triplanar_Texture", 0 ) == 1;
		bool useNormal = normal.Property == "_Triplanar_Normal_Texture_Top" && Number( "_Enable_Triplanar_Normals", 0 ) == 1;
		if ( !useColor && !useNormal ) return null;

		var faces = TriplanarSingleTextureFace == TriplanarFace.Bottom
			? new[] { "Bottom", "Side" } : new[] { "Side", "Bottom" };
		string colorFace = null, colorPath = null, normalFace = null, normalPath = null;
		foreach ( var face in faces )
		{
			if ( useColor && colorFace == null && Textures.TryGetValue( "_Triplanar_Texture_" + face, out var colorGuid )
				&& resolve( colorGuid ) is string cp )
			{
				colorFace = face; colorPath = cp;
			}
			if ( useNormal && normalFace == null && Textures.TryGetValue( "_Triplanar_Normal_Texture_" + face, out var normalGuid )
				&& resolve( normalGuid ) is string np )
			{
				normalFace = face; normalPath = np;
			}
		}
		if ( colorFace != null ) color = ( "_Triplanar_Texture_" + colorFace, colorPath );
		if ( normalFace != null ) normal = ( "_Triplanar_Normal_Texture_" + normalFace, normalPath );

		string Describe( bool applies, string face, string property, string suffix ) => !applies ? "not authored for triplanar"
			: face != null ? $"{face} face ({property}{face}{suffix})"
			: "Top retained - no Side/Bottom source was available (not a silent fallback)";

		return $"NEW MAPPING (Shader Graph triplanar): albedo = {Describe( useColor, colorFace, "_Triplanar_Texture_", "" )}; "
			+ $"normal = {Describe( useNormal, normalFace, "_Triplanar_Normal_Texture_", "" )}. "
			+ $"s&box's single-texture complex.shader route cannot reproduce Unity's orientation blend. "
			+ $"Controlled by PreferTriplanarSideTextures / TriplanarSingleTextureFace.";
	}

	/// <summary>
	/// NEW MAPPING (Shader Graph triplanar, generated-shader route): the converted graph keeps Unity's
	/// three-face orientation blend, but the emitted shader cannot express it. Measured in
	/// imported/shadergraph/polygonshader_sg.shader: the Top and Side weights are the constants 1.0
	/// with no surface-normal term, the Side face is projected from a constant U
	/// (float3 t22 = t21.z * 0.000000; float2 t23 = float2( t22, t21.y )), and the triplanar normal is
	/// assembled from a zero vector (float3 t184 = float3( t183 ) with t183 = 0, then
	/// normalize( float3( ( t180.xy + t184.xy ) * 0.5, t180.z * t184.z ) )). On a rock mesh that renders
	/// one texture column smeared across the model instead of texture that fits its geometry. Bind the
	/// single side face through the shader's base-texture path on the mesh's own UVs instead - the same
	/// face ApplyTriplanarSingleFace already selects for the hand-port route - and clear both triplanar
	/// flags, which is also what makes the normal term well-formed. Developer-tweakable through the same
	/// PreferTriplanarSideTextures / TriplanarSingleTextureFace knobs; with the flag off the legacy
	/// triplanar bindings are emitted unchanged.
	/// </summary>
	string ApplyTriplanarToGeneratedShader( Func<string, string> resolve, List<(string Key, string Value)> values )
	{
		if ( !PreferTriplanarSideTextures || Number( "_Enable_Triplanar_Texture", 0 ) != 1 ) return null;

		var faces = TriplanarSingleTextureFace == TriplanarFace.Bottom
			? new[] { "Bottom", "Side" } : new[] { "Side", "Bottom" };
		string face = null, path = null;
		foreach ( var candidate in faces )
		{
			if ( Textures.TryGetValue( "_Triplanar_Texture_" + candidate, out var guid ) && resolve( guid ) is string resolved )
			{
				face = candidate;
				path = resolved;
				break;
			}
		}
		if ( face == null ) return null;

		var scale = textureScale.GetValueOrDefault( "_Triplanar_Texture_" + face ) ?? new[] { 1.0, 1.0 };
		void Set( string key, string value )
		{
			values.RemoveAll( v => v.Key == key );
			values.Add( (key, value) );
		}
		Set( "g_bEnableTriplanarTexture", Quote( "0" ) );
		Set( "g_bEnableTriplanarNormals", Quote( "0" ) );
		Set( "g_bEnableBaseTexture", Quote( "1" ) );
		Set( "TextureBaseTexture", Quote( path ) );
		Set( "g_vBaseTiling", Quote( $"[{C( scale[0] )} {C( scale[1] )}]" ) );

		return $"NEW MAPPING (Shader Graph triplanar, generated shader): albedo = {face} face (TextureBaseTexture from _Triplanar_Texture_{face}) on mesh UVs; g_bEnableTriplanarTexture/g_bEnableTriplanarNormals 0. The converted graph's triplanar blend is not usable (constant 1.0 Top+Side weights, Side projected from a constant U, triplanar normal normalized from a zero vector). Controlled by PreferTriplanarSideTextures / TriplanarSingleTextureFace.";
	}

	public string ToVmat( Func<string, string> resolve )
	{
		// ONE routing authority (task 48.1, Director answer 2): the replacement library decides whether
		// this material is a recognized use case, and only a material it does not recognize may bind a
		// generated shader. The order below IS the library's rule order, reproduced so a reader can see
		// the precedence in one place: water, glass, foliage, then the generated graph, then plain.
		// WHY water first: the visible plane keeps the source-faithful depth palette; WHY glass:
		// an untextured transparent Unity material is window glass and s&box draws that with its glass
		// shader; WHY foliage: FoliageVmat preserves the leaf/trunk split the generated graph cannot yet
		// drive (that is the translation half's remaining work, tasks 48.4/48.5).
		var route = UnityShaderHeuristic.Route( this );
		if ( route.Kind == ShaderReplacementKind.WaterSurface ) return UnityWater.ToWaterSurfaceVmat( this, resolve );
		if ( route.Kind == ShaderReplacementKind.Glass ) return GlassVmat( resolve );
		if ( route.Kind == ShaderReplacementKind.Foliage ) return FoliageVmat( resolve );
		// v1.0 default (Task 46): every other graph that converted drives its own generated shader. With
		// ReplaceHandPorts off the hand-written routes below stay in force, so the knob is an A/B switch.
		if ( ShaderGraphSettings.ReplaceHandPorts && HasGeneratedShader ) return ConvertedGraphVmat( resolve );

	// Grouped, sorted sections with all shader defaults present: the on-disk shape s&box's
	// material editor writes, so a generated material round-trips through it without churn.
	var sections = new List<(string Name, List<(string Key, string Value)> Values)>();
	List<(string, string)> Section( string name )
	{
		var values = new List<(string, string)>();
		sections.Add( (name, values) );
		return values;
	}
	var features = new List<string>();
	void Feature( string name ) => features.Add( name );

	var colorProperty = ColorProperties.FirstOrDefault( p => Textures.TryGetValue( p, out var guid ) && resolve( guid ) != null );
	// Keep the legacy property for tint/coordinate decisions; albedo and normal get their own
	// selections so the triplanar rule below cannot move the material's naming or UV inputs.
	(string Property, string Path) FirstTexture( Func<string, string> resolveTexture, IEnumerable<string> properties )
	{
		foreach ( var property in properties )
			if ( Textures.TryGetValue( property, out var guid ) && resolveTexture( guid ) is string path ) return (property, path);
		return (null, null);
	}
	var colorSelection = FirstTexture( resolve, ColorProperties );
	var normalSelection = FirstTexture( resolve, NormalProperties );
	var triplanarReport = ApplyTriplanarSingleFace( resolve, ref colorSelection, ref normalSelection );
	if ( triplanarReport != null ) Information.Add( triplanarReport );
	var metal = channelImages.GetValueOrDefault( "metal" );
	var emission = Texture( resolve, "_EmissionMap", "_EmissiveColorMap" );
	// URP gates SampleEmission on the _EMISSION keyword (Shaders/Utils/Emission.hlsl; the GUI
	// derives that keyword from globalIlluminationFlags, not from _EmissionColor). A mask or a
	// colour without the keyword cannot glow, so no Self Illum section and no F_SELF_ILLUM.
	// Report-only Shader Graph materials also carry stale _EmissionMap references when _EMISSION
	// is not valid; suppress fabricated self-illumination without changing their Pipeline.
	if ( (Urp || IsShaderGraph) && emission != null && !HasValidKeyword( "_EMISSION" ) ) emission = null;
	if ( metal != null ) Feature( "F_METALNESS_TEXTURE 1" );
	if ( AlphaTest ) Feature( "F_ALPHA_TEST 1" );
	if ( Backfaces ) Feature( "F_RENDER_BACKFACES 1" );
	if ( Translucent ) Feature( "F_TRANSLUCENT 1" );
	if ( emission != null ) Feature( "F_SELF_ILLUM 1" );

	var ao = Section( "Ambient Occlusion" );
	ao.Add( ("g_flAmbientOcclusionDirectDiffuse", Quote( F( 0 ) )) );
	ao.Add( ("g_flAmbientOcclusionDirectSpecular", Quote( F( 0 ) )) );
	ao.Add( ("TextureAmbientOcclusion", Quote( channelImages.GetValueOrDefault( "ao" ) ?? Texture( resolve, "_OcclusionMap", "_Occlusion" ) ?? "materials/default/default_ao.tga" )) );

	if ( AlphaTest )
	{
		var alpha = Section( "Alpha Test" );
		alpha.Add( ("g_flAlphaTestReference", Quote( F( AlphaCutoff ) )) );
		alpha.Add( ("g_flAntiAliasedEdgeStrength", Quote( F( 1 ) )) );
	}

	var color = Section( "Color" );
	color.Add( ("g_flModelTintAmount", Quote( F( 1 ) )) );
	var tint = new[] { 1.0, 1.0, 1.0, 1.0 };
	if ( Colors.TryGetValue( "_BaseColor", out var baseColor ) || colorProperty == "_Diffuse" && Colors.TryGetValue( "_MainColor", out baseColor ) || Colors.TryGetValue( "_Color", out baseColor ) ) tint = baseColor;
	if ( IsShaderGraph )
	{
		// M1 (confirmed by the Foliage.shadergraph Branch walk): the flat colour REPLACES
		// albedo in Unity, while g_vColorTint MULTIPLIES TextureColor in s&box. Copying
		// _Leaf_Base_Color / _Trunk_Base_Color as a tint over an already-coloured albedo
		// double-darkens foliage. The no-albedo fallback is materials/default/default_color.tga,
		// a 1x1 24-bit TGA whose single pixel is 187/187/187 (light grey, not white), so the
		// same tint darkens that path too. Suppression is unconditional; a faithful flat-colour
		// look would need a neutral albedo, which is not recovered Unity data. KNOWN LIMITATION:
		// Unity's noise-modulated flat colour is not reproduced here - s&box shows the textured
		// albedo with a white tint. That appearance difference is recorded in task.md.
		if ( tint.Take( 3 ).All( v => Math.Abs( v - 1.0 ) < 1e-6 )
			&& Colors.TryGetValue( "_Tint", out var sgTint ) && sgTint.Take( 3 ).Any( v => v > 0 ) )
			tint = new[] { sgTint[0], sgTint[1], sgTint[2], sgTint[3] > 0 ? sgTint[3] : 1.0 };
	}
	color.Add( ("g_vColorTint", Quote( $"[{C( tint[0] )} {C( tint[1] )} {C( tint[2] )} {C( tint[3] )}]" )) );
	color.Add( ("TextureColor", Quote( colorSelection.Path ?? "materials/default/default_color.tga" )) );

	var fade = Section( "Fade" );
	fade.Add( ("g_flFadeExponent", Quote( F( 1 ) )) );

	var fog = Section( "Fog" );
	fog.Add( ("g_bFogEnabled", Quote( "1" )) );

	var metalness = Section( "Metalness" );
	if ( metal != null ) metalness.Add( ("TextureMetalness", Quote( metal )) );
	else metalness.Add( ("g_flMetalness", Quote( F( Remap( Number( "_Metallic", 0 ), MetalRemapMin, MetalRemapMax ) ) )) );

	var normal = Section( "Normal" );
	var normalMap = normalSelection.Path;
	if ( normalMap != null )
	{
		normal.Add( ("g_flLightRangeForSelfShadowNormals", Quote( F( 0.707 ) )) );
		// HDRP renamed Standard's _BumpScale to _NormalScale and defaults both to 1.
		normal.Add( ("g_flNormalMapScaleFactor", Quote( F( Hdrp ? Number( "_NormalScale", Number( "_BumpScale", 1 ) ) : Number( "_BumpScale", 1 ) ) )) );
	}
	normal.Add( ("TextureNormal", Quote( normalMap ?? "materials/default/default_normal.tga" )) );

	var roughness = Section( "Roughness" );
	// HDRP's smoothness remap is min + (max - min) * smoothness; roughness is its complement, so a
	// remapped scalar keeps the authored range while a remapped mask was already baked into the channel.
	var smoothness = Remap( Math.Clamp( Number( "_Smoothness", Number( "_Glossiness", 0.5 ) ), 0, 1 ), SmoothRemapMin, SmoothRemapMax );
	roughness.Add( ("g_flRoughnessScaleFactor", Quote( F( channelImages.ContainsKey( "rough" ) ? 1 : 1 - smoothness ) )) );
	roughness.Add( ("TextureRoughness", Quote( channelImages.GetValueOrDefault( "rough" ) ?? "materials/default/default_rough.tga" )) );

	if ( emission != null )
	{
		// HDRP tints emission with [HDR] _EmissiveColor and scales it with _EmissiveIntensity;
		// _EmissionColor is Standard's field and stays (1,1,1) on HDRP materials even when the
		// authored tint is coloured, so it is only the fallback.
		var glow = (Hdrp ? Colors.GetValueOrDefault( "_EmissiveColor" ) : null) ?? Colors.GetValueOrDefault( "_EmissionColor", new[] { 1.0, 1.0, 1.0, 1.0 } );
		if ( Hdrp && Number( "_UseEmissiveIntensity", 0 ) == 1 )
		{
			var intensity = Number( "_EmissiveIntensity", 1 );
			glow = new[] { glow[0] * intensity, glow[1] * intensity, glow[2] * intensity, glow[3] };
		}
		// Unity stores an unused emission colour as black; the mask texture is the real signal,
		// and a black tint here would silently multiply the self-illum away.
		if ( glow.Take( 3 ).All( c => c <= 0 ) ) glow = new[] { 1.0, 1.0, 1.0, glow[3] };
		// An HDR tint above 1 is a light source's energy. s&box keeps the same energy in
		// g_flSelfIllumBrightness with a unit tint, which survives the colour-space round trip
		// that an out-of-range colour channel would not.
		var peak = glow.Take( 3 ).Max();
		if ( peak > 1 ) glow = new[] { glow[0] / peak, glow[1] / peak, glow[2] / peak, glow[3] };
		var illum = Section( "Self Illum" );
		illum.Add( ("g_flSelfIllumAlbedoFactor", Quote( F( 1 ) )) );
		illum.Add( ("g_flSelfIllumBrightness", Quote( F( peak > 1 ? peak : 0 ) )) );
		illum.Add( ("g_flSelfIllumScale", Quote( F( 1 ) )) );
		illum.Add( ("g_vSelfIllumOffset", Quote( $"[{F( 0 )} {F( 0 )}]" )) );
		illum.Add( ("g_vSelfIllumScrollSpeed", Quote( $"[{F( 0 )} {F( 0 )}]" )) );
		illum.Add( ("g_vSelfIllumTint", Quote( $"[{C( glow[0] )} {C( glow[1] )} {C( glow[2] )} {C( glow[3] )}]" )) );
		illum.Add( ("TextureSelfIllumMask", Quote( emission )) );
	}

	if ( channelImages.TryGetValue( "opacity", out var opacity ) )
	{
		var translucent = Section( "Translucent" );
		translucent.Add( ("TextureTranslucency", Quote( opacity )) );
	}

	var coordinates = Section( "Texture Coordinates" );
	var scale = colorProperty != null ? textureScale.GetValueOrDefault( colorProperty ) : null;
	var offset = colorProperty != null ? textureOffset.GetValueOrDefault( colorProperty ) : null;
	coordinates.Add( ("g_vTexCoordOffset", Quote( $"[{F( offset?[0] ?? 0 )} {F( offset?[1] ?? 0 )}]" )) );
	coordinates.Add( ("g_vTexCoordScale", Quote( $"[{F( scale?[0] ?? 1 )} {F( scale?[1] ?? 1 )}]" )) );
	coordinates.Add( ("g_vTexCoordScrollSpeed", Quote( $"[{F( 0 )} {F( 0 )}]" )) );

	var text = new StringBuilder( "// THIS FILE IS AUTO-GENERATED\n\nLayer0\n{\n	shader " + Quote( DefaultShader ) + "\n" );
	if ( features.Count > 0 )
	{
		text.Append( "\n	//---- PBR ----\n" );
		foreach ( var feature in features ) text.Append( "	" ).Append( feature ).Append( '\n' );
	}
	foreach ( var (name, values) in sections.OrderBy( s => s.Name, StringComparer.Ordinal ) )
	{
		if ( values.Count == 0 ) continue;
		text.Append( $"\n	//---- {name} ----\n" );
		foreach ( var (key, value) in values ) text.Append( '	' ).Append( key ).Append( ' ' ).Append( value ).Append( '\n' );
	}
	// The material editor writes no trailing newline after the closing brace.
	return text.Append( '}' ).ToString();
}

	/// <summary>
	/// Emits a .vmat targeting FoliageShader for Unity Foliage.shadergraph materials, preserving
	/// separate leaf vs. trunk albedo/opacity/normal, flat-colour replacement, and two-frequency colour noise.
	/// </summary>
	string FoliageVmat( Func<string, string> resolve )
	{
		double[] PickColor( params string[] names )
		{
			foreach ( var n in names )
				if ( Colors.TryGetValue( n, out var c ) && c.Length >= 3 ) return c;
			return new[] { 1.0, 1.0, 1.0, 1.0 };
		}
		string Color3( params string[] names )
		{
			var c = PickColor( names );
			return Quote( $"[{C( c[0] )} {C( c[1] )} {C( c[2] )}]" );
		}
		string Vec2( string key, double defX, double defY )
		{
			if ( Colors.TryGetValue( key, out var v ) && v.Length >= 2 )
				return Quote( $"[{F( v[0] )} {F( v[1] )}]" );
			return Quote( $"[{F( defX )} {F( defY )}]" );
		}

		var sections = new List<(string Name, List<(string Key, string Value)> Values)>();
		List<(string, string)> Section( string name )
		{
			var values = new List<(string, string)>();
			sections.Add( (name, values) );
			return values;
		}
		var features = new List<string>();
		if ( AlphaTest ) features.Add( "F_ALPHA_TEST 1" );
		if ( Backfaces ) features.Add( "F_RENDER_BACKFACES 1" );
		if ( Translucent ) features.Add( "F_TRANSLUCENT 1" );

		if ( AlphaTest )
		{
			var alpha = Section( "Alpha Test" );
			alpha.Add( ("g_flAlphaTestReference", Quote( F( AlphaCutoff ) )) );
			alpha.Add( ("g_flAntiAliasedEdgeStrength", Quote( F( 1 ) )) );
		}

		var leafColor = Texture( resolve, "_Leaf_Texture" ) ?? Texture( resolve, ColorProperties ) ?? "materials/default/default_color.tga";
		var leafOpacity = channelImages.GetValueOrDefault( "opacity" );
		var trunkColor = Texture( resolve, "_Trunk_Texture" ) ?? leafColor;
		var trunkOpacity = channelImages.GetValueOrDefault( "trunk_opacity" ) ?? (Textures.ContainsKey( "_Trunk_Texture" ) ? null : leafOpacity);

		var color = Section( "Color" );
		color.Add( ("g_flModelTintAmount", Quote( F( 1 ) )) );
		color.Add( ("g_vColorTint", Quote( "[1.000000 1.000000 1.000000 1.000000]" )) );
		color.Add( ("TextureColor", Quote( leafColor )) );
		if ( leafOpacity != null ) color.Add( ("TextureTranslucency", Quote( leafOpacity )) );

		var leafFlat = Number( "_Leaf_Flat_Color", 0 ) == 1 || Number( "_LeafFlatColourSwitch", 0 ) == 1;
		var trunkFlat = Number( "_Trunk_Flat_Color_Switch", 0 ) == 1 || Number( "_TrunkFlatColourSwitch", 0 ) == 1;
		var useNoise = Number( "_Use_Color_Noise", 1 ) != 0;
		var smallFreq = Number( "_Color_Noise_Small_Freq", Number( "_ColourNoiseSmallScale", 0 ) );
		var largeFreq = Number( "_Color_Noise_Large_Freq", Number( "_ColourNoiseLargeScale", 0 ) );

		var foliage = Section( "Foliage" );
		foliage.Add( ("g_bLeafFlatColor", Quote( leafFlat ? "1" : "0" )) );
		foliage.Add( ("g_bTrunkFlatColor", Quote( trunkFlat ? "1" : "0" )) );
		foliage.Add( ("g_bUseColorNoise", Quote( useNoise ? "1" : "0" )) );
		foliage.Add( ("g_flColorNoiseLargeFreq", Quote( F( largeFreq ) )) );
		foliage.Add( ("g_flColorNoiseSmallFreq", Quote( F( smallFreq ) )) );
		foliage.Add( ("g_flLeafVertexThreshold", Quote( F( 0.5 ) )) );
		foliage.Add( ("g_flNoiseWorldScale", Quote( "0.0127" )) );
		foliage.Add( ("g_vLeafBaseColor", Color3( "_Leaf_Base_Color", "_LeafBaseColour" )) );
		foliage.Add( ("g_vLeafNoiseColor", Color3( "_Leaf_Noise_Color", "_LeafNoiseColour", "_Leaf_Base_Color", "_LeafBaseColour" )) );
		foliage.Add( ("g_vLeafNoiseLargeColor", Color3( "_Leaf_Noise_Large_Color", "_LeafNoiseLargeColour", "_Leaf_Base_Color", "_LeafBaseColour" )) );
		foliage.Add( ("g_vTrunkBaseColor", Color3( "_Trunk_Base_Color", "_TrunkBaseColour" )) );
		foliage.Add( ("g_vTrunkNoiseColor", Color3( "_Trunk_Noise_Color", "_TrunkNoiseColour", "_Trunk_Base_Color", "_TrunkBaseColour" )) );

		var fog = Section( "Fog" );
		fog.Add( ("g_bFogEnabled", Quote( "1" )) );

		var leafNormal = Number( "_Enable_Leaf_Normal", 0 ) == 1
			? (Texture( resolve, "_Leaf_Normal" ) ?? Texture( resolve, NormalProperties ) ?? "materials/default/default_normal.tga")
			: "materials/default/default_normal.tga";
		var trunkNormal = Number( "_Enable_Trunk_Normal", 0 ) == 1
			? (Texture( resolve, "_Trunk_Normal" ) ?? "materials/default/default_normal.tga")
			: "materials/default/default_normal.tga";
		var normal = Section( "Normal" );
		normal.Add( ("g_flNormalMapScaleFactor", Quote( F( Number( "_Leaf_Normal_Strength", Number( "_LeafNormalAmount", 1 ) ) ) )) );
		normal.Add( ("TextureNormal", Quote( leafNormal )) );

		var leafMetal = Math.Clamp( Number( "_Leaf_Metallic", Number( "_LeafMetallic", 0 ) ), 0, 1 );
		var trunkMetal = Math.Clamp( Number( "_Trunk_Metallic", Number( "_TrunkMetallic", 0 ) ), 0, 1 );
		var leafSmooth = Math.Clamp( Number( "_Leaf_Smoothness", Number( "_LeafSmoothness", 0.2 ) ), 0, 1 );
		var trunkSmooth = Math.Clamp( Number( "_Trunk_Smoothness", Number( "_TrunkSmoothness", 0.2 ) ), 0, 1 );
		var pbr = Section( "PBR" );
		pbr.Add( ("g_flAmbientOcclusionDirectDiffuse", Quote( F( 0 ) )) );
		pbr.Add( ("g_flLeafMetalness", Quote( F( leafMetal ) )) );
		pbr.Add( ("g_flLeafRoughness", Quote( F( 1 - leafSmooth ) )) );
		pbr.Add( ("g_flTrunkMetalness", Quote( F( trunkMetal ) )) );
		pbr.Add( ("g_flTrunkRoughness", Quote( F( 1 - trunkSmooth ) )) );
		pbr.Add( ("TextureAmbientOcclusion", Quote( Texture( resolve, "_Leaf_Ambient_Occlusion", "_Trunk_Ambient_Occlusion" ) ?? "materials/default/default_ao.tga" )) );
		pbr.Add( ("TextureRoughness", Quote( "materials/default/default_rough.tga" )) );

		var coords = Section( "Texture Coordinates" );
		coords.Add( ("g_vLeafOffset", Vec2( "_Leaf_Offset", 0, 0 )) );
		coords.Add( ("g_vLeafTiling", Vec2( "_Leaf_Tiling", 1, 1 )) );
		coords.Add( ("g_vTrunkOffset", Vec2( "_Trunk_Offset", 0, 0 )) );
		coords.Add( ("g_vTrunkTiling", Vec2( "_Trunk_Tiling", 1, 1 )) );

		var trunk = Section( "Trunk" );
		trunk.Add( ("TextureTrunkColor", Quote( trunkColor )) );
		trunk.Add( ("TextureTrunkNormal", Quote( trunkNormal )) );
		if ( trunkOpacity != null ) trunk.Add( ("TextureTrunkTranslucency", Quote( trunkOpacity )) );

		var text = new StringBuilder( "// THIS FILE IS AUTO-GENERATED\n\nLayer0\n{\n	shader " + Quote( FoliageShader ) + "\n" );
		if ( features.Count > 0 )
		{
			text.Append( "\n	//---- Rendering ----\n" );
			foreach ( var feature in features ) text.Append( "	" ).Append( feature ).Append( '\n' );
		}
		foreach ( var (name, values) in sections.OrderBy( s => s.Name, StringComparer.Ordinal ) )
		{
			if ( values.Count == 0 ) continue;
			text.Append( $"\n	//---- {name} ----\n" );
			foreach ( var (key, value) in values ) text.Append( '	' ).Append( key ).Append( ' ' ).Append( value ).Append( '\n' );
		}
		return text.Append( '}' ).ToString();
	}

	/// <summary>
	/// .vmat for a material whose Unity Shader Graph converted (v1.0): the shader line points at the
	/// generated .shader and every converted graph property is bound by its Unity reference. A texture
	/// property is emitted only when the material resolves a source texture, so the generated shader's
	/// own CreateInputTexture2D default stands in otherwise; a vector property is emitted only from a
	/// serialized colour (Unity writes vectors as x/y/z, which this parser does not recover). No
	/// feature line is invented: the generated shader declares no F_* combos of its own.
	/// </summary>
	string ConvertedGraphVmat( Func<string, string> resolve )
	{
		var referenceByUniform = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		if ( ConvertedGraph.ParametersByReference is { } byReference )
			foreach ( var (reference, parameter) in byReference )
				if ( parameter != null ) referenceByUniform.TryAdd( parameter.Name, reference );

		var values = new List<(string Key, string Value)>();
		foreach ( var parameter in ConvertedGraph.Parameters ?? Array.Empty<GraphParameter>() )
		{
			if ( !referenceByUniform.TryGetValue( parameter.Name, out var reference ) || string.IsNullOrEmpty( reference ) ) continue;
			if ( parameter.IsTexture )
			{
				var key = ShaderGraphManifest.TextureInputName( parameter );
				if ( key.Length == 0 || !Textures.TryGetValue( reference, out var guid ) ) continue;
				if ( resolve( guid ) is string path ) values.Add( (key, Quote( path )) );
				continue;
			}
			if ( Colors.TryGetValue( reference, out var color ) && color.Length >= 4 )
			{
				// Unity serializes an unused colour alpha as 0; binding that verbatim would erase the
				// uniform, so the importer's existing convention (1.0) applies. A float2/float3 uniform
				// takes only the components its declared type has.
				var width = parameter.HlslType switch { "float2" => 2, "float3" => 3, _ => 4 };
				var parts = new List<string>();
				for ( var i = 0; i < width && i < color.Length; i++ )
					parts.Add( C( i == 3 && color[3] <= 0 ? 1.0 : color[i] ) );
				values.Add( (parameter.Name, Quote( $"[{string.Join( " ", parts )}]" )) );
				continue;
			}
			// A vector whose components were not serialized as a colour keeps the shader default.
			if ( parameter.HlslType is not ("float" or "bool") || !Numbers.TryGetValue( reference, out var number ) ) continue;
			values.Add( (parameter.Name, Quote( parameter.HlslType == "bool" ? (number != 0 ? "1" : "0") : F( number ) )) );
		}

		if ( ApplyTriplanarToGeneratedShader( resolve, values ) is string triplanarGenerated ) Information.Add( triplanarGenerated );

		var text = new StringBuilder( "// THIS FILE IS AUTO-GENERATED\n\nLayer0\n{\n	shader " + Quote( GeneratedShaderPath ) + "\n" );
		// The generated shader declares F_ALPHA_TEST / F_TRANSLUCENT and vr_common_features' F_RENDER_BACKFACES;
		// forwarding the material's real flags restores the render-state layer the hand ports carried
		// (alpha clip, blend + no depth write, culling). No flag is invented: each mirrors a Unity source fact.
		var features = new List<string>();
		if ( AlphaTest ) features.Add( "F_ALPHA_TEST 1" );
		if ( Backfaces ) features.Add( "F_RENDER_BACKFACES 1" );
		if ( Translucent ) features.Add( "F_TRANSLUCENT 1" );
		if ( features.Count > 0 )
		{
			text.Append( "\n	//---- Rendering ----\n" );
			foreach ( var feature in features ) text.Append( '	' ).Append( feature ).Append( '\n' );
		}
		if ( values.Count > 0 )
		{
			text.Append( "\n	//---- Shader Graph ----\n" );
			foreach ( var (key, value) in values ) text.Append( '	' ).Append( key ).Append( ' ' ).Append( value ).Append( '\n' );
		}
		return text.Append( '}' ).ToString();
	}

	/// <summary>
	/// shaders/glass.shader in the material editor's on-disk shape. Glass takes constant colours
	/// in place of texture paths, so Unity's base colour and alpha become flat texture values.
	/// </summary>
	string GlassVmat( Func<string, string> resolve )
	{
		string Flat( double r, double g, double b, double a ) => Quote( $"[{C( r )} {C( g )} {C( b )} {C( a )}]" );
		var color = Colors.GetValueOrDefault( "_BaseColor" ) ?? Colors.GetValueOrDefault( "_Color" ) ?? new[] { 1.0, 1.0, 1.0, 1.0 };
		var metal = Math.Clamp( Number( "_Metallic", 0 ), 0, 1 );
		var rough = 1 - Math.Clamp( Number( "_Smoothness", Number( "_Glossiness", 0.5 ) ), 0, 1 );
		var normal = Texture( resolve, NormalProperties ) ?? "materials/default/default_normal.tga";
		var text = new StringBuilder( "// THIS FILE IS AUTO-GENERATED\n\nLayer0\n{\n	shader \"shaders/glass.shader\"\n" );
		text.Append( "\n	//---- Blending ----\n	F_ADDITIVE_BLEND 1\n" );
		// glass.shader takes its CullMode from F_RENDER_BACKFACES (common/features.hlsl); without it a
		// double-sided pane loses every back face, exactly as HDRP did.
		if ( Backfaces ) text.Append( "\n	//---- Rendering ----\n	F_RENDER_BACKFACES 1\n" );
		text.Append( "\n	//---- Glass ----\n	F_GLASS_QUALITY 1 // Simple Glass ( Faster To Render )\n" );
		text.Append( "\n	//---- Fog ----\n	g_bFogEnabled \"1\"\n" );
		text.Append( "\n	//---- Glass ----\n	g_flRefractionStrength \"1.005\"\n" );
		text.Append( "\n	//---- Material ----\n" );
		foreach ( var (key, value) in new[]
		{
			("g_flTintColor", Flat( 1, 1, 1, 0 )),
			("TextureAmbientOcclusion", Flat( 1, 1, 1, 0 )),
			("TextureBlendMask", Flat( 1, 1, 1, 0 )),
			("TextureColor", Flat( color[0], color[1], color[2], color[3] )),
			("TextureMetalness", Flat( metal, metal, metal, 0 )),
			("TextureNormal", Quote( normal )),
			("TextureRoughness", Flat( rough, rough, rough, 0 )),
			("TextureTintMask", Flat( 1, 1, 1, 0 )),
			("TextureTranslucency", Flat( color[3], color[3], color[3], 0 )),
		} ) text.Append( '	' ).Append( key ).Append( ' ' ).Append( value ).Append( '\n' );
		return text.Append( '}' ).ToString();
	}

	public string ToTmat( Func<string, string> resolve )
	{
		// TerrainMaterial image fields are source image paths, not .vmat references.
		var tileSizeMetres = Number( "_TileSizeX", 0 );
		var uvScale = tileSizeMetres > 0
			? tileSizeMetres * UnityPrefabExport.UnitsPerMetre / TerrainTileUnitsInches
			: 1.0;
		var values = new Dictionary<string, object>
		{
			["__version"] = 1,
			["AlbedoImage"] = "materials/default/default_color.tga",
			["NormalImage"] = "materials/default/default_normal.tga",
			["RoughnessImage"] = "materials/default/default_rough.tga",
			["AOImage"] = "materials/default/default_ao.tga",
			["HeightImage"] = "materials/default/default_ao.tga",
			["UVScale"] = uvScale,
		["Metalness"] = Math.Clamp( Number( "_Metallic", 0 ), 0, 1 ),
		["NormalStrength"] = Math.Clamp( Number( "_BumpScale", 1 ), 0.1, 10 ),
		["HeightBlendStrength"] = 1.0,
		["DisplacementScale"] = 0.0,
		["NoTiling"] = false,
		["__references"] = Array.Empty<object>()
	};
	void Set( string key, params string[] names )
	{
		var value = Texture( resolve, names );
		if ( value != null ) values[key] = value;
	}
	Set( "AlbedoImage", "_BaseMap", "_Diffuse", "_MainTex", "_Albedo", "_BaseColorMap" );
	Set( "NormalImage", "_BumpMap", "_Normal", "_NormalMap" );
	Set( "AOImage", "_OcclusionMap", "_Occlusion" );
	Set( "HeightImage", "_ParallaxMap", "_HeightMap" );
	foreach ( var (channel, field) in new[] { ("rough", "RoughnessImage"), ("ao", "AOImage"), ("height", "HeightImage") } )
		if ( channelImages.TryGetValue( channel, out var image ) ) values[field] = image;
	return JsonSerializer.Serialize( values, new JsonSerializerOptions { WriteIndented = true } );
}
}
