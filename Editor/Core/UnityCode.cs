// Copyright (c) KiteLion Games, LLC. All rights reserved.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ImportUnityPackage;

/// <summary>What a Unity script is, for the purposes of importing it.</summary>
public enum UnityCodeRole
{
	/// <summary>A MonoBehaviour (or plain class) that a prefab or scene attaches and s&amp;box can carry.</summary>
	Runtime,
	/// <summary>An editor-only script (an Editor folder, an editor base type, or a [CustomEditor]).</summary>
	EditorOnly,
	/// <summary>A runtime script with no hand-authored port (for example a ScriptableObject or terrain tooling).</summary>
	NotConvertible,
	/// <summary>A path under an excluded folder: not part of an import at all.</summary>
	Excluded,
	/// <summary>A script GUID a prefab or scene attaches but the archive does not contain.</summary>
	External,
}

/// <summary>One serialized member the parser saw, kept for the manifest and report only.</summary>
public sealed record UnityCodeField( string Name, string Type, bool Serialized, string Initializer );

/// <summary>
/// A Unity .cs asset read from its own declaration. The class name is ALWAYS parsed from the
/// declaration, never taken from the file name: <c>HeightMapAssigner.cs</c> declares
/// <c>HeightmapAssigner</c>, and a port keyed by the file stem would silently never match.
/// </summary>
public sealed record UnityCode(
	string Guid,
	string Path,
	string Namespace,
	string ClassName,
	string[] BaseTypes,
	bool IsCustomEditor,
	bool IsExecuteAlways,
	UnityCodeRole Role,
	string Reason,
	IReadOnlyList<UnityCodeField> Fields )
{
	/// <summary>The namespace-qualified type name, which is what a generated component serializes as __type.</summary>
	public string FullName => string.IsNullOrEmpty( Namespace ) ? ClassName : Namespace + "." + ClassName;

	/// <summary>Base types that only exist in UnityEditor, so a script deriving from one is editor-only.</summary>
	static readonly string[] EditorBaseTypes = { "Editor", "EditorWindow", "ShaderGUI", "ScriptableWizard", "PropertyDrawer", "AssetPostprocessor" };

	const long MaxCodeBytes = 1024 * 1024;

	/// <summary>Read one .cs asset and classify it. Never throws for unreadable source; it reports instead.</summary>
	public static UnityCode Read( UnityAsset asset, IReadOnlyCollection<string> excludedFolders )
	{
		var text = string.Empty;
		var reason = "";
		try { text = UnityImport.ReadText( asset.Source, MaxCodeBytes ); }
		catch ( Exception ex ) when ( ex is System.IO.IOException or InvalidDataException or UnauthorizedAccessException ) { reason = ex.Message; }

		var code = StripComments( text );
		var ns = Regex.Match( code, @"(?m)^\s*namespace\s+([A-Za-z_][\w.]*)" ).Groups[1].Value;
		var declaration = Regex.Match( code, @"\b(?:class|record|struct)\s+([A-Za-z_]\w*)" );
		var className = declaration.Groups[1].Value;
		var bases = BaseTypesOf( code, className );
		var customEditor = Regex.IsMatch( code, @"\[\s*CustomEditor\s*\(" );
		var executeAlways = Regex.IsMatch( code, @"\[\s*Execute(?:Always|InEditMode)\s*\]" );
		var fields = ReadFields( code, declaration );

		var excluded = excludedFolders?.Any( f => IsUnder( asset.Path, f ) ) == true;
		UnityCodeRole role;
		if ( excluded ) role = UnityCodeRole.Excluded;
		else if ( IsEditorPath( asset.Path ) || customEditor || bases.Any( b => EditorBaseTypes.Contains( b, StringComparer.Ordinal ) ) )
			role = UnityCodeRole.EditorOnly;
		else if ( bases.Contains( "ScriptableObject", StringComparer.Ordinal ) )
		{
			role = UnityCodeRole.NotConvertible;
			reason = "a ScriptableObject is data, not a component s&box can attach to a GameObject";
		}
		else role = UnityCodeRole.Runtime;

		if ( !string.IsNullOrEmpty( reason ) && role == UnityCodeRole.Runtime ) role = UnityCodeRole.NotConvertible;
		if ( className.Length == 0 && string.IsNullOrEmpty( reason ) ) reason = "the declaration could not be parsed";
		if ( className.Length == 0 && role == UnityCodeRole.Runtime )
		{
			role = UnityCodeRole.NotConvertible;
			if ( string.IsNullOrEmpty( reason ) ) reason = "the declaration could not be parsed";
		}
		return new UnityCode( asset.Guid, asset.Path, ns, className, bases, customEditor, executeAlways, role, reason, fields );
	}

	/// <summary>A Unity edit-mode folder segment, which makes every script below it editor-only.</summary>
	static bool IsEditorPath( string path ) => path.Split( '/' ).Skip( 1 )
		.Any( segment => segment.Equals( "Editor", StringComparison.OrdinalIgnoreCase ) );

	static bool IsUnder( string path, string folder )
	{
		var normalized = path.Replace( '\\', '/' );
		var prefix = folder.Replace( '\\', '/' ).TrimEnd( '/' ) + "/";
		return normalized.StartsWith( prefix, StringComparison.OrdinalIgnoreCase );
	}

	/// <summary>Remove comments so a commented-out class or attribute cannot decide a classification.</summary>
	internal static string StripComments( string text )
	{
		if ( string.IsNullOrEmpty( text ) ) return string.Empty;
		var withoutBlock = Regex.Replace( text, @"/\*.*?\*/", "", RegexOptions.Singleline );
		return Regex.Replace( withoutBlock, @"//[^\r\n]*", "" );
	}

	static string[] BaseTypesOf( string code, string className )
	{
		if ( className.Length == 0 ) return Array.Empty<string>();
		var match = Regex.Match( code, @"\bclass\s+" + Regex.Escape( className ) + @"\s*(?:<[^>]*>)?\s*:\s*([^{]+)" );
		if ( !match.Success ) return Array.Empty<string>();
		return match.Groups[1].Value.Split( ',' )
			.Select( part => Regex.Replace( part.Trim(), @"<.*$", "" ).Trim() )
			.Select( part => part[(part.LastIndexOf( '.' ) + 1)..] )
			.Where( part => part.Length > 0 )
			.ToArray();
	}

	/// <summary>Public and [SerializeField] members, in declaration order. Evidence for the manifest, never a translator.</summary>
	static IReadOnlyList<UnityCodeField> ReadFields( string code, Match declaration )
	{
		if ( !declaration.Success ) return Array.Empty<UnityCodeField>();
		var body = code[(declaration.Index + declaration.Length)..];
		var fields = new List<UnityCodeField>();
		var serialized = false;
		foreach ( var raw in body.Split( '\n' ) )
		{
			var line = raw.Trim();
			if ( line.StartsWith( "[", StringComparison.Ordinal ) )
			{
				if ( Regex.IsMatch( line, @"^\[\s*(?:SerializeField|SerializeReference|Range|Tooltip|Header|Space)" ) ) serialized |= line.Contains( "SerializeField" );
				continue;
			}
			var match = Regex.Match( line, @"^(?<mods>(?:(?:public|protected|internal|private|static|readonly|const|volatile)\s+)*)
				(?<type>[A-Za-z_][\w.<>\[\],\.\?]*)\s+(?<name>[A-Za-z_]\w*)\s*(?:=\s*(?<init>[^;]+))?;", RegexOptions.IgnorePatternWhitespace );
			if ( !match.Success ) continue;
			var mods = match.Groups["mods"].Value;
			if ( !mods.Contains( "public" ) && !serialized ) { serialized = false; continue; }
			var name = match.Groups["name"].Value;
			if ( name is "return" or "new" ) continue;
			fields.Add( new( name, match.Groups["type"].Value, mods.Contains( "public" ) || serialized, match.Groups["init"].Value.Trim() ) );
			serialized = false;
		}
		return fields;
	}

	/// <summary>The role as the report and manifest spell it.</summary>
	public static string Label( UnityCodeRole role ) => role switch
	{
		UnityCodeRole.Runtime => "Runtime",
		UnityCodeRole.EditorOnly => "EditorOnly",
		UnityCodeRole.NotConvertible => "NotConvertible",
		UnityCodeRole.Excluded => "Excluded",
		_ => "External",
	};

	public override string ToString() => $"{ClassName} ({Label( Role )})";
}

/// <summary>Counts m_Script blocks in prefab and scene text, so the report can name every attach site.</summary>
public static class UnityScriptCensus
{
	static readonly Regex ScriptBlock = new( @"m_Script:\s*\{\s*fileID:\s*-?[0-9]+,\s*guid:\s*(?<guid>[0-9a-fA-F]{32})", RegexOptions.Compiled );

	/// <summary>GUID (lowercase) to the number of MonoBehaviour blocks that name it.</summary>
	public static Dictionary<string, int> Count( IEnumerable<UnityAsset> files, Func<UnityAsset, string> read )
	{
		var counts = new Dictionary<string, int>( StringComparer.OrdinalIgnoreCase );
		foreach ( var asset in files )
		{
			string text;
			try { text = read( asset ); }
			catch ( Exception ex ) when ( ex is System.IO.IOException or InvalidDataException or UnauthorizedAccessException ) { continue; }
			foreach ( Match match in ScriptBlock.Matches( text ) )
			{
				var guid = match.Groups["guid"].Value.ToLowerInvariant();
				counts[guid] = counts.GetValueOrDefault( guid ) + 1;
			}
		}
		return counts;
	}

	/// <summary>Formats a count per GUID the way the report's grouped lines read.</summary>
	public static string Describe( IEnumerable<KeyValuePair<string, int>> counts ) => string.Join( ", ",
		counts.OrderByDescending( c => c.Value ).ThenBy( c => c.Key, StringComparer.Ordinal )
			.Select( c => $"{c.Key} x{c.Value.ToString( CultureInfo.InvariantCulture )}" ) );
}
