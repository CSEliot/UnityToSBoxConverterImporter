using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ImportUnityPackage;

/// <summary>One Shader Graph property mapped to a typed s&box VFX parameter (JSON-serialisable).</summary>
public sealed record GraphParameter(
	string Name,
	string HlslType,
	string UiType,
	string Group,
	IReadOnlyList<double> DefaultComponents,
	bool IsTexture,
	string SamplerName,
	string Declaration );

/// <summary>
/// Deterministic property manifest: every GraphProperty gets one typed parameter, a stable g_* name,
/// and the exact annotation syntax accepted by the Dev ShaderCompiler (DefaultN/RangeN/UiType/UiGroup).
/// Texture properties get a texture/sampler pair and no scalar temp.
/// </summary>
public sealed class ShaderGraphManifest
{
	readonly List<GraphParameter> parameters = new();
	readonly Dictionary<string, GraphParameter> byPropertyId = new( StringComparer.Ordinal );
	readonly Dictionary<string, GraphParameter> byReference = new( StringComparer.OrdinalIgnoreCase );
	readonly HashSet<string> usedNames = new( StringComparer.Ordinal );

	public ShaderGraphManifest( IEnumerable<GraphProperty> properties )
	{
		foreach ( var property in properties ?? Array.Empty<GraphProperty>() )
		{
			// A Unity script global is a lookup into a channel some C# writes, not a material value.
			// Emitting it would mint one material parameter per graph and, for _WindDirection, a
			// g_vWindDirection that shadows the engine's own per-view wind uniform.
			if ( ShaderGraphPipelineGlobals.IsScriptGlobal( property.Reference ) ) continue;
			var parameter = Create( property, parameters.Count );
			parameters.Add( parameter );
			byPropertyId.TryAdd( property.Id, parameter );
			// A material binds by Unity property reference (e.g. _Leaf_Texture), never by graph object id.
			if ( !string.IsNullOrEmpty( property.Reference ) ) byReference.TryAdd( property.Reference, parameter );
		}
	}

	public IReadOnlyList<GraphParameter> Parameters => parameters;
	/// <summary>Unity property reference -> emitted parameter. Ordinal-ignore-case; first duplicate wins.</summary>
	public IReadOnlyDictionary<string, GraphParameter> ByReference => byReference;
	public IReadOnlyList<string> Declarations => parameters.Select( p => p.Declaration ).ToArray();
	public string SamplerName => "g_sAniso";

	public GraphParameter ParameterByName( string name ) =>
		name != null ? parameters.FirstOrDefault( p => string.Equals( p.Name, name, StringComparison.Ordinal ) ) : null;

	public string UniformName( GraphProperty property ) =>
		property != null && byPropertyId.TryGetValue( property.Id, out var found ) ? found.Name : "0.000000";

	public static string Pascal( string reference )
	{
		var chars = ( reference ?? string.Empty ).Where( char.IsLetterOrDigit ).ToArray();
		if ( chars.Length == 0 ) return "Property";
		return char.ToUpperInvariant( chars[0] ) + new string( chars.Skip( 1 ).ToArray() );
	}

	/// <summary>
	/// The .vmat key for a texture parameter: the CreateInputTexture2D input name carried in its
	/// declaration (e.g. TextureColor). A material binds that name, never the g_t* uniform.
	/// </summary>
	public static string TextureInputName( GraphParameter parameter )
	{
		const string opener = "CreateInputTexture2D( ";
		var declaration = parameter?.Declaration ?? string.Empty;
		var start = declaration.IndexOf( opener, StringComparison.Ordinal );
		if ( start < 0 ) return string.Empty;
		start += opener.Length;
		var end = declaration.IndexOf( ',', start );
		return end < 0 ? string.Empty : declaration[start..end].Trim();
	}

	GraphParameter Create( GraphProperty property, int index )
	{
		var texture = property.IsTexture;
		var type = texture ? "Texture2D" : property.Type switch
		{
			"BooleanShaderProperty" => "bool",
			"Vector1ShaderProperty" => "float",
			"Vector2ShaderProperty" => "float2",
			"Vector3ShaderProperty" => "float3",
			"ColorShaderProperty" => "float4",
			"GradientShaderProperty" => "float4",
			_ => "float"
		};
		var width = type == "float2" ? 2 : type == "float3" ? 3 : type == "float4" ? 4 : 1;
		var components = new double[width];
		for ( var i = 0; i < width; i++ )
			components[i] = i < property.Components.Count ? property.Components[i] : 0;

		var prefix = texture ? "t" : type == "bool" ? "b" : width > 1 ? "v" : "fl";
		var name = ShaderGraphSettings.UniformPrefix + prefix + Pascal( property.Reference );
		if ( !usedNames.Add( name ) ) name += "_" + index.ToString( CultureInfo.InvariantCulture );
		var group = "ShaderGraph," + ( ( index + 1 ) * 10 ).ToString( CultureInfo.InvariantCulture );

		var uiType = property.Type == "BooleanShaderProperty" ? "CheckBox"
			: property.Type == "ColorShaderProperty" ? "Color"
			: type == "float" && property.HasRange && property.FloatType == 1 ? "Slider"
			: string.Empty;
		var annotations = new List<string>();
		if ( uiType.Length > 0 ) annotations.Add( $"UiType( {uiType} )" );
		annotations.Add( $"UiGroup( \"{group}\" )" );
		if ( texture )
		{
			// A normal map is a linear, decode-me texture: declaring it Srgb with a (1,1,1) default both
			// gamma-decodes the vector and biases an unbound slot off-surface (engine precedent: glass.shader).
			var normalMap = IsNormalMap( property );
			var textureName = "Texture" + Pascal( property.Reference );
			var sampling = normalMap ? "Linear" : "Srgb";
			var mipMode = normalMap ? "NormalizeNormals" : "";
			var channelSuffix = normalMap ? "_normal" : "_color";
			var defaultColor = normalMap ? "Default3( 0.5, 0.5, 1.0 )" : "Default3( 1.0, 1.0, 1.0 )";
			var create = $"CreateInputTexture2D( {textureName}, {sampling}, 8, \"{mipMode}\", \"{channelSuffix}\", \"{group}\", {defaultColor} );";
			// A colour texture must declare its alpha channel: graphs read texture .w as opacity and
			// clip against it, and Channel( RGB ) leaves .w at 0, which discards every alpha-tested pixel.
			var channels = normalMap ? "RGB" : "RGBA";
			var declaration = $"Texture2D {name} < Channel( {channels}, Box( {textureName} ), {sampling} ); OutputFormat( BC7 ); SrgbRead( {( normalMap ? "false" : "true" )} ); >;";
			return new( name, type, uiType, group, Array.Empty<double>(), true, SamplerName, create + "\n	" + declaration );
		}

		annotations.Add( width == 1 ? $"Default( {Fmt( components[0] )} )"
			: $"Default{width}( {string.Join( ", ", components.Select( Fmt )) } )" );
		if ( property.HasRange && property.FloatType == 1 )
		{
			var mins = string.Join( ", ", Enumerable.Repeat( Fmt( property.RangeMin ), width ) );
			var maxes = string.Join( ", ", Enumerable.Repeat( Fmt( property.RangeMax ), width ) );
			annotations.Add( width == 1 ? $"Range( {Fmt( property.RangeMin )}, {Fmt( property.RangeMax )} )"
				: $"Range{width}( {mins}, {maxes} )" );
		}
		var line = $"{type} {name} < {string.Join( "; ", annotations )}; >;";
		return new( name, type, uiType, group, components, false, string.Empty, line );
	}

	/// <summary>A normal-map property is recognised by its Unity reference (_NormalMap, _BumpMap, ...).</summary>
	static bool IsNormalMap( GraphProperty property )
	{
		var reference = property?.Reference ?? string.Empty;
		return reference.Contains( "Normal", StringComparison.OrdinalIgnoreCase )
			|| reference.Contains( "Bump", StringComparison.OrdinalIgnoreCase );
	}

	static string Fmt( double value ) => value.ToString( "F6", CultureInfo.InvariantCulture );
}
