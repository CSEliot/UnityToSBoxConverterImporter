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
			var textureName = "Texture" + Pascal( property.Reference );
			var create = $"CreateInputTexture2D( {textureName}, Srgb, 8, \"\", \"_color\", \"{group}\", Default3( 1.0, 1.0, 1.0 ) );";
			var declaration = $"Texture2D {name} < Channel( RGB, Box( {textureName} ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;";
			return new( name, type, uiType, group, Array.Empty<double>(), true, SamplerName, create + "\n\t" + declaration );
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

	static string Fmt( double value ) => value.ToString( "F6", CultureInfo.InvariantCulture );
}
