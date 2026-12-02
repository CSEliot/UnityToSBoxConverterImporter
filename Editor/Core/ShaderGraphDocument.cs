using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace ImportUnityPackage;

/// <summary>
/// Reads Unity Shader Graph files as a stream of concatenated top-level JSON objects. A real graph
/// is tens of thousands of lines and its nodes/slots reference each other by m_ObjectId, so the
/// whole file is never loaded as one JsonDocument.
/// </summary>
public sealed class ShaderGraphDocument
{
	readonly List<JsonElement> objects = new();
	readonly Dictionary<string, JsonElement> byObjectId = new( StringComparer.Ordinal );

	public IReadOnlyList<JsonElement> Objects => objects;
	public IReadOnlyDictionary<string, JsonElement> ByObjectId => byObjectId;
	public int Count => objects.Count;
	public JsonElement Graph => objects.FirstOrDefault( o => ShortType( o ) == "GraphData" );

	/// <summary>
	/// Unity's Render Face on the graph's target: 0 Front, 1 Back, 2 Both. This is a graph-level
	/// material render state that no material property can override, so a converted shader has to
	/// carry it or surfaces drawn from the other side (a sky dome seen from outside, a
	/// Generic_Standard mesh) disappear. Read from the target object, whatever pipeline target type.
	/// </summary>
	public int RenderFace
	{
		get
		{
			// The target can be its own top-level serialized object or nested in GraphData's
			// m_Targets array depending on the Unity version, so scan every object recursively.
			foreach ( var o in objects )
			{
				if ( TryFindNumber( o, "m_RenderFace", out var face ) ) return (int)face;
			}
			return 0;
		}
	}

	static bool TryFindNumber( JsonElement element, string name, out double value )
	{
		value = 0;
		if ( element.ValueKind == JsonValueKind.Object )
		{
			foreach ( var property in element.EnumerateObject() )
			{
				if ( property.NameEquals( name ) && property.Value.ValueKind == JsonValueKind.Number )
				{
					value = property.Value.GetDouble();
					return true;
				}
				if ( TryFindNumber( property.Value, name, out value ) ) return true;
			}
		}
		else if ( element.ValueKind == JsonValueKind.Array )
		{
			foreach ( var item in element.EnumerateArray() )
			{
				if ( TryFindNumber( item, name, out value ) ) return true;
			}
		}
		return false;
	}

	public static ShaderGraphDocument Parse( string text )
	{
		if ( text == null ) throw new ArgumentNullException( nameof( text ) );
		var bytes = Encoding.UTF8.GetByteCount( text );
		if ( bytes > ShaderGraphSettings.MaxGraphBytes )
			throw new InvalidDataException( $"Shader Graph exceeds the {ShaderGraphSettings.MaxGraphBytes / ( 1024 * 1024 )} MiB text limit." );

		var result = new ShaderGraphDocument();
		try
		{
			// Unity writes one JSON object per serialized node/slot. Slice the text at top-level
			// braces (string-aware); a truncated or trailing object is a hard parse error, never
			// a silently partial conversion.
			var unterminated = false;
			foreach ( var slice in TopLevelObjects( text, out unterminated ) )
			{
				using var parsed = JsonDocument.Parse( slice );
				var element = parsed.RootElement.Clone();
				result.objects.Add( element );
				var id = String( element, "m_ObjectId" );
				if ( id.Length > 0 ) result.byObjectId.Add( id, element );
			}
			if ( unterminated )
				throw new InvalidDataException( $"sg-parse-error: unterminated serialized object or trailing non-whitespace after {result.objects.Count} objects." );
		}
		catch ( JsonException ex )
		{
			throw new InvalidDataException( $"Shader Graph JSON is invalid after {result.objects.Count} objects: {ex.Message}" );
		}
		catch ( ArgumentException ex )
		{
			throw new InvalidDataException( $"Shader Graph has duplicate object ids after {result.objects.Count} objects: {ex.Message}" );
		}
		if ( result.objects.Count == 0 ) throw new InvalidDataException( "Shader Graph contains no serialized objects." );
		return result;
	}

	static List<string> TopLevelObjects( string text, out bool unterminated )
	{
		var slices = new List<string>();
		var depth = 0;
		var start = -1;
		var end = 0;
		var inString = false;
		var escaped = false;
		for ( var i = 0; i < text.Length; i++ )
		{
			var c = text[i];
			if ( inString )
			{
				if ( escaped ) escaped = false;
				else if ( c == '\\' ) escaped = true;
				else if ( c == '"' ) inString = false;
				continue;
			}
			if ( c == '"' ) inString = true;
			else if ( c == '{' )
			{
				if ( depth++ == 0 ) start = i;
			}
			else if ( c == '}' && depth > 0 && --depth == 0 && start >= 0 )
			{
				slices.Add( text.Substring( start, i - start + 1 ) );
				start = -1;
				end = i + 1;
			}
		}
		unterminated = depth != 0 || inString || start >= 0;
		if ( !unterminated )
			for ( var i = end; i < text.Length; i++ )
				if ( !char.IsWhiteSpace( text[i] ) )
				{
					unterminated = true;
					break;
				}
		return slices;
	}

	public bool TryGet( string id, out JsonElement value ) => byObjectId.TryGetValue( id ?? string.Empty, out value );

	public static string ShortType( JsonElement element )
	{
		var type = String( element, "m_Type" );
		var dot = type.LastIndexOf( '.' );
		return dot < 0 ? type : type[( dot + 1 )..];
	}

	public static JsonElement Child( JsonElement parent, string name ) =>
		parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty( name, out var value ) ? value : default;

	public static string String( JsonElement element, string name ) =>
		element.ValueKind == JsonValueKind.Object && element.TryGetProperty( name, out var value ) && value.ValueKind == JsonValueKind.String
			? value.GetString()
			: string.Empty;

	public static double Number( JsonElement element, string name )
	{
		if ( element.ValueKind != JsonValueKind.Object || !element.TryGetProperty( name, out var value ) ) return 0;
		return value.ValueKind == JsonValueKind.Number && double.TryParse( value.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) ? number : 0;
	}

	public static string Id( JsonElement reference ) => String( reference, "m_Id" );

	public static IEnumerable<JsonElement> Refs( JsonElement parent, string name )
	{
		if ( parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty( name, out var array ) || array.ValueKind != JsonValueKind.Array ) yield break;
		foreach ( var item in array.EnumerateArray() ) yield return item;
	}
}
