using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

namespace ImportUnityPackage;

public record ImportOptions( bool Materials, bool Models, bool Vmat, bool Vmdl )
{
	public bool Automatic { get; init; }
	/// <summary>Convert Unity scenes (.unity) to s&amp;box scenes after their prefabs, models and materials.</summary>
	public bool Scenes { get; init; }
	/// <summary>Port the runtime scripts a prefab or scene attaches, when a hand-authored template covers them.</summary>
	public bool Code { get; init; }
	/// <summary>Source folders whose scripts are never part of an import (Unity's default tutorial assets).</summary>
	public string[] CodeExcludedFolders { get; init; } = { "Assets/TutorialInfo/" };
	// TMAT is terrain-only output (see ImportPlan): the Auto options never request it for other materials,
	// so a bare import cannot write a .tmat beside every .vmat.
	public static ImportOptions Auto( bool scenes = false, bool code = false ) => new( true, true, true, true ) { Automatic = true, Scenes = scenes, Code = code };
}
public record ImportIssue( string Asset, string Code, string Message )
{
	// Compatibility fallbacks are warnings; failing to produce a selected resource is an error.
	public string Severity => Code == "conversion-skipped" ? "Error" : "Warning";
}
public record ImportResult( string Directory, int AssetCount, int ConvertedCount, string[] Files, string[] Warnings )
{
	public ImportIssue[] Unresolved { get; init; } = Array.Empty<ImportIssue>();
	public string ReportJson { get; init; }
	public void ExportReport( string path ) => File.WriteAllText( path, ReportJson );
	public string[] ChangedFiles { get; init; } = Array.Empty<string>();
	public string[] Information { get; init; } = Array.Empty<string>();
	/// <summary>Absolute staged paths (.iup) of generated code files, which land under the project's Code/ root.</summary>
	public string[] CodeFiles { get; init; } = Array.Empty<string>();
	/// <summary>Absolute destination files a later commit must delete (manifest orphans with an unchanged hash).</summary>
	public string[] CodeDeletes { get; init; } = Array.Empty<string>();
}
/// <summary>A staged PNG that needs in-place POT resizing; Path names the staged .iup file.</summary>
public sealed record NpotTextureRequest( string Path, int Width, int Height );
public record TextureChannelRequest( string Source, string Destination, int Channel, double Scale, bool Invert );
public delegate void ExtractTextureChannels( IReadOnlyList<TextureChannelRequest> requests, CancellationToken cancel );
public delegate byte[] ExtractTextureChannel( string source, int channel, double scale, bool invert, CancellationToken cancel );

public static class UnityImport
{
	public static bool NeedsTextureResource( string path ) => Path.GetExtension( path ).ToLowerInvariant() is ".exr" or ".psd" or ".tif" or ".tiff";

	/// <summary>
	/// Expands the TGA variant s&amp;box's texture compiler cannot read at all: a run-length encoded
	/// (image type 10) image. The managed loader in engine/Sandbox.Engine/Resources/Textures/Bitmap/
	/// Bitmap.Loading.Tga.cs accepts type-10 packets, but the content compiler's loader does not, so
	/// <c>lod_cards/treemeadow_02.tga</c> describe-fails every .vmat that names it. The packets are
	/// expanded to an uncompressed type-2 image at the SAME path, at 32 bits per pixel, keeping every
	/// channel including alpha, so no .vmat, .vtex or reference changes. Anything this cannot decode
	/// exactly (paletted, truncated, oversized, a non-TGA) is left verbatim and named in <paramref name="reason"/>.
	/// </summary>
	internal static byte[] NormalizeRleTga( byte[] data, out string reason )
	{
		reason = "";
		const int headerLength = 18;
		const int footerLength = 26;
		const int maxSize = 8192;
		if ( data is null || data.Length < headerLength ) return null;
		int idLength = data[0];
		int colorMapType = data[1];
		int imageType = data[2];
		int colorMapLength = data[3] | ( data[4] << 8 );
		int width = data[12] | ( data[13] << 8 );
		int height = data[14] | ( data[15] << 8 );
		int pixelSize = data[16];
		int descriptor = data[17];
		if ( imageType != 10 ) return null;
		if ( colorMapType != 0 || colorMapLength != 0 ) { reason = "color-mapped RLE type-10 TGA"; return null; }
		if ( width <= 0 || height <= 0 ) return null;
		if ( width > maxSize || height > maxSize || (long)width * height > (long)maxSize * maxSize ) { reason = "RLE type-10 TGA over the 8192x8192 limit"; return null; }
		if ( pixelSize is not ( 16 or 24 or 32 ) ) { reason = $"RLE type-10 TGA at {pixelSize} bits per pixel"; return null; }

		int pixelBytes = pixelSize >> 3;
		int pixels = width * height;
		int source = headerLength + idLength;
		// A type-10 stream is a sequence of packet headers: the high bit selects a run of one pixel
		// value (count = low 7 bits + 1), clear selects that many literal pixels. Both are decoded
		// into one raw BGRA buffer so the output is byte-for-byte the decoded image.
		var raw = new byte[(long)pixels * pixelBytes];
		int written = 0;
		byte[] run = new byte[pixelBytes];
		while ( written < raw.Length )
		{
			if ( source >= data.Length ) { reason = "truncated RLE type-10 TGA packet stream"; return null; }
			int packet = data[source++];
			int count = ( packet & 0x7f ) + 1;
			if ( ( written / pixelBytes ) + count > pixels ) { reason = "RLE type-10 TGA packet overruns the image"; return null; }
			if ( ( packet & 0x80 ) != 0 )
			{
				if ( source + pixelBytes > data.Length ) { reason = "truncated RLE type-10 TGA run"; return null; }
				Array.Copy( data, source, run, 0, pixelBytes );
				source += pixelBytes;
				for ( int i = 0; i < count; i++ ) { Array.Copy( run, 0, raw, written, pixelBytes ); written += pixelBytes; }
			}
			else
			{
				int span = count * pixelBytes;
				if ( source + span > data.Length ) { reason = "truncated RLE type-10 TGA literal"; return null; }
				Array.Copy( data, source, raw, written, span );
				source += span;
				written += span;
			}
		}

		bool hasFooter = source + footerLength <= data.Length && HasTgaFooter( data, data.Length - footerLength );
		var result = new byte[headerLength + idLength + (long)pixels * 4 + ( hasFooter ? footerLength : 0 )];
		result[0] = data[0];   // keep the image ID field, if any
		result[1] = 0;         // no color map after the rewrite
		result[2] = 2;         // uncompressed truecolor
		result[8] = data[8];   // origin X
		result[9] = data[9];
		result[12] = data[12]; // width
		result[13] = data[13];
		result[14] = data[14]; // height
		result[15] = data[15];
		result[16] = 32;
		// Keep the vertical-origin bit and declare 8 attribute bits, the same descriptor rule the 16-bpp
		// rewrite uses, so an authored top-left origin stays top-left.
		result[17] = (byte)( ( descriptor & 0x30 ) | 0x08 );
		if ( idLength > 0 ) Array.Copy( data, headerLength, result, headerLength, idLength );

		int target = headerLength + idLength;
		for ( int i = 0, from = 0; i < pixels; i++, from += pixelBytes, target += 4 )
		{
			if ( pixelBytes == 4 )
			{
				// BGRA in, BGRA out: every channel, alpha included, is carried unchanged.
				result[target] = raw[from];
				result[target + 1] = raw[from + 1];
				result[target + 2] = raw[from + 2];
				result[target + 3] = raw[from + 3];
			}
			else if ( pixelBytes == 3 )
			{
				// A 24-bit source has no alpha channel; the expansion declares it fully opaque.
				result[target] = raw[from];
				result[target + 1] = raw[from + 1];
				result[target + 2] = raw[from + 2];
				result[target + 3] = 255;
			}
			else
			{
				// 5:5:5:1, little-endian ARRRRRGGGGGBBBBB. Bit 15 CLEAR is OPAQUE (Pillow's BGRA;15Z
				// rawmode), so the expansion is inverted exactly like UnityTgaRewrite's.
				int value = raw[from] | ( raw[from + 1] << 8 );
				result[target] = FiveBit( value & 0x1f );
				result[target + 1] = FiveBit( ( value >> 5 ) & 0x1f );
				result[target + 2] = FiveBit( ( value >> 10 ) & 0x1f );
				result[target + 3] = ( value & 0x8000 ) != 0 ? (byte)0 : (byte)255;
			}
		}

		if ( hasFooter )
		{
			// The extension and developer offsets stay zero: those blocks were not copied, and a stale
			// offset would point past the rewritten payload.
			int footer = result.Length - footerLength;
			for ( int i = 0; i < "TRUEVISION-XFILE.".Length; i++ ) result[footer + 8 + i] = (byte)"TRUEVISION-XFILE."[i];
			result[result.Length - 1] = 0;
		}
		return result;
	}

	static bool HasTgaFooter( byte[] data, int offset )
	{
		if ( offset < 0 || offset + 8 + "TRUEVISION-XFILE.".Length > data.Length ) return false;
		for ( int i = 0; i < "TRUEVISION-XFILE.".Length; i++ )
			if ( data[offset + 8 + i] != (byte)"TRUEVISION-XFILE."[i] ) return false;
		return true;
	}

	static byte FiveBit( int fiveBits ) => (byte)( ( fiveBits << 3 ) | ( fiveBits >> 2 ) );

	/// <summary>
	/// Reads the PNG signature and IHDR width/height as big-endian integers. Returns null for any
	/// file that is not a complete PNG header, so unrecognized inputs are left byte-identical.
	/// </summary>
	internal static (int Width, int Height)? PngDimensions( string path )
	{
		try
		{
			using var input = File.OpenRead( path );
			var header = new byte[24];
			var read = 0;
			while ( read < header.Length )
			{
				var count = input.Read( header, read, header.Length - read );
				if ( count == 0 ) return null;
				read += count;
			}
			if ( header[0] != 0x89 || header[1] != 'P' || header[2] != 'N' || header[3] != 'G' ||
				 header[4] != 0x0D || header[5] != 0x0A || header[6] != 0x1A || header[7] != 0x0A ||
				 header[8] != 0 || header[9] != 0 || header[10] != 0 || header[11] != 13 ||
				 header[12] != 'I' || header[13] != 'H' || header[14] != 'D' || header[15] != 'R' ) return null;
			static uint Be32( byte[] bytes, int offset ) => (uint)(bytes[offset] << 24 | bytes[offset + 1] << 16 | bytes[offset + 2] << 8 | bytes[offset + 3]);
			var width = Be32( header, 16 );
			var height = Be32( header, 20 );
			if ( width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue ) return null;
			return ((int)width, (int)height);
		}
		catch ( IOException ) { return null; }
		catch ( UnauthorizedAccessException ) { return null; }
	}

	static bool IsPowerOfTwo( int value ) => value > 0 && (value & (value - 1)) == 0;

	static int NextPowerOfTwo( int value )
	{
		var result = 1;
		while ( result < value ) result <<= 1;
		return result;
	}

	public static bool IsEnabled( UnityAsset asset, ImportOptions options ) => asset.Kind switch
	{
		UnityAssetKind.Material or UnityAssetKind.Texture => options.Materials,
		UnityAssetKind.Model or UnityAssetKind.ModelSupport or UnityAssetKind.Prefab => options.Models,
		UnityAssetKind.Scene or UnityAssetKind.Terrain => options.Models && options.Scenes,
		UnityAssetKind.Code or UnityAssetKind.CodeSupport => options.Code,
		_ => false
	};

	public static HashSet<UnityAsset> Selection( UnityArchive archive, ImportOptions options ) =>
		ImportCatalog.Read( archive ).CreatePlan( options ).Assets.Select( a => a.Asset ).ToHashSet();

	internal static string ReadText( string path, long limit = 16 * 1024 * 1024 )
	{
		if ( new FileInfo( path ).Length > limit ) throw new InvalidDataException( $"{(limit > 16 * 1024 * 1024 ? "Scene" : "Material or metadata")} exceeds the {limit / (1024 * 1024)} MiB text limit." );
		return File.ReadAllText( path );
	}

	/// <summary>
	/// Generated resource names are lowercase, like the names s&box tooling writes, so a reimport
	/// cannot produce two spellings of the same asset. The directory keeps the Unity folder's own
	/// case so a generated file lands beside its sources on case-sensitive file systems.
	/// </summary>
	internal static string GeneratedPath( string path )
	{
		var separator = path.LastIndexOf( '/' );
		return separator < 0 ? path.ToLowerInvariant() : path[..(separator + 1)] + path[(separator + 1)..].ToLowerInvariant();
	}

	/// <summary>
	/// s&box resolves asset references case-insensitively and its tools write them lowercase,
	/// so every path embedded inside a generated document is lowercase.
	/// </summary>
	internal static string DocumentPath( string path ) => path.ToLowerInvariant();

	/// <summary>
	/// Names each converted material after its albedo texture, which is how s&box's own
	/// "Create Material" names one, and keeps materials sharing a texture from colliding.
	/// Falls back to the Unity material's own name when there is no unambiguous albedo.
	/// </summary>
	static Dictionary<string, string> MaterialOutputPaths( ImportPlan plan, Dictionary<string, UnityAsset> textures )
	{
		var result = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		var taken = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var materials = plan.Assets.Where( a => a.Vmat || a.Tmat ).Select( a => a.Asset )
			.OrderBy( a => a.Path, StringComparer.OrdinalIgnoreCase ).ToArray();
		foreach ( var material in materials ) taken.Add( GeneratedPath( Path.ChangeExtension( material.Path, null ) ) );
		foreach ( var material in materials )
		{
			var fallback = GeneratedPath( Path.ChangeExtension( material.Path, null ) );
			result[material.Guid] = fallback;
			string albedo = null;
			try
			{
				var parsed = UnityMaterial.Parse( ReadText( material.Source ) );
				if ( parsed.ColorTextureGuid is string guid && textures.TryGetValue( guid, out var texture ) )
					albedo = Path.GetFileNameWithoutExtension( texture.Path );
			}
			catch ( InvalidDataException ) { continue; }
			if ( albedo == null ) continue;
			var directory = Path.GetDirectoryName( material.Path )?.Replace( '\\', '/' );
			var candidate = GeneratedPath( string.IsNullOrEmpty( directory ) ? albedo : directory + "/" + albedo );
			// Several Unity materials can share one albedo; only the first may claim the texture's name,
			// and a material whose albedo matches its own name must keep itself in `taken`.
			if ( candidate == fallback || !taken.Add( candidate ) ) continue;
			result[material.Guid] = candidate;
			taken.Remove( fallback );
		}
		return result;
	}

	public static ImportResult Run( UnityArchive archive, string assetsDirectory, ImportOptions options,
		IProgress<ImportProgress> progress, CancellationToken cancel, ExtractTextureChannel extractChannel = null, ExtractTextureChannels extractChannels = null,
		Action<IReadOnlyList<NpotTextureRequest>, CancellationToken> resizeNpot = null )
		=> Run( ImportCatalog.Read( archive, cancel ).CreatePlan( options ), assetsDirectory, progress, cancel, extractChannel, extractChannels, resizeNpot );

	public static ImportResult Run( ImportPlan plan, string assetsDirectory,
		IProgress<ImportProgress> progress, CancellationToken cancel, ExtractTextureChannel extractChannel = null, ExtractTextureChannels extractChannels = null,
		Action<IReadOnlyList<NpotTextureRequest>, CancellationToken> resizeNpot = null )
	{
		using var merge = ImportMergePlan.Create( plan, assetsDirectory, cancel );
		merge.Prepare( progress, cancel, extractChannel, extractChannels, resizeNpot );
		var result = merge.Commit( progress, cancel );
		merge.Dispose();
		return result with { Warnings = result.Warnings.Concat( merge.CleanupWarnings ).Distinct().ToArray() };
	}

	/// <summary>Directory tail below the first segment (textures/, materials/) of a generated relative path.</summary>
	static string OutputSubfolder( string path )
	{
		var dir = Path.GetDirectoryName( path )?.Replace( '\\', '/' ) ?? "";
		var slash = dir.IndexOf( '/' );
		return slash < 0 ? "" : dir.Substring( slash + 1 );
	}

	/// <summary>IDE / OS metadata folders a package can carry; none of them is a Unity asset.</summary>
	static readonly Regex NonAssetFolder = new( @"[/\\]\.(idea|vs|vscode|git)[/\\]|[/\\]__MACOSX[/\\]", RegexOptions.IgnoreCase );

	/// <summary>What the report does with a warning category it recognises.</summary>
	enum WarningDisposition
	{
		/// <summary>An expected source limit or a success notice: keep the text, report it as Information.</summary>
		Demote,
		/// <summary>Not actionable for anyone reading the report: drop it, and count it in one Information line.</summary>
		Ignore,
		/// <summary>
		/// A confirmed defect this policy does not own: the Warning line stays exactly as emitted, and the
		/// category is counted once so it reads as a known class instead of an unnamed leftover.
		/// </summary>
		Keep,
		/// <summary>
		/// One cause reported once per object: the lines are dropped as Warnings and replaced by ONE
		/// Information line with the count, up to three samples and the reason. Only for a category whose
		/// members share a single cause, so N copies add no information a reader could act on separately.
		/// </summary>
		Collapse,
	}

	/// <summary>One documented disposition: the category, its matcher, what happens and why.</summary>
	sealed record WarningRule( string Category, Func<string, bool> Match, WarningDisposition Disposition, string Reason );

	/// <summary>
	/// The importer report's warning policy, in match order (Director, 2026-12-01: "Warnings should be
	/// addressed or we decide they're useless warnings and we build in ignores for them"). A warning no
	/// rule matches stays a Warning: an unexplained warning is a defect to fix, never a category to hide.
	/// Every rule's reason is printed with its count, so the report states why a line is no longer a
	/// warning and nothing is dropped without a trace. Add a rule only for a category that has been
	/// censused; never widen one to make a count fall.
	/// </summary>
	static readonly WarningRule[] WarningsPolicy =
	{
		new( "ide-metadata", s => s.EndsWith( ": no .meta sidecar.", StringComparison.Ordinal ) && NonAssetFolder.IsMatch( s ),
			WarningDisposition.Ignore,
			"IDE and OS metadata folders are not Unity assets, so no .meta sidecar is expected for their files" ),
		new( "terrain-layer-notice", s => s.Contains( "Terrain layer converted; review world tiling", StringComparison.Ordinal ),
			WarningDisposition.Demote,
			"the layer did convert; the line is a review hint for the terrain material editor, not a defect" ),
		new( "texture-tiling-offset", s => s.Contains( "Texture tiling/offset differs from the albedo slot '", StringComparison.Ordinal ),
			WarningDisposition.Collapse,
			"a .vmat has one g_vTexCoordScale/Offset pair, so a bound slot whose Unity scale/offset differs from the albedo slot's keeps the albedo transform; the loss is real but has exactly one cause per material, so the per-material copies collapse into one line naming three of them (Director, 2026-12-02: mute the class, keep the trace)" ),
		new( "bone-plain-objects", s => s.Contains( "bone object(s) with other components or children were kept as plain objects", StringComparison.Ordinal ),
			WarningDisposition.Demote,
			"s&box bone parenting cannot adopt a bone that owns components or children; the objects are kept in place, so nothing leaves the hierarchy" ),
		new( "meshcollider-skipped", s => s.Contains( "MeshCollider without a converted mesh on the same object was skipped.", StringComparison.Ordinal ),
			WarningDisposition.Collapse,
			"the collider's m_Mesh names a separate collision-only FBX that the import writes no model for (CollisionOnly, no VMDL, and its hull is recorded only for wrapper prefabs), so the generated model carries no hull for it: collision for that object is genuinely lost. One cause repeated per object, so the per-object copies collapse into one line" ),
		// Measured census of the six remaining Warnings in the shaders-ON SyntyForest import: the scene places
		// SM_Env_Tree_Fruit_03 once, and its six LOD renderers (Leaves/Trunk LOD0..2) are dropped because the
		// mesh id has no name in the FBX .meta (internalIDToNameTable is empty) and the generated model was
		// rewritten onto the LOD-card meshes, so Context.ModelFor has no entry. The owner of the scene/model
		// export fixes it; this policy only names and counts it, so the six stay visible as Warnings and a
		// seventh, different warning cannot hide behind them.
		new( "renderer-skipped-no-model", s => s.Contains( "no generated model for mesh '", StringComparison.Ordinal )
				&& s.EndsWith( "; renderer skipped.", StringComparison.Ordinal ),
			WarningDisposition.Keep,
			"a renderer whose mesh id resolves to no name in the source FBX is dropped by the scene/model export, so it is a real content gap and stays a Warning; it is counted here only to keep the class visible and is not suppressed" ),
	};

	/// <summary>
	/// A report code whose warning copy must stay visible even though the issue is also in Unresolved.
	/// The water hand-port skip deliberately reuses sg-conversion-skipped, and the Director must be able
	/// to see that every material of that graph kept its hand-written route without cross-reading
	/// Unresolved. It is a Warning-severity line by design: never collapse or demote it.
	/// </summary>
	static bool KeepsWarningCopy( string code ) => code == "sg-conversion-skipped";

	/// <summary>
	/// Applies <see cref="WarningsPolicy"/> to the collected warnings and records every move it makes.
	/// A warning that restates an Unresolved entry is collapsed INTO that entry, because the report
	/// already carries the issue once and a person fixes it from the Unresolved list. Returns the
	/// warnings the report keeps; the caller writes both the report JSON and the result from it.
	/// </summary>
	static string[] ApplyWarningsPolicy( List<string> warnings, ImportIssue[] issues, List<string> information )
	{
		// Exact strings only: Issue() and the plan-issue echo both write "{Asset}: {Message}", so an
		// unresolved entry and its warning copy are byte-identical. A prefix test could swallow a
		// different warning that merely shares the opening words.
		var echo = new HashSet<string>( issues.Where( i => !KeepsWarningCopy( i.Code ) )
			.Select( i => $"{i.Asset}: {i.Message}" ), StringComparer.Ordinal );
		var kept = new List<string>();
		var collapsed = 0;
		var counts = new Dictionary<string, int>( StringComparer.Ordinal );
		// Up to three sample lines per collapsed category: enough to find the objects, few enough that
		// the single Information line stays one line.
		var samples = new Dictionary<string, List<string>>( StringComparer.Ordinal );
		var matched = new List<string>();
		foreach ( var warning in warnings.Distinct() )
		{
			if ( echo.Contains( warning ) ) { collapsed++; continue; }
			if ( WarningsPolicy.FirstOrDefault( r => r.Match( warning ) ) is not WarningRule rule ) { kept.Add( warning ); continue; }
			if ( !counts.ContainsKey( rule.Category ) ) matched.Add( rule.Category );
			counts[rule.Category] = counts.GetValueOrDefault( rule.Category ) + 1;
			// A collapsed line is not emitted here: the category is reported once below, so a cause
			// behind N objects costs one line instead of N.
			if ( rule.Disposition == WarningDisposition.Collapse )
			{
				if ( !samples.TryGetValue( rule.Category, out var list ) ) samples[rule.Category] = list = new();
				if ( list.Count < 3 ) list.Add( WarningHead( warning ) );
				continue;
			}
			// Demoted lines keep their exact text, so a reader can still find and act on each asset.
			if ( rule.Disposition == WarningDisposition.Demote ) information.Add( warning );
			// A kept defect stays a Warning; its rule exists so the census names the class instead of leaving
			// it among the unmatched lines, where a genuinely new warning would look identical.
			if ( rule.Disposition == WarningDisposition.Keep ) kept.Add( warning );
		}
		if ( collapsed > 0 )
			information.Add( $"Warnings policy: {collapsed} warning(s) restated an Unresolved entry word for word and were collapsed into it; Unresolved is the actionable copy. "
				+ $"{issues.Count( i => KeepsWarningCopy( i.Code ) )} issue(s) keep their own Warning line because that code reports skipped content." );
		foreach ( var category in matched )
		{
			var rule = WarningsPolicy.First( r => r.Category == category );
			var outcome = rule.Disposition switch
			{
				WarningDisposition.Demote => "reclassified as Information, text unchanged",
				WarningDisposition.Keep => "kept as Warning(s): a confirmed defect, counted here so it cannot be mistaken for a new category",
				WarningDisposition.Collapse => "collapsed into this one line: they share one cause, so the per-object copies add nothing",
				_ => "ignored, not a defect",
			};
			// Collapsed categories name where to look; the count is the whole set, the samples are three.
			var named = rule.Disposition == WarningDisposition.Collapse && samples.TryGetValue( category, out var list ) && list.Count > 0
				? $" Samples: {string.Join( "; ", list )}."
				: "";
			information.Add( $"Warnings policy: {counts[category]} {category} warning(s) {outcome} ({rule.Reason}).{named}" );
		}
		return kept.ToArray();
	}

	/// <summary>"Assets/.../thing.prefab: message" -> "Assets/.../thing.prefab", for a sample name.</summary>
	static string WarningHead( string warning )
	{
		var colon = warning.IndexOf( ": ", StringComparison.Ordinal );
		return colon > 0 ? warning[..colon] : warning;
	}

	internal static ImportResult PrepareFiles( ImportPlan plan, string stageDirectory, string destination, string codeDestination,
		IProgress<ImportProgress> progress, CancellationToken cancel, ExtractTextureChannel extractChannel, ExtractTextureChannels extractChannels = null,
		Action<IReadOnlyList<NpotTextureRequest>, CancellationToken> resizeNpot = null )
	{
		cancel.ThrowIfCancellationRequested();
		var archive = plan.Archive;
		var options = plan.Options;
		var selected = plan.Assets.Select( a => a.Asset ).ToArray();
		if ( selected.Length == 0 ) throw new InvalidOperationException( "Select at least one supported asset." );
		var stage = Path.GetFullPath( stageDirectory );
		CheckDirectory( stage );
		const string prefix = "Imported/";
		var warnings = new List<string>( archive.Warnings );
		var information = new List<string>();
		var unresolved = new List<ImportIssue>( plan.Issues );
		// URP/Lit emission that the source cannot actually light is collected per asset path and
		// flushed as ONE grouped line after the conversion loop, never as per-material spam.
		var emissionReported = new List<(string Path, string Color)>();
		warnings.AddRange( plan.Issues.Select( i => $"{i.Asset}: {i.Message}" ) );
		void Issue( string asset, string code, string message )
		{
			unresolved.Add( new( asset, code, message ) );
			warnings.Add( $"{asset}: {message}" );
		}
		var files = new List<string>();
		var outputs = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var textures = selected.Where( a => a.Kind == UnityAssetKind.Texture ).ToDictionary( a => a.Guid, a => DocumentPath( prefix + a.Path ), StringComparer.OrdinalIgnoreCase );
		var textureSources = selected.Where( a => a.Kind == UnityAssetKind.Texture ).ToDictionary( a => a.Guid, StringComparer.OrdinalIgnoreCase );
		var generatedFiles = new GeneratedAssetFiles( plan, stage, destination );
		var documents = new List<(string File, string Text)>();
		// Several scenes can resolve the same HDRI sky profile; its generated sky .vmat goes out once.
		var skyMaterials = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var generatedChannels = new Dictionary<string, string>();
		var generatedChannelPaths = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		var channelRequests = new List<TextureChannelRequest>();
		var channelTimer = new System.Diagnostics.Stopwatch();
		var shaders = archive.Assets.Where( a => a.Path.EndsWith( ".shader", StringComparison.OrdinalIgnoreCase ) ).ToDictionary( a => a.Guid, StringComparer.OrdinalIgnoreCase );
		var shaderText = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		// A .unitypackage carries no ShaderLab source for pipeline shaders, and a Shader Graph has no
		// shader source at all. Resolve graph guids from their .shadergraph.meta sidecars: these
		// materials are reported, never translated. New paths go through DiskPath for case fidelity.
		var shaderGraphGuids = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		// Guid -> graph asset path: the census is grouped by graph asset, never by a material name.
		var shaderGraphAssetPaths = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var graph in archive.Assets.Where( a => a.Path.EndsWith( ".shadergraph", StringComparison.OrdinalIgnoreCase ) ) )
		{
			var meta = archive.SourceDirectory != null ? DiskPath( archive.SourceDirectory, "Assets/" + graph.Path + ".meta" ) : graph.Metadata;
			if ( meta == null || !File.Exists( meta ) ) continue;
			if ( Regex.IsMatch( ReadText( meta ), @"guid:\s*" + Regex.Escape( graph.Guid ) ) )
			{
				shaderGraphGuids.Add( graph.Guid );
				shaderGraphAssetPaths[graph.Guid] = graph.Path;
			}
		}
		var convertedMaterials = new Dictionary<string, UnityMaterial>( StringComparer.OrdinalIgnoreCase );
		// Task 48.1: every converted material plus its archive path, so the replacement library's
		// decisions can be reported once the whole import is known (grouped, not 217 lines).
		var detectedMaterials = new List<(string Path, UnityMaterial Material)>();
		// Task 46 (S4/v1.0): one conversion per graph guid, reused by every material that names it. The
		// cache stores null on failure so a broken graph is attempted once, never per material, and a
		// failed conversion leaves ConvertedGraph unset so the material keeps its hand-written route.
		var graphConversions = new Dictionary<string, ConvertedGraph>( StringComparer.OrdinalIgnoreCase );
		var graphFailures = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		var graphMaterialCounts = new Dictionary<string, int>( StringComparer.OrdinalIgnoreCase );
		var generatedShaderPaths = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		var generatedShaderNames = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var graphFailureReported = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		ShaderGraphSubgraphResolver graphSubgraphs = null;
		var graphSubgraphsOpened = false;
		string GraphAssetPath( string guid ) => shaderGraphAssetPaths.GetValueOrDefault( guid ) ?? "ShaderGraph";

		ConvertedGraph ConvertGraph( string guid, string graphPath )
		{
			if ( graphConversions.TryGetValue( guid, out var cached ) ) return cached;
			ConvertedGraph result = null;
			try
			{
				var graph = archive.Assets.FirstOrDefault( a => a.Path.EndsWith( ".shadergraph", StringComparison.OrdinalIgnoreCase )
					&& string.Equals( a.Guid, guid, StringComparison.OrdinalIgnoreCase ) );
				if ( graph == null ) graphFailures[guid] = "the .shadergraph asset is not packed in the source package";
				else
				{
					if ( !graphSubgraphsOpened )
					{
						// Subgraph guids live in .meta sidecars beside the authored assets. A .unitypackage
						// has no such tree, so SubGraphNodes report sg-missing-subgraph instead of guessing.
						graphSubgraphsOpened = true;
						var root = archive.SourceDirectory == null ? null : DiskPath( archive.SourceDirectory, "Assets" );
						if ( root != null && Directory.Exists( root ) ) graphSubgraphs = new ShaderGraphSubgraphResolver( root );
					}
					var text = ReadText( graph.Source, ShaderGraphSettings.MaxGraphBytes );
					var converted = UnityShaderGraphConverter.Convert( text, Path.GetFileName( graphPath ), graphSubgraphs );
					if ( converted.ShaderText.Length == 0 )
					{
						var first = converted.Diagnostics.FirstOrDefault( d => d.Code == "sg-parse-error" );
						graphFailures[guid] = first == null
							? "the converter produced no shader text"
							: $"{first.Code} at node '{first.NodeId}' ({first.NodeType}): {first.Message}";
					}
					else result = converted;
				}
			}
			catch ( Exception ex ) when ( ex is InvalidDataException or IOException or UnauthorizedAccessException )
			{
				graphFailures[guid] = ex.Message;
				result = null;
			}
			graphConversions[guid] = result;
			return result;
		}

		// One generated .shader per graph, named after the graph and deduped on collision. The name is
		// lowercase like every other generated resource, so a reimport cannot create two spellings.
		string GeneratedShaderRelative( string guid, string graphPath )
		{
			var stem = new string( Path.GetFileNameWithoutExtension( graphPath )
				.Select( c => char.IsLetterOrDigit( c ) || c is '-' or '_' ? c : '_' ).ToArray() ).Trim( '_' );
			if ( stem.Length == 0 ) stem = "ShaderGraph";
			var name = stem + ShaderGraphSettings.GeneratedShaderSuffix;
			if ( !generatedShaderNames.Add( name ) )
			{
				name = stem + "_" + guid[..Math.Min( 8, guid.Length )] + ShaderGraphSettings.GeneratedShaderSuffix;
				if ( !generatedShaderNames.Add( name ) ) throw new InvalidDataException( $"Two Shader Graphs generate the same shader: {name}" );
			}
			return ShaderGraphSettings.GeneratedShaderFolder + "/" + GeneratedPath( name );
		}

		// GeneratedShaderFolder is project-relative ("Imported/shadergraph"); documents and .vmat files
		// are staged relative to Assets/imported, so the leading Imported/ segment must not repeat.
		string GeneratedShaderDocumentRelative( string projectPath )
		{
			const string imported = "Imported/";
			return projectPath.StartsWith( imported, StringComparison.OrdinalIgnoreCase )
				? projectPath[imported.Length..] : projectPath;
		}
		var waterMaterials = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		var materialPaths = MaterialOutputPaths( plan, textureSources );
		// Task 38, NEW MAPPING source data: a Unity !u!205 LODGroup authors screenRelativeHeight
		// and m_Size. Parse them once for the whole import, keyed by the FBX guid referenced by
		// the prefab (preferring a prefab named after the model). Models with no LODGroup fall back
		// to UnityLod.SwitchDistance (engine 0/50 step, no unit conversion).
		var lodModels = selected.Where( a => a.Kind == UnityAssetKind.Model ).ToArray();
		var lodModelGuids = lodModels.Select( a => a.Guid ).ToHashSet( StringComparer.OrdinalIgnoreCase );
		var lodModelPaths = lodModels.ToDictionary( a => a.Guid, a => a.Path, StringComparer.OrdinalIgnoreCase );
		var prefabLodGroups = new Dictionary<string, (double Size, double[] Heights, string Prefab)>( StringComparer.OrdinalIgnoreCase );
		var lodBindings = new Dictionary<string, List<(double Size, double[] Heights, string Prefab, bool Named)>>( StringComparer.OrdinalIgnoreCase );
		foreach ( var prefab in selected.Where( a => a.Kind == UnityAssetKind.Prefab && File.Exists( a.Source ) ) )
		{
			var text = ReadText( prefab.Source );
			foreach ( Match block in Regex.Matches( text, @"(?ms)^--- !u!205 &\d+[^\r\n]*\r?\n(?<body>.*?)(?=^--- !u!|\z)" ) )
			{
				var body = block.Groups["body"].Value;
				var sizeMatch = Regex.Match( body, @"(?m)^\s*m_Size:\s*([-+0-9.eE]+)" );
				var heights = Regex.Matches( body, @"(?m)^\s*-\s+screenRelativeHeight:\s*([-+0-9.eE]+)" )
					.Select( h => double.TryParse( h.Groups[1].Value, System.Globalization.NumberStyles.Float,
						System.Globalization.CultureInfo.InvariantCulture, out var v ) ? v : 0 ).ToArray();
				if ( heights.Length == 0 || heights.Any( h => !double.IsFinite( h ) || h <= 0 ) ||
					 !double.TryParse( sizeMatch.Groups[1].Value, System.Globalization.NumberStyles.Float,
						System.Globalization.CultureInfo.InvariantCulture, out var size ) || !double.IsFinite( size ) || size <= 0 ) continue;
				var refs = UnityMaterial.References( text ).Where( lodModelGuids.Contains ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
				var exact = refs.FirstOrDefault( g => Path.GetFileNameWithoutExtension( lodModelPaths[g] )
					.Equals( Path.GetFileNameWithoutExtension( prefab.Path ), StringComparison.OrdinalIgnoreCase ) );
				var guid = exact ?? (refs.Length == 1 ? refs[0] : null);
				if ( guid == null ) continue;
				if ( !lodBindings.TryGetValue( guid, out var bindings ) ) lodBindings[guid] = bindings = new();
				bindings.Add( (size, heights, prefab.Path, exact != null) );
			}
		}
		// DETERMINISTIC rule: an exact-name prefab/model match outranks an arbitrary single-ref
		// binding; with no exact match, exactly one candidate is required. Several candidates at
		// the winning rank, or disagreeing source data, are reported and skipped - no first-write-wins.
		foreach ( var (guid, bindings) in lodBindings )
		{
			var named = bindings.Where( b => b.Named ).ToArray();
			var winners = named.Length > 0 ? named : bindings.ToArray();
			if ( winners.Length != 1 || bindings.Any( b => b.Size != winners[0].Size || !b.Heights.SequenceEqual( winners[0].Heights ) ) )
			{
				foreach ( var binding in bindings )
					Issue( binding.Prefab, "lod-group-ambiguous", $"{binding.Prefab}: ambiguous LODGroup binding for model guid '{guid}'; no switch distances were derived." );
				continue;
			}
			prefabLodGroups[guid] = (winners[0].Size, winners[0].Heights, winners[0].Prefab);
		}
		var generatedModels = new Dictionary<(string Guid, string Mesh), string>();
		// Each generated model's output path and ModelDoc text, for the mirrored variants instances with a negative scale need.
		var modelOutputs = new Dictionary<string, (string Relative, string Text)>( StringComparer.OrdinalIgnoreCase );
		var conversions = 0;
		// HDRP is detected, never converted: one line for the whole import says what a project is,
		// because an HDRP scene has hundreds of these components and a material line each would drown it.
		var hdrpMaterials = 0;
		var hdrpComponents = new HdrpCounts( 0, 0, 0, 0 );
		// URP is report-only too. Dedupe every count by asset path, and only report once at least one
		// material's shader guid resolves to a URP 17.x shader with serialized property/keyword evidence.
		var urpMaterialPaths = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var urpLitPaths = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var allVmatPaths = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var materialShaderGuids = new List<(string Path, string Guid)>();
		// Graph materials are detected here (the material loop already parses every .mat) and reported
		// once per graph at the end; they are never translated and never resolved to a placeholder.
		var shaderGraphMaterials = new List<UnityUrp.ShaderGraphMaterial>();
		// HDRP Lit features the complex shader cannot express. They are grouped into one line at the end
		// of the import rather than reported per material, because a real project has dozens.
		var transmissionMaterials = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var subsurfaceMaterials = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var operation = "creating the staging folder";
		string currentAsset = null;
		Exception failure = null;
		var preserveStage = false;
		try
		{
			Directory.CreateDirectory( stage );
			string Output( string relative )
			{
				if ( !outputs.Add( relative ) ) throw new InvalidDataException( $"Two assets generate the same output: {relative}" );
				var full = Path.GetFullPath( Path.Combine( stage, relative + ".iup" ) );
				if ( !full.StartsWith( stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase ) ) throw new InvalidDataException( "Invalid output path." );
				Directory.CreateDirectory( Path.GetDirectoryName( full ) );
				files.Add( relative );
				return full;
			}

			// ---- code import (task 49) -----------------------------------------------------------
			// Scripts are ported from hand-authored templates, never translated. A script no template
			// covers is reported and skipped, so no prefab or scene can bind a component whose type the
			// generated assembly does not contain. Prefabs and scenes are converted after this block.
			var codeRoot = codeDestination;
			var codeFiles = new List<string>();
			var codeDeletes = new List<string>();
			var emittedGuids = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
			var codeAssets = selected.Where( a => a.Kind == UnityAssetKind.Code )
				.Select( a => UnityCode.Read( a, options.CodeExcludedFolders ) ).ToArray();
			JsonObject codeConversions = null;
			// Part 1 ports project folders only (Director An 3): a .unitypackage has no project layout
			// to prove the scripts belong to the destination, so its code is reported, never written.
			// The archive tells the two apart by SourceDirectory - Read leaves it null, ReadDirectory
			// sets the project folder - so the gate sits here, before any emission, and the skip is a
			// named issue rather than a silent omission.
			var codeAllowed = archive.SourceDirectory != null;
			if ( codeAssets.Length > 0 && !codeAllowed )
			{
				Issue( codeAssets[0].Path, "code-package-skipped",
					$"{codeAssets.Length} script(s) in this .unitypackage were not ported: code is emitted for project folders only." );
				information.Add( $"Code: {codeAssets.Length} script(s) found in a .unitypackage source - none ported (code is emitted for project folders only)." );
			}
			if ( codeAssets.Length > 0 && codeAllowed )
			{
				var codeStage = Path.Combine( stage, "code" );
				string CodeOutput( string relative )
				{
					var full = Path.GetFullPath( Path.Combine( codeStage, relative + ".iup" ) );
					if ( !full.StartsWith( codeStage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase ) ) throw new InvalidDataException( "Invalid code output path." );
					Directory.CreateDirectory( Path.GetDirectoryName( full ) );
					codeFiles.Add( full );
					return full;
				}
				var manifestPath = codeRoot == null ? null : DiskPath( codeRoot, "imported/code-manifest.json" );
				var previous = CodeManifest.Read( manifestPath );
				// The .asmdef whose folder contains the script names its Unity assembly; default otherwise.
				string AssemblyOf( UnityCode code )
				{
					var folder = code.Path[..(code.Path.LastIndexOf( '/' ) + 1)];
					var asmdef = archive.Assets.Where( a => a.Kind == UnityAssetKind.CodeSupport && a.Path.EndsWith( ".asmdef", StringComparison.OrdinalIgnoreCase )
						&& folder.StartsWith( a.Path[..(a.Path.LastIndexOf( '/' ) + 1)], StringComparison.OrdinalIgnoreCase ) )
						.OrderByDescending( a => a.Path.Length ).FirstOrDefault();
					return asmdef == null ? "Assembly-CSharp" : Path.GetFileNameWithoutExtension( asmdef.Path );
				}
				var scripts = new List<JsonObject>();
				foreach ( var code in codeAssets.OrderBy( c => c.Guid, StringComparer.Ordinal ) )
				{
					cancel.ThrowIfCancellationRequested();
					var port = UnityScriptPort.Resolve( code.Guid );
					// A runtime script no template covers is not convertible, which is the status the plan
					// promised the report and manifest would use; the issue code stays code-no-port so the
					// cause (no hand-authored port) is still the named one.
					var status = code.Role == UnityCodeRole.Runtime && port == null ? "NotConvertible" : UnityCode.Label( code.Role );
					string file = null, sha = null, onDisk = null;
					var handEdited = false;
					if ( code.Role == UnityCodeRole.Runtime && port != null )
					{
						if ( codeRoot == null )
							Issue( code.Path, "code-no-root", "this destination is not an s&box project (no .sbproj beside Assets with a Code folder); the script was not ported." );
						else
						{
							file = port.OutputPath;
							var destinationFile = DiskPath( codeRoot, file );
							var content = UnityScriptPort.Render( port );
							sha = ImportMergePlan.HashText( content );
							onDisk = ImportMergePlan.HashFile( destinationFile );
							// A hand edit wins: the generated file belongs to the user once they change it.
							// The entry is written back with HandEdited and the on-disk hash, so this run does
							// not destroy the provenance that keeps the edit safe on the next one.
							// Accepted gaps, both by design (see journal 12-review-fix.md): an edit recorded by
							// the pre-fix build as File:null/Sha256:null has no entry Read accepts, so it can be
							// overwritten once; and a file with no prior entry at all is adopted as ours. Both
							// only affect manifests written by a build that was never pushed.
							var edited = onDisk != null && onDisk != sha && previous != null
								&& previous.TryGetValue( code.Guid, out var known )
								&& (known.HandEdited || onDisk != known.Sha256);
							if ( edited )
							{
								handEdited = true;
								Issue( code.Path, "code-hand-edited", $"{file} was edited by hand since the last import; it was kept and not overwritten." );
							}
							else
							{
								File.WriteAllText( CodeOutput( file ), content );
								emittedGuids.Add( code.Guid );
							}
						}
					}
					else if ( code.Role == UnityCodeRole.Runtime )
						Issue( code.Path, "code-no-port", $"script '{code.ClassName}' has no hand-authored s&box port; nothing was generated for it." );
					else if ( code.Role == UnityCodeRole.Excluded )
						Issue( code.Path, "code-excluded", "script is under an excluded folder; it is not part of the import." );
					else if ( code.Role == UnityCodeRole.EditorOnly )
						Issue( code.Path, "code-editor-only", $"script '{code.ClassName}' is editor-only (UnityEditor); it has no s&box counterpart." );
					var ported = emittedGuids.Contains( code.Guid );
					var entry = new JsonObject
					{
						["Guid"] = code.Guid,
						["Source"] = code.Path,
						["Assembly"] = AssemblyOf( code ),
						["Class"] = code.ClassName,
						["Namespace"] = code.Namespace,
						["Role"] = status,
						["Status"] = ported ? "Ported" : handEdited ? "HandEdited" : status,
						["EmittedType"] = ported ? port.EmittedType : null,
						["File"] = ported || handEdited ? file : null,
						// A kept hand edit records the ON-DISK hash, not the render's, so `onDisk != known.Sha256`
						// and the HandEdited flag both still identify the file as the user's on the next import.
						["Sha256"] = ported ? sha : handEdited ? onDisk : null,
					};
					if ( handEdited ) entry["HandEdited"] = true;
					scripts.Add( entry );
				}
				// Orphan rule: a manifest entry whose source script is gone is deleted only while its
				// generated file still has the manifest's hash. A hand-edited orphan is kept and named.
				// code-manifest.json is user-writable, so an orphan's File is honoured only while it stays
				// under <Code>/imported: the same base + separator prefix test ImportMerge.Target() applies.
				// A crafted "../" entry is refused and reported, never handed to the delete list.
				if ( codeRoot != null && previous != null )
				{
					var importedRoot = Path.GetFullPath( DiskPath( codeRoot, "imported" ) ) + Path.DirectorySeparatorChar;
					foreach ( var orphan in previous.Values.Where( p => !codeAssets.Any( c => c.Guid.Equals( p.Guid, StringComparison.OrdinalIgnoreCase ) ) ) )
					{
						var path = Path.GetFullPath( DiskPath( codeRoot, orphan.File ) );
						if ( !path.StartsWith( importedRoot, StringComparison.OrdinalIgnoreCase ) )
						{
							Issue( orphan.File, "code-orphan", "its manifest path does not resolve under Code/imported; the entry was not deleted." );
							continue;
						}
						var hash = ImportMergePlan.HashFile( path );
						if ( hash == null ) continue;
						if ( hash == orphan.Sha256 && !orphan.HandEdited ) codeDeletes.Add( path );
						else
						{
							Issue( orphan.File, "code-hand-edited", "its source script is gone, but the generated file was edited by hand; it was kept." );
							scripts.Add( new JsonObject { ["Guid"] = orphan.Guid, ["Source"] = null, ["Assembly"] = null, ["Class"] = null,
								["Namespace"] = null, ["Role"] = "Orphan", ["Status"] = "HandEdited", ["EmittedType"] = null, ["File"] = orphan.File, ["Sha256"] = hash, ["HandEdited"] = true } );
						}
					}
				}
				// Every m_Script attach site in the files this run converts, so the report can say which
				// blocks are ported and which name a script the archive does not contain.
				var census = UnityScriptCensus.Count( selected.Where( a => a.Kind is UnityAssetKind.Prefab or UnityAssetKind.Scene ),
					a => ReadText( a.Source, a.Kind == UnityAssetKind.Scene ? UnitySceneExport.TextLimit : 16 * 1024 * 1024 ) );
				var references = new List<JsonObject>();
				var externalGuids = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
				int portedBlocks = 0, externalBlocks = 0, unportedBlocks = 0;
				foreach ( var (guid, blocks) in census.OrderBy( c => c.Key, StringComparer.Ordinal ) )
				{
					var ported = emittedGuids.Contains( guid );
					var known = codeAssets.Any( c => c.Guid.Equals( guid, StringComparison.OrdinalIgnoreCase ) );
					var resolution = ported ? "Ported" : known ? "NotPorted" : "External";
					if ( ported ) portedBlocks += blocks;
					else if ( known ) unportedBlocks += blocks;
					else { externalBlocks += blocks; externalGuids.Add( guid ); }
					references.Add( new JsonObject { ["Guid"] = guid, ["Blocks"] = blocks, ["Resolution"] = resolution } );
				}
				if ( codeRoot != null && (scripts.Count > 0 || emittedGuids.Count > 0) )
				{
					var manifest = new JsonObject
					{
						["Scripts"] = new JsonArray( scripts.OrderBy( s => s["Guid"]?.GetValue<string>() ?? "", StringComparer.Ordinal ).ToArray() ),
						["References"] = new JsonArray( references.ToArray() ),
					};
					File.WriteAllText( CodeOutput( "imported/code-manifest.json" ),
						manifest.ToJsonString( new JsonSerializerOptions { WriteIndented = true } ) + "\n" );
				}
				// NotConvertible is one number with two causes: a script only s&box cannot use (a
				// ScriptableObject) and a runtime script no hand-authored template covers. The report
				// and the summary line read the same count, so the two never disagree again.
				var notConvertible = codeAssets.Count( c => c.Role == UnityCodeRole.NotConvertible
					|| (c.Role == UnityCodeRole.Runtime && UnityScriptPort.Resolve( c.Guid ) == null) );
				codeConversions = new JsonObject
				{
					["Found"] = codeAssets.Length,
					["Runtime"] = codeAssets.Count( c => c.Role == UnityCodeRole.Runtime ),
					["Ported"] = emittedGuids.Count,
					["NotConvertible"] = notConvertible,
					["EditorOnly"] = codeAssets.Count( c => c.Role == UnityCodeRole.EditorOnly ),
					["Excluded"] = codeAssets.Count( c => c.Role == UnityCodeRole.Excluded ),
					["External"] = new JsonObject { ["Guids"] = externalGuids.Count, ["Blocks"] = externalBlocks },
					["Blocks"] = new JsonObject { ["Ported"] = portedBlocks, ["NotPorted"] = unportedBlocks, ["External"] = externalBlocks },
				};
				information.Add( $"Code: {codeAssets.Length} script(s) found — {emittedGuids.Count} ported, " +
					$"{notConvertible} not convertible, {codeAssets.Count( c => c.Role == UnityCodeRole.EditorOnly )} editor-only, " +
					$"{codeAssets.Count( c => c.Role == UnityCodeRole.Excluded )} excluded." );
				if ( portedBlocks + unportedBlocks + externalBlocks > 0 )
					information.Add( $"Code: {portedBlocks} script component block(s) bound to a generated type" +
						(unportedBlocks > 0 ? $", {unportedBlocks} name a script with no port" : "") +
						(externalBlocks > 0 ? $", {externalBlocks} name {externalGuids.Count} script(s) the archive does not contain (reported, not emitted)" : "") + "." );
			}
			for ( var i = 0; i < selected.Length; i++ )
			{
				cancel.ThrowIfCancellationRequested();
				var asset = selected[i];
				operation = "writing imported files";
				currentAsset = asset.Path;
				var planned = plan.Find( asset );
				if ( asset.Kind == UnityAssetKind.Model && asset.ModelInfo.CollisionOnly )
					information.Add( $"{asset.Path}: used only by Unity MeshColliders; kept as a collision source without a visible VMDL. Physics setup is not recreated." );
				progress?.Report( new( 0.8 * i / selected.Length, $"Preparing {asset.Path}", "Preparing assets" ) );
				// A Unity prefab is YAML under the name s&box uses for its own JSON prefabs, so only the
				// converted prefab is written; copying the source would leave an unloadable .prefab.
				if ( asset.Kind == UnityAssetKind.Prefab ) continue;
				// A script is never copied: it is either ported above or reported and skipped.
				if ( asset.Kind is UnityAssetKind.Code or UnityAssetKind.CodeSupport ) continue;
				var copied = Output( asset.Path );
				var isFbx = asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase );
				var isTga = asset.Path.EndsWith( ".tga", StringComparison.OrdinalIgnoreCase );
				byte[] stagedBytes = null;
				string tgaReason = null, tgaNote = null;
				if ( isFbx ) stagedBytes = UnityFbxRewrite.Sanitize( File.ReadAllBytes( asset.Source ) );
				else if ( isTga )
				{
					// Both TGA variants the engine rejects are repaired here, at the one staging seam every
					// archive and project-folder import passes through, and both keep the SAME output path.
					var sourceBytes = File.ReadAllBytes( asset.Source );
					stagedBytes = UnityTgaRewrite.Normalize( sourceBytes, out tgaReason );
					if ( stagedBytes != null ) tgaNote = "16-bit TGA was expanded to 32-bit so s&box's TGA loader accepts it.";
					else
					{
						stagedBytes = NormalizeRleTga( sourceBytes, out var rleReason );
						if ( stagedBytes != null ) tgaNote = "run-length encoded (type 10) TGA was expanded to an uncompressed 32-bit TGA so s&box's texture compiler accepts it.";
						else if ( !string.IsNullOrEmpty( rleReason ) ) tgaReason = rleReason;
					}
				}
				if ( stagedBytes != null )
				{
					File.WriteAllBytes( copied, stagedBytes );
					if ( isFbx )
					{
						// An FBX keeps the original author's absolute texture paths. s&box derives a
						// material reference from each one and cannot make an absolute path content-relative,
						// so reduce them to file names before the resource compiler sees the imported model.
						information.Add( $"{asset.Path}: absolute texture paths in the FBX were reduced to file names so the resource compiler can resolve its material references." );
					}
					else information.Add( $"{asset.Path}: {tgaNote}" );
				}
				else
				{
					using var source = File.OpenRead( asset.Source );
					using var target = new FileStream( copied, FileMode.CreateNew );
					UnityArchive.Copy( source, target, cancel );
					if ( isTga && !string.IsNullOrEmpty( tgaReason ) )
						information.Add( $"{asset.Path}: {tgaReason}; left verbatim." );
				}
				if ( asset.Kind == UnityAssetKind.Texture && NeedsTextureResource( asset.Path ) )
				{
					// Keep source pixels/HDR data intact and give the editor a loadable texture resource.
					File.WriteAllText( Output( asset.Path + ".vtex" ), JsonSerializer.Serialize( new
					{
						Images = new[] { DocumentPath( prefix + asset.Path ) }, InputColorSpace = "Linear", OutputColorSpace = "Linear",
						OutputFormat = asset.Path.EndsWith( ".exr", StringComparison.OrdinalIgnoreCase ) ? "RGBA16161616F" : "BC7",
						OutputMipAlgorithm = "Box", OutputTypeString = "2D"
					}, new JsonSerializerOptions { WriteIndented = true } ) );
					conversions++;
				}
				if ( planned.Vmat || planned.Tmat )
				{
					try
					{
						var material = UnityMaterial.Parse( ReadText( asset.Source ) );
						if ( !string.IsNullOrEmpty( material.ShaderGuid ) && shaderGraphGuids.Contains( material.ShaderGuid ) )
						{
							material.IsShaderGraph = true;
							material.ShaderGraphPath = shaderGraphAssetPaths.GetValueOrDefault( material.ShaderGuid );
						}
						// v1.0: convert each graph once and point its materials at the generated shader. A
						// failure is reported once per graph and leaves every one of its materials on the
						// hand-written route; no generated .shader document is ever queued for it.
						if ( material.IsShaderGraph && ShaderGraphSettings.ConversionEnabled && !string.IsNullOrEmpty( material.ShaderGraphPath ) )
						{
							var graphGuid = material.ShaderGuid;
							graphMaterialCounts[graphGuid] = graphMaterialCounts.GetValueOrDefault( graphGuid ) + 1;
							var converted = ConvertGraph( graphGuid, material.ShaderGraphPath );
							if ( converted != null )
							{
								if ( !generatedShaderPaths.TryGetValue( graphGuid, out var shaderPath ) )
								{
									var projectPath = GeneratedShaderRelative( graphGuid, material.ShaderGraphPath );
									documents.Add( (Output( GeneratedShaderDocumentRelative( projectPath ) ), converted.ShaderText) );
									shaderPath = DocumentPath( prefix + GeneratedShaderDocumentRelative( projectPath ) );
									generatedShaderPaths[graphGuid] = shaderPath;
								}
								material.ConvertedGraph = converted;
								material.GeneratedShaderPath = shaderPath;
							}
							else if ( graphFailureReported.Add( graphGuid ) )
								Issue( material.ShaderGraphPath, "sg-conversion-skipped",
									$"Shader Graph conversion failed; every material of this graph keeps the hand-written route: {graphFailures.GetValueOrDefault( graphGuid, "unknown error" )}" );
						}
						if ( material.ShaderGuid != null && shaders.TryGetValue( material.ShaderGuid, out var shader ) )
						{
							if ( !shaderText.TryGetValue( shader.Guid, out var source ) ) shaderText[shader.Guid] = source = ReadText( shader.Source );
							material.ConfigureShader( source );
						}
						if ( material.Pipeline == UnityPipeline.Hdrp ) hdrpMaterials++;
						if ( material.Pipeline == UnityPipeline.Urp && UnityUrp.HasShaderEvidence( material ) )
						{
							urpMaterialPaths.Add( asset.Path );
							if ( material.ShaderName == UrpCounts.LitShaderName ) urpLitPaths.Add( asset.Path );
						}
						if ( planned.Vmat )
						{
							allVmatPaths.Add( asset.Path );
							materialShaderGuids.Add( (asset.Path, material.ShaderGuid) );
						}
						if ( material.Transmission ) transmissionMaterials.Add( asset.Path );
						if ( material.Subsurface ) subsurfaceMaterials.Add( asset.Path );
						if ( material.EmissionReportedNotConverted ) emissionReported.Add( (asset.Path, material.EmissionSourceColor) );
						if ( extractChannel != null || extractChannels != null )
						{
							material.PrepareChannels( (guid, channel, scale, invert) =>
							{
								if ( !textureSources.TryGetValue( guid, out var source ) )
								{
									Issue( asset.Path, "missing-texture", $"Missing or unsupported texture {guid}: no Texture asset with that GUID is packed in the source package (source-data gap)." );
									return null;
								}
								var key = $"{guid}_{channel}_{scale.ToString( System.Globalization.CultureInfo.InvariantCulture )}_{invert}";
								if ( !generatedChannels.TryGetValue( key, out var generated ) )
								{
									var purpose = channel switch { 0 => "metallic", 1 => "ao", 2 => "height", _ => invert ? "roughness" : "opacity" };
									var derived = generatedFiles.Add( source.Path, purpose, ".png" );
									generated = derived.Reference;
									var output = derived.File;
									// Remember the relative name GeneratedAssetFiles.Complete will give this file, so
									// an NPOT channel can get its sidecar before Complete assigns final names.
									generatedChannelPaths[output] = Path.ChangeExtension( source.Path, null ) + "_iup_" + purpose + ".png";
									if ( extractChannels != null ) channelRequests.Add( new( source.Source, output, channel, scale, invert ) );
									else File.WriteAllBytes( output, extractChannel( source.Source, channel, scale, invert, cancel ) );
									generatedChannels[key] = generated;
								}
								return generated;
							} );
						}
						string Resolve( string guid )
						{
							if ( textures.TryGetValue( guid, out var texture ) ) return texture;
							Issue( asset.Path, "missing-texture", $"Missing or unsupported texture {guid}: no Texture asset with that GUID is packed in the source package (source-data gap)." );
							return null;
						}
						if ( planned.Vmat )
						{
							documents.Add( (Output( materialPaths[asset.Guid] + ".vmat" ), material.ToVmat( Resolve )) );
							conversions++;
							if ( UnityShaderHeuristic.IsWaterSurface( material ) )
							{
								var waterRel = materialPaths[asset.Guid] + ".water.vmat";
								documents.Add( (Output( waterRel ), UnityWater.ToWaterVolumeVmat( material, Resolve )) );
								waterMaterials[asset.Guid] = DocumentPath( prefix + waterRel );
							}
							// A graph's shader guid is not in the URP shader table (Pipeline == Unknown by
							// design, UnityMaterial.cs:50), so the project-level URP gate below owns this census.
							// Record only after the .vmat is queued so a skipped material cannot trip
							// RequireGraphVmatOnDisk and abort the import.
							if ( !string.IsNullOrEmpty( material.ShaderGuid ) && shaderGraphAssetPaths.TryGetValue( material.ShaderGuid, out var graphPath ) )
								shaderGraphMaterials.Add( new UnityUrp.ShaderGraphMaterial(
									Path.GetFileNameWithoutExtension( graphPath ), graphPath, asset.Path,
									DocumentPath( prefix + materialPaths[asset.Guid] + ".vmat" ),
									material.HasGeneratedShader ? material.GeneratedShaderPath : null ) );
						}
						convertedMaterials[asset.Guid] = material;
						detectedMaterials.Add( (asset.Path, material) );
						if ( planned.Tmat ) { documents.Add( (Output( materialPaths[asset.Guid] + ".tmat" ), material.ToTmat( Resolve )) ); conversions++; }
						warnings.AddRange( material.Warnings.Select( w => $"{asset.Path}: {w}" ) );
						information.AddRange( material.Information.Select( m => $"{asset.Path}: {m}" ) );
					}
					catch ( InvalidDataException ex ) { Issue( asset.Path, "conversion-skipped", $"Conversion skipped. {ex.Message}" ); }
				}
				if ( planned.Vmdl )
				{
					var meshPath = DocumentPath( prefix + asset.Path );
					var meshSourcePath = asset.Source;
					if ( asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase ) && UnityFbxCompatibility.Normalize( asset.Source, cancel ) is byte[] normalized )
					{
						var repaired = generatedFiles.Add( asset.Path, "repaired", ".fbx" );
						File.WriteAllBytes( repaired.File, UnityFbxRewrite.Sanitize( normalized ) ?? normalized );
						meshPath = repaired.Reference;
						meshSourcePath = repaired.File;
						warnings.Add( $"{asset.Path}: removed an exact duplicate vertex array after a closing brace in a derived FBX; original source preserved." );
					}
					var info = asset.ModelInfo;
					// Task 36: UnityPrefabBindings recovered the furthest LOD's own material guid from the
					// !u!205 LODGroup. The slot name below is SYNTHETIC (invented), never Unity data; the
					// mesh names, original slot and card .vmat path are SOURCE-RECOVERED.
					var lodCardPrefab = prefabLodGroups.TryGetValue( asset.Guid, out var lodCardSource ) ? lodCardSource.Prefab : "unknown prefab";
					var lodCardSlots = new Dictionary<string, (string Mesh, string Slot, string Path)>( StringComparer.OrdinalIgnoreCase );
					foreach ( var (mesh, guid) in info.LodMaterialGuids )
					{
						var cardAsset = selected.FirstOrDefault( a => a.Kind == UnityAssetKind.Material && a.Guid.Equals( guid, StringComparison.OrdinalIgnoreCase ) );
						var cardPath = cardAsset == null ? null : MaterialFor( cardAsset );
						var owners = info.RendererSlots.Values.Where( b => b.Mesh.Equals( mesh, StringComparison.OrdinalIgnoreCase ) ).ToArray();
						var originalSlot = owners.Length == 1 ? owners[0].EffectiveSlots.FirstOrDefault() : null;
						if ( cardPath == null || originalSlot == null )
						{
							Issue( asset.Path, "lod-card-unresolved", $"{lodCardPrefab}: furthest-LOD mesh '{mesh}' material guid '{guid}' has no generated vmat or no unique FBX slot; skipping the card slot and remap." );
							continue;
						}
						var synthetic = $"{Path.GetFileNameWithoutExtension( originalSlot )}_card_{UnityLod.Level( mesh ) ?? 0}"; // SYNTHETIC identifier
						lodCardSlots[mesh] = (mesh, synthetic, cardPath);
					}
					foreach ( var issue in info.LodMaterialIssues )
						Issue( asset.Path, "lod-card-unresolved", $"{issue.Prefab}: mesh '{issue.Mesh}', guid '{issue.Guid}': {issue.Reason}" );
					if ( lodCardSlots.Count > 0 && asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase ) )
					{
						try
						{
							var slotMap = lodCardSlots.ToDictionary( kv => kv.Key, kv => kv.Value.Slot, StringComparer.OrdinalIgnoreCase );
							if ( UnityFbxRewrite.RewriteLodMaterials( meshSourcePath, slotMap, out var cardChanges ) is byte[] cardFbx )
							{
								var cardCopy = generatedFiles.Add( asset.Path, "iup_lodcards", ".fbx" ); // SYNTHETIC staged filename suffix
								File.WriteAllBytes( cardCopy.File, cardFbx );
								meshPath = cardCopy.Reference;
								information.Add( $"{asset.Path}: {string.Join( "; ", cardChanges )}; staged FBX copy, original source preserved." );
							}
							else
							{
								Issue( asset.Path, "lod-card-unresolved", $"{lodCardPrefab}: no FBX material slot was cloned for the furthest LOD; keeping the current mesh path." );
								lodCardSlots.Clear();
							}
						}
						catch ( InvalidDataException ex )
						{
							Issue( asset.Path, "lod-card-unresolved", $"{lodCardPrefab}: {ex.Message}; skipping the rewrite and its remap." );
							lodCardSlots.Clear();
						}
					}
					// ModelDoc names render meshes after FBX geometry objects, which Maya leaves unnamed and ModelDoc
					// then merges into one "unnamed" mesh; a bodygroup can only switch meshes that carry their names.
					if ( info.Skinned && asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase ) )
					{
						try
						{
							if ( UnityFbxRewrite.Rewrite( asset.Source, out var renamed, sanitize: true ) is byte[] rewritten )
							{
								var skinnedCopy = generatedFiles.Add( asset.Path, "skinned", ".fbx" );
								File.WriteAllBytes( skinnedCopy.File, rewritten );
								meshPath = skinnedCopy.Reference;
							meshSourcePath = skinnedCopy.File;
								information.Add( $"{asset.Path}: the model imports a copy of the FBX with {string.Join( " and ", renamed )}; original source preserved." );
							}
						}
						catch ( InvalidDataException ex ) { warnings.Add( $"{asset.Path}: could not rewrite the FBX for ModelDoc ({ex.Message}); its meshes may import unnamed, which bodygroups cannot switch." ); }
					}
					var scale = asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase ) ? info.ImportScale( asset.Metadata == null ? null : ReadText( asset.Metadata ) ) : 1;
					// ModelDoc keys remaps on the FBX's own material slot names, not on material filenames.
					string MaterialFor( UnityAsset material ) => materialPaths.TryGetValue( material.Guid, out var path ) && outputs.Contains( path + ".vmat" ) ? DocumentPath( prefix + path + ".vmat" ) : null;
					var remaps = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
					// Exporters commonly name an FBX slot after the Unity material it was authored against.
					foreach ( var group in selected.Where( a => a.Kind == UnityAssetKind.Material && MaterialFor( a ) != null )
						.GroupBy( a => Path.GetFileNameWithoutExtension( a.Path ), StringComparer.OrdinalIgnoreCase ).Where( g => g.Count() == 1 ) )
						remaps[group.Key.ToLowerInvariant() + ".vmat"] = MaterialFor( group.Single() );
					var prefabMaterials = selected.Where( a => info.PrefabMaterials.Contains( a.Guid, StringComparer.OrdinalIgnoreCase ) && MaterialFor( a ) != null ).ToArray();
					foreach ( var slot in info.Materials )
					{
						var semantic = prefabMaterials.Where( a => UnityModel.Normalize( Path.GetFileNameWithoutExtension( a.Path ) ) == UnityModel.Normalize( slot ) ).ToArray();
						if ( semantic.Length == 1 ) remaps[slot.ToLowerInvariant() + ".vmat"] = MaterialFor( semantic[0] );
					}
					foreach ( var (slot, albedoFile) in info.MaterialAlbedoFiles )
					{
						if ( remaps.ContainsKey( slot.ToLowerInvariant() + ".vmat" ) ) continue;
						var candidates = (prefabMaterials.Length > 0 ? prefabMaterials : selected.Where( a => a.Kind == UnityAssetKind.Material ).ToArray())
							.Where( a => convertedMaterials.TryGetValue( a.Guid, out var material ) && material.ColorTextureGuids.Any( guid =>
								textureSources.TryGetValue( guid, out var texture ) && Path.GetFileNameWithoutExtension( texture.Path ).Equals(
									Path.GetFileNameWithoutExtension( albedoFile ), StringComparison.OrdinalIgnoreCase ) ) ).ToArray();
						// Unity often keeps the old diffuse filename as the material name
						// after repacking its texture. Require a unique prefab-assigned material.
						if ( candidates.Length == 0 ) candidates = prefabMaterials.Where( a =>
							Path.GetFileNameWithoutExtension( a.Path ).Equals( Path.GetFileNameWithoutExtension( albedoFile ), StringComparison.OrdinalIgnoreCase ) ).ToArray();
						if ( candidates.Length == 1 && MaterialFor( candidates[0] ) is string albedoMaterial ) remaps[slot.ToLowerInvariant() + ".vmat"] = albedoMaterial;
					}
					foreach ( var (slot, guid) in info.PrefabSlotMaterials )
					{
						var assigned = selected.FirstOrDefault( a => a.Guid.Equals( guid, StringComparison.OrdinalIgnoreCase ) && MaterialFor( a ) != null );
						if ( assigned != null ) remaps[slot.ToLowerInvariant() + ".vmat"] = MaterialFor( assigned );
					}
					foreach ( var slot in info.UnresolvedPrefabSlots ) remaps.Remove( slot.ToLowerInvariant() + ".vmat" );
					// Some exporters append an LOD suffix to slots that share a resolved base material.
					foreach ( var (slot, material) in remaps.ToArray() )
						for ( var lod = 0; lod <= 8; lod++ ) remaps.TryAdd( $"{Path.GetFileNameWithoutExtension( slot )}_lod{lod}.vmat", material );
					// Only slots this FBX actually declares mean anything to ModelDoc; name-matched
					// guesses for every other material in the package would just be dead entries.
					// RenderedMaterials is LOD0-only, so a slot bound solely to LOD01 would be pruned
					// here: the consolidated VMDL carries one model-global MaterialGroupList, and the
					// far LOD would fall back to ModelDoc's error material. Every mesh at every LOD
					// level declares its own slots, and all of them render from that same table.
					var declaredSlots = info.Materials
						.Concat( info.RendererSlots.Values.SelectMany( b => b.EffectiveSlots ) )
						.Concat( info.MeshSlotMaterials.Values.SelectMany( slots => slots.Keys ) )
						.Concat( info.RenderedMaterials )
						.Select( s => s.ToLowerInvariant() + ".vmat" ).ToHashSet( StringComparer.OrdinalIgnoreCase );
					foreach ( var slot in remaps.Keys.Where( s => !declaredSlots.Contains( s ) ).ToArray() ) remaps.Remove( slot );
					// A slot declared only by a lower LOD still renders through the consolidated model's one
					// global MaterialGroupList. FBX OO links put the slot in RendererSlots even when Unity
					// never assigned it a material, so no remap value was created for it. Inherit the
					// highest-detail mesh's own slot target from the same LOD family: a coarser LOD
					// approximates that mesh, not a different part of the model.
					var renderersByMesh = info.RendererSlots.Values.ToArray();
					var distinctDeclaredSlots = declaredSlots.Select( s => Path.GetFileNameWithoutExtension( s ) )
						.Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
					void InheritLowerLodSlots()
					{
						foreach ( var slot in distinctDeclaredSlots )
						{
							var key = slot.ToLowerInvariant() + ".vmat";
							if ( remaps.ContainsKey( key ) ) continue;
							var lowerOwners = renderersByMesh
								.Where( b => (UnityLod.Level( b.Mesh ) ?? 0) > 0 && b.EffectiveSlots.Contains( slot, StringComparer.OrdinalIgnoreCase ) )
								.ToArray();
							if ( lowerOwners.Length == 0 ) continue;
							foreach ( var owner in lowerOwners )
							{
								var family = UnityModel.LodBase( owner.Mesh );
								var lod0Meshes = renderersByMesh
									.Where( b => (UnityLod.Level( b.Mesh ) ?? 0) == 0 && UnityModel.LodBase( b.Mesh ).Equals( family, StringComparison.OrdinalIgnoreCase ) )
									.ToArray();
								string peer = null;
								// 1. Prefer the same slot index on the family's LOD0 mesh.
								var slotIndex = Array.FindIndex( owner.Slots, s => s.Equals( slot, StringComparison.OrdinalIgnoreCase ) );
								if ( slotIndex >= 0 )
									peer = lod0Meshes
										.Where( b => slotIndex < b.Slots.Length )
										.Select( b => b.Slots[slotIndex].ToLowerInvariant() + ".vmat" )
										.FirstOrDefault( remaps.ContainsKey );
								// 2. Otherwise prefer a remapped LOD0 slot not already used by this lower-LOD mesh itself.
								peer ??= lod0Meshes
									.SelectMany( b => b.EffectiveSlots )
									.Where( s => !owner.EffectiveSlots.Contains( s, StringComparer.OrdinalIgnoreCase ) && remaps.ContainsKey( s.ToLowerInvariant() + ".vmat" ) )
									.OrderBy( s => s, StringComparer.OrdinalIgnoreCase )
									.Select( s => s.ToLowerInvariant() + ".vmat" )
									.FirstOrDefault();
								// 3. Final fallback: any remapped LOD0 slot in the same LOD family.
								peer ??= lod0Meshes
									.SelectMany( b => b.EffectiveSlots )
									.Where( s => remaps.ContainsKey( s.ToLowerInvariant() + ".vmat" ) )
									.OrderBy( s => s, StringComparer.OrdinalIgnoreCase )
									.Select( s => s.ToLowerInvariant() + ".vmat" )
									.FirstOrDefault();
								if ( peer != null ) { remaps[key] = remaps[peer]; break; }
							}
						}
					}
					// A billboard far LOD carries its own FBX material and diffuse texture (the lily
					// card's LillyPads_Medows_01.tga), while the consolidated VMDL has one global
					// material table. When no converted Unity material resolved for a slot declared
					// only by a lower LOD, inheriting the LOD0 slot paints the card with LOD0's whole
					// atlas. Recover the card's own texture vmat from the FBX diffuse link before the
					// inheritance runs. This is SOURCE-RECOVERED data from Unity's own FBX diffuse
					// link, not a NEW MAPPING and not a pipeline conversion rule, so no Pipeline ==
					// Urp gate applies; the existing options.Materials/options.Vmat scope is the gate.
					// Master decision 2026-11-27 06:30 revises answer A4: that guard targeted
					// synthesized LOD1 UV-subregion or card-material mappings, not recovered ones.
					if ( options.Materials && options.Vmat )
					{
						var lowerOnlySlots = info.RendererSlots.Values
							.Where( b => (UnityLod.Level( b.Mesh ) ?? 0) > 0 )
							.SelectMany( b => b.EffectiveSlots )
							.Where( s => !info.RendererSlots.Values.Any( b0 => (UnityLod.Level( b0.Mesh ) ?? 0) == 0 && b0.EffectiveSlots.Contains( s, StringComparer.OrdinalIgnoreCase ) ) )
							.ToHashSet( StringComparer.OrdinalIgnoreCase );
						var textureVmats = outputs.Where( p => p.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase ) )
							.GroupBy( p => Path.GetFileNameWithoutExtension( p ), StringComparer.OrdinalIgnoreCase )
							.ToDictionary( g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase );
						foreach ( var (slot, albedoFile) in info.MaterialAlbedoFiles )
						{
							if ( !lowerOnlySlots.Contains( slot ) ) continue;
							var slotKey = slot.ToLowerInvariant() + ".vmat";
							if ( remaps.ContainsKey( slotKey ) ) continue;
							var albedoName = Path.GetFileNameWithoutExtension( albedoFile );
							if ( textureVmats.TryGetValue( albedoName, out var candidates ) && candidates.Length > 0 )
							{
								// SOURCE-GROUNDED disambiguation of duplicate vmat basenames: generated
								// texture paths carry Unity's folder hierarchy, so a vmat with the same
								// subfolder under materials/ wins; then the shortest (most specific) path;
								// then ordinal path order. Equal-rank ties are reported and skipped.
								var textureDirs = outputs.Where( p => !p.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase ) &&
										Path.GetFileNameWithoutExtension( p ).Equals( albedoName, StringComparison.OrdinalIgnoreCase ) )
									.Select( OutputSubfolder ).ToHashSet( StringComparer.OrdinalIgnoreCase );
								var ranked = candidates.OrderBy( p => textureDirs.Contains( OutputSubfolder( p ) ) ? 0 : 1 )
									.ThenBy( p => p.Length ).ThenBy( p => p, StringComparer.OrdinalIgnoreCase ).ToArray();
								var best = ranked[0];
								var bestMatched = textureDirs.Contains( OutputSubfolder( best ) );
								var tied = ranked.Where( p => p.Length == best.Length && textureDirs.Contains( OutputSubfolder( p ) ) == bestMatched ).ToArray();
								if ( tied.Length > 1 )
								{
									information.Add( $"{asset.Path}: lower-LOD slot '{slot}' albedo '{albedoName}' matches {tied.Length} equally specific generated vmats ({string.Join( ", ", tied )}); no remap was guessed." );
									continue;
								}
								remaps[slotKey] = DocumentPath( prefix + best );
							}
						}
					}
					InheritLowerLodSlots();
					// Insert AFTER declared-slot pruning and AFTER inheritance: neither may remove or
					// overwrite the SYNTHETIC slot, which exists only on the staged furthest-LOD copy.
					foreach ( var (_, slot, card) in lodCardSlots.Values )
						remaps[slot.ToLowerInvariant() + ".vmat"] = card;
					var defaultMaterial = prefabMaterials.Length == 1 && info.PrefabSlotMaterials.Count == 0 && info.AssignmentWarnings.Count == 0 ? MaterialFor( prefabMaterials[0] ) : null;
					// Remember the pre-fallback state: the warning loop below must report what the source failed
					// to resolve, not the neutral remap we synthesize for it.
					var defaultMaterialWasResolved = defaultMaterial != null;
					var missingSlots = info.RenderedMaterials.Where( s => !remaps.ContainsKey( s.ToLowerInvariant() + ".vmat" ) ).ToArray();
					// Exporter "N - Default" slots carry no author material. They are not a missing conversion:
					// the same neutral material used for unnamed FBX slots is their honest target.
					var defaultSlots = info.RenderedMaterials.Where( UnityModel.IsDefaultSlot ).ToArray();
					// Named slots with no converted material are still reported one by one after remapping, so
					// the loss stays visible; default/no-slot FBXs keep their single grouped report.
					var unassignedSlots = info.Materials.Count == 0
						? Array.Empty<string>()
						: missingSlots.Where( s => !defaultSlots.Contains( s, StringComparer.OrdinalIgnoreCase ) ).ToArray();
					// Meshes sharing one FBX slot but assigned different materials cannot share a remap
					// table, so each gets its own model naming only that mesh. Decide the models before
					// synthesizing a neutral material: a split model's own remaps win over the shared table.
					var meshGroups = ModelSplit( info, materialPaths, selected, MaterialFor );
					// A split family keeps its own remap table; put the SYNTHETIC card slot in the group
					// that owns the furthest mesh (Tree_Birch / Tree_Meadow shape).
					foreach ( var group in meshGroups )
						if ( group.Remaps != null )
							foreach ( var (mesh, slot, card) in lodCardSlots.Values )
								if ( group.Meshes.Contains( mesh, StringComparer.OrdinalIgnoreCase ) )
									group.Remaps[slot.ToLowerInvariant() + ".vmat"] = card;
					// A split model's remaps start with the prefab-assigned slots only. Include the FBX's
					// own material names for each of its meshes too: an embedded slot the prefab never
					// assigned still has to resolve, or ModelDoc falls back to a bare <slot>.vmat name.
					string[] GroupSlots( ModelGroup group ) => group.Remaps == null
						? missingSlots
						: group.Meshes.SelectMany( m =>
							(info.MeshSlotMaterials.GetValueOrDefault( m )?.Keys ?? Enumerable.Empty<string>() )
							.Concat( info.RendererSlots.Values.Where( b => b.Mesh.Equals( m, StringComparison.OrdinalIgnoreCase ) )
								.SelectMany( b => b.Slots ) ) )
							.Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
					var groupedWarning = options.Materials && options.Vmat && defaultMaterial == null &&
						(info.Materials.Count == 0 || defaultSlots.Length > 0) &&
						(info.RendererSlots.Count == 0 || missingSlots.Length > 0);
					var needsNeutral = groupedWarning
						|| meshGroups.Any( g => GroupSlots( g )
							.Any( s => !(g.Remaps ?? remaps).ContainsKey( s.ToLowerInvariant() + ".vmat" ) ) );
					string neutralReference = null;
					if ( options.Materials && options.Vmat && defaultMaterial == null && needsNeutral && asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase ) )
					{
						var neutralPath = generatedFiles.Add( asset.Path, "unassigned", ".vmat" );
						var neutral = new UnityMaterial();
						neutral.Colors["_Color"] = new[] { 0.5, 0.5, 0.5, 1.0 };
						File.WriteAllText( neutralPath.File, neutral.ToVmat( _ => null ) );
						conversions++;
						neutralReference = neutralPath.Reference;
						if ( info.RendererSlots.Count == 0 ) defaultMaterial = neutralReference;
						else
						{
							foreach ( var slot in missingSlots ) remaps[slot.ToLowerInvariant() + ".vmat"] = neutralReference;
							InheritLowerLodSlots();
						}
						if ( groupedWarning )
						{
							var reason = info.Materials.Count == 0 ? "FBX contains no named material slots"
								: $"FBX default slot(s) {string.Join( ", ", defaultSlots )} carry no author material";
							Issue( asset.Path, "unassigned-material", $"{reason} and no unambiguous prefab assignment was resolved; using a neutral material." );
						}
					}
					if ( neutralReference != null )
						foreach ( var group in meshGroups )
							if ( group.Remaps != null )
								foreach ( var slot in GroupSlots( group ) )
									group.Remaps.TryAdd( slot.ToLowerInvariant() + ".vmat", neutralReference );
					if ( meshGroups.Count > 1 )
						information.Add( $"{asset.Path}: meshes use different materials through the same FBX material slot; one model was written per mesh, keeping that mesh's LOD levels together." );
					var lodLevelCount = info.RenderedMeshes.Select( UnityLod.Level ).Where( l => l is not null ).Distinct().Count();
					prefabLodGroups.TryGetValue( asset.Guid, out var lodSource );
					if ( lodLevelCount > 1 )
					{
						var derived = lodSource.Heights != null;
						information.Add( derived
							? $"{asset.Path}: {lodLevelCount} LOD levels were packed into one LOD-aware model; switch distances are a NEW MAPPING from {lodSource.Prefab} LODGroup screenRelativeHeight [{string.Join( ", ", lodSource.Heights )}] and m_Size {lodSource.Size} (FOV {UnityLod.FieldOfViewDegrees} deg vertical, x{UnityLod.ScreenCoverageMultiplier} global); tunable via UnityLod."
							: $"{asset.Path}: {lodLevelCount} LOD levels were packed into one LOD-aware model; the switch distances are a NEW mapping from mesh names (the source has no Unity LODGroup thresholds), tunable via UnityLod." );
					}
					if ( options.Materials && options.Vmat && !defaultMaterialWasResolved && meshGroups.Count <= 1 )
						foreach ( var slot in unassignedSlots )
							Issue( asset.Path, "unassigned-material", $"No converted material was resolved for slot '{slot}'; using a neutral material." );
					var modelDirectory = Path.GetDirectoryName( asset.Path )?.Replace( '\\', '/' );
					// A skinned FBX's meshes are switched by bodygroups, laid out the way its prefabs use them.
					var bodyGroups = info.Skinned && meshGroups.Count == 1 ? info.BodyGroups : Array.Empty<UnityModel.BodyGroup>();
					if ( info.BodyGroupsOverflow ) Issue( asset.Path, "bodygroups-skipped", "More than 64 skinned meshes; no bodygroups were generated, so every mesh renders." );
					foreach ( var group in meshGroups )
					{
						var meshes = group.Meshes.Length > 0 ? group.Meshes : info.RenderedMeshes;
						var name = meshGroups.Count > 1 ? group.Meshes[0] : Path.GetFileNameWithoutExtension( asset.Path );
						var modelPath = GeneratedPath( (string.IsNullOrEmpty( modelDirectory ) ? "" : modelDirectory + "/") + name + ".vmdl" );
						var collision = meshes.Where( m => info.CollisionMeshes.Contains( m ) && (UnityLod.Level( m ) ?? 0) == 0 ).ToArray();
						var modelText = ModelDocument( meshPath, group.Remaps ?? remaps, group.Remaps != null ? null : defaultMaterial,
							meshes, collision, scale, collision.Length > 0 && collision.All( info.ConvexCollisionMeshes.Contains ), bodyGroups,
							lodSource.Heights, lodSource.Size );
						documents.Add( (Output( modelPath ), modelText) );
						modelOutputs[DocumentPath( prefix + modelPath )] = (modelPath, modelText);
						foreach ( var mesh in meshes ) generatedModels[(asset.Guid, mesh)] = DocumentPath( prefix + modelPath );
						conversions++;
					}
					if ( info.Skinned )
					{
						var layout = bodyGroups.Count == 0 ? "" : bodyGroups.Count == 1 && bodyGroups[0].Name == info.Name
							? $" Bodygroup '{bodyGroups[0].Name}' shows one of its {bodyGroups[0].Choices.Length - 1} skinned meshes or none, as the Unity prefabs do."
							: $" Each of its {bodyGroups.Count} skinned meshes has an on/off bodygroup.";
						information.Add( $"{asset.Path}: skinned model; the FBX skeleton ({info.BoneCount} bones) and skin weights import with the meshes.{layout} Check bone orientation (flip_bone_forward) and size in ModelDoc." );
						if ( info.HasAnimation ) information.Add( $"{asset.Path}: the FBX's animation is not converted; add it to the model in ModelDoc." );
						if ( info.HasBlendShapes ) information.Add( $"{asset.Path}: the FBX has blend shapes; check their morphs in ModelDoc." );
					}
					information.Add( $"{asset.Path}: review scale, orientation, material assignments, collision and animations in ModelDoc." );
				}
			}
			// Prefabs go last: they reference the models generated above, and nested sources come first.
			var prefabPaths = plan.Assets.Where( a => a.Prefab ).ToDictionary( a => a.Asset.Guid, a => GeneratedPath( a.Asset.Path ), StringComparer.OrdinalIgnoreCase );
			var byGuid = archive.Assets.ToDictionary( a => a.Guid, StringComparer.OrdinalIgnoreCase );
			var convertedPrefabs = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
			// s&box draws a negatively scaled object inside out, so a mirrored placement uses a positive scale on a
			// variant of the prefab whose models ModelDoc mirrors (its ScaleAndMirror modifier flips the winding too).
			// Variants are made on demand, named after the Unity axis they mirror along.
			var mirroredModels = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
			var mirroredPrefabs = new Dictionary<string, (string Path, string Json)?>( StringComparer.OrdinalIgnoreCase );
			// Generated prefabs of models a scene places directly, by model guid (null: not convertible).
			var modelPrefabs = new Dictionary<string, (string Path, string Json)?>( StringComparer.OrdinalIgnoreCase );
			UnityPrefabExport.Context context = null;
			string MirroredModelFor( UnityAsset model, string mesh, int axis )
			{
				if ( generatedModels.GetValueOrDefault( (model.Guid, mesh) ) is not string document || !modelOutputs.TryGetValue( document, out var output ) ) return null;
				var cacheKey = $"{document}|{axis}";
				if ( mirroredModels.TryGetValue( cacheKey, out var known ) ) return known;
				// Unity x, y, z are s&box -y, z, x (see UnityPrefabExport.Position); the mirror plane follows the axis.
				var sboxAxis = "yzx"[axis];
				var relative = output.Relative[..^".vmdl".Length] + $"_mirror_{"xyz"[axis]}.vmdl";
				documents.Add( (Output( relative ), output.Text.Replace( $"mirror_{sboxAxis} = false", $"mirror_{sboxAxis} = true" )) );
				conversions++;
				return mirroredModels[cacheKey] = DocumentPath( prefix + relative );
			}
			(string Path, string Json)? MirroredPrefabFor( string guid, int axis )
			{
				var cacheKey = $"{guid}|{axis}";
				if ( mirroredPrefabs.TryGetValue( cacheKey, out var known ) ) return known;
				mirroredPrefabs[cacheKey] = null; // a prefab nested in itself stops here
				if ( !prefabPaths.TryGetValue( guid, out var basePath ) || !byGuid.TryGetValue( guid, out var asset ) ) return null;
				var relative = basePath[..^".prefab".Length] + $"_mirror_{"xyz"[axis]}.prefab";
				try
				{
					var variant = UnityPrefabExport.Convert( asset, context, axis );
					documents.Add( (Output( relative ), variant.Json) );
					conversions++;
					warnings.AddRange( variant.Warnings.Select( w => $"{asset.Path} (mirrored {"xyz"[axis]}): {w}" ) );
					information.AddRange( variant.Information.Select( m => $"{asset.Path} (mirrored {"xyz"[axis]}): {m}" ) );
					return mirroredPrefabs[cacheKey] = (DocumentPath( prefix + relative ), variant.Json);
				}
				catch ( InvalidDataException ex )
				{
					Issue( asset.Path, "conversion-skipped", $"Mirrored prefab variant skipped. {ex.Message}" );
					return null;
				}
			}
			(string Path, string Json)? ModelPrefabFor( UnityAsset model )
			{
				if ( modelPrefabs.TryGetValue( model.Guid, out var known ) ) return known;
				modelPrefabs[model.Guid] = null; // a model prefab that instances itself stops here
				try
				{
					// Unity keeps an implicit prefab for every model asset; the wrapper builder writes it, so a
					// scene's direct instance resolves through the same path a converted prefab does. The name
					// keeps the FBX's own extension, which a Unity prefab of the same stem cannot claim.
					var converted = UnityPrefabExport.ConvertModel( model, context );
					var relative = GeneratedPath( model.Path ) + ".prefab";
					documents.Add( (Output( relative ), converted.Json) );
					conversions++;
					warnings.AddRange( converted.Warnings.Select( w => $"{model.Path}: {w}" ) );
					information.AddRange( converted.Information.Select( m => $"{model.Path}: {m}" ) );
					return modelPrefabs[model.Guid] = (DocumentPath( prefix + relative ), converted.Json);
				}
				catch ( InvalidDataException ex )
				{
					Issue( model.Path, "conversion-skipped", $"Model prefab conversion skipped. {ex.Message}" );
					return null;
				}
			}
			// Unity's built-in primitives have no package asset to convert. Each shape Unity ships gets one
			// generated model in this run's output, in s&box units, so every object drawing it can point at it;
			// a quad, a capsule and a cylinder have no ModelDoc render primitive and carry a generated mesh too.
			var primitiveModels = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
			string PrimitiveModelFor( string shapeName )
			{
				if ( primitiveModels.TryGetValue( shapeName, out var known ) ) return known;
				if ( UnityPrimitives.Find( shapeName ) is not UnityPrimitives.Shape shape ) return null;
				string mesh = null;
				if ( UnityPrimitives.NeedsMesh( shape ) )
				{
					var meshPath = GeneratedPath( "_iup_primitives/" + shape.Name + ".obj" );
					documents.Add( (Output( meshPath ), UnityPrimitives.Mesh( shape, UnityPrefabExport.UnitsPerMetre )) );
					mesh = DocumentPath( prefix + meshPath );
					conversions++;
				}
				var relative = GeneratedPath( "_iup_primitives/" + shape.Name + ".vmdl" );
				documents.Add( (Output( relative ), UnityPrimitives.Model( shape, mesh, UnityPrefabExport.UnitsPerMetre )) );
				conversions++;
				return primitiveModels[shapeName] = DocumentPath( prefix + relative );
			}

			var convertedTerrains = new Dictionary<string, UnityTerrain.ConvertedTerrain>( StringComparer.OrdinalIgnoreCase );
			foreach ( var asset in plan.Assets.Where( a => a.Terrain ).Select( a => a.Asset ) )
			{
				cancel.ThrowIfCancellationRequested();
				currentAsset = asset.Path;
				try
				{
					var td = UnityTerrain.Read( asset.Source );
					string defaultTmat = null;
					var layerTmats = td.LayerGuids.Select( g =>
					{
						if ( !string.IsNullOrEmpty( g ) && materialPaths.TryGetValue( g, out var mp ) && outputs.Contains( mp + ".tmat" ) )
							return DocumentPath( prefix + mp + ".tmat" );
						if ( defaultTmat == null )
						{
							var defRel = GeneratedPath( Path.ChangeExtension( asset.Path, ".default.tmat" ) );
							documents.Add( (Output( defRel ), new UnityMaterial().ToTmat( _ => null )) );
							conversions++;
							defaultTmat = DocumentPath( prefix + defRel );
							Issue( asset.Path, "unassigned-material", "One or more terrain layers did not resolve to a converted .tmat; using a generated neutral terrain material." );
						}
						return defaultTmat;
					} ).ToArray();
					if ( td.LayerGuids.Length > 32 )
						warnings.Add( $"{asset.Path}: Unity terrain has {td.LayerGuids.Length} layers, but s&box supports at most 32; layers 32+ were clamped." );
					var built = UnityTerrain.BuildStorage( td, layerTmats );
					var terrainRel = GeneratedPath( Path.ChangeExtension( asset.Path, ".terrain" ) );
					documents.Add( (Output( terrainRel ), built.Json) );
					File.WriteAllBytes( Output( terrainRel + "_d" ), built.BlobBytes );
					conversions++;
					convertedTerrains[asset.Guid] = new UnityTerrain.ConvertedTerrain(
						DocumentPath( prefix + terrainRel ), built.TerrainSize, built.TerrainHeight, td.UnitySizeX, td.UnitySizeZ );
					information.Add( $"{asset.Path}: converted TerrainData ({td.Resolution}x{td.Resolution} -> {built.Resolution}x{built.Resolution}, " +
						$"{td.UnitySizeX:0.#}m x {td.UnitySizeZ:0.#}m x {td.UnitySizeY:0.#}m, {td.LayerGuids.Length} layer(s); " +
						$"NEW MAPPING SInt16->ushort offset={UnityTerrain.HeightSampleOffset} scale={UnityTerrain.HeightSampleScale})." );
				}
				catch ( InvalidDataException ex ) { Issue( asset.Path, "conversion-skipped", $"Terrain conversion skipped. {ex.Message}" ); }
			}

			context = new UnityPrefabExport.Context( byGuid, ( model, mesh ) => generatedModels.GetValueOrDefault( (model.Guid, mesh) ),
				guid => prefabPaths.TryGetValue( guid, out var path ) ? DocumentPath( prefix + path ) : null, convertedPrefabs,
				guid => materialPaths.TryGetValue( guid, out var path ) && outputs.Contains( path + ".vmat" ) ? DocumentPath( prefix + path + ".vmat" ) : null )
			{ MirroredModelFor = MirroredModelFor, MirroredPrefabFor = MirroredPrefabFor, ModelPrefabFor = ModelPrefabFor, PrimitiveModelFor = PrimitiveModelFor, TerrainFor = guid => convertedTerrains.GetValueOrDefault( guid ), ConvertedMaterialFor = guid => convertedMaterials.GetValueOrDefault( guid ), WaterMaterialFor = guid => waterMaterials.GetValueOrDefault( guid ), CodePorted = guid => emittedGuids.Contains( guid ) };
			foreach ( var asset in UnityPrefabExport.Order( plan.Assets.Where( a => a.Prefab ).Select( a => a.Asset ) ) )
			{
				cancel.ThrowIfCancellationRequested();
				currentAsset = asset.Path;
				try
				{
					var prefab = UnityPrefabExport.Convert( asset, context );
					convertedPrefabs[asset.Guid] = prefab.Json;
					documents.Add( (Output( prefabPaths[asset.Guid] ), prefab.Json) );
					conversions++;
					warnings.AddRange( prefab.Warnings.Select( w => $"{asset.Path}: {w}" ) );
					foreach ( var (issueCode, issueMessage) in prefab.Issues ) Issue( asset.Path, issueCode, issueMessage );
					information.AddRange( prefab.Information.Select( m => $"{asset.Path}: {m}" ) );
				}
				catch ( InvalidDataException ex ) { Issue( asset.Path, "conversion-skipped", $"Prefab conversion skipped. {ex.Message}" ); }
			}
			// Scenes go after the prefabs: they place the prefabs converted above and the models generated before those.
			var sceneConversions = new List<object>();
			foreach ( var asset in plan.Assets.Where( a => a.Scene ).Select( a => a.Asset ).OrderBy( a => a.Path, StringComparer.OrdinalIgnoreCase ) )
			{
				cancel.ThrowIfCancellationRequested();
				currentAsset = asset.Path;
				try
				{
					var scene = UnitySceneExport.Convert( asset, context );
					documents.Add( (Output( GeneratedPath( Path.ChangeExtension( asset.Path, ".scene" ) ) ), scene.Json) );
					if ( scene.SkyMaterialPath is { Length: > 0 } skyPath && skyMaterials.Add( skyPath ) )
						documents.Add( (Output( skyPath ), scene.SkyMaterialText) );
					// A generated gradient sky carries its own texture and nothing else. The .vmat points at
					// this .tga and the engine's texture compiler owns the one resource it produces:
					// a hand-written NAME.tga.vtex sidecar was a second identity for the same image, and
					// those descriptors never compiled. One TGA, one .vmat, one reference.
					if ( scene.SkyTexturePath is { Length: > 0 } gradientPath && scene.SkyTextureBytes != null )
						File.WriteAllBytes( Output( gradientPath ), scene.SkyTextureBytes );
					conversions++;
					var s = scene.Statistics;
					sceneConversions.Add( new
					{
						Source = asset.Path, s.Roots, s.Instances, s.Nested, s.AddedComponents, s.RemovedObjects, s.Skipped,
						s.TotalInstances, s.LostInstances,
						// Cause to count, each with up to SkipCollector.MaxSampleNames of the guids that hit it.
						SkipCauses = s.Skips.Causes.ToDictionary( c => c.Cause, c => new { c.Count, Samples = c.Samples } )
					} );
					warnings.AddRange( scene.Warnings.Select( w => $"{asset.Path}: {w}" ) );
					foreach ( var (issueCode, issueMessage) in scene.Issues ) Issue( asset.Path, issueCode, issueMessage );
					information.AddRange( scene.Information.Select( m => $"{asset.Path}: {m}" ) );
					hdrpComponents += scene.Hdrp;
					// One grouped Error per scene: the losses are already counted by cause, so the report names the
					// scene, how much of it is missing and why, instead of one line per lost instance.
					if ( s.LostInstances > 0 )
						Issue( asset.Path, "conversion-skipped", $"Scene content is missing: {s.LostInstances} of {s.TotalInstances} prefab instance(s) could not be converted. {s.Skips.Summary()}." );
				}
				catch ( InvalidDataException ex ) { Issue( asset.Path, "conversion-skipped", $"Scene conversion skipped. {ex.Message}" ); }
			}
			var hdrp = hdrpComponents + new HdrpCounts( hdrpMaterials, 0, 0, 0 );
			if ( hdrp.Total > 0 ) information.Add( hdrp.Report );
			if ( urpMaterialPaths.Count > 0 )
			{
				// One grouping for the whole import. Materials that carry a graph guid are counted once
				// by path; the 187th material with a graph file id but an unresolved shader guid is not
				// a graph detection and stays in the unresolved count only.
				var shaderGraphPaths = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
				foreach ( var (path, guid) in materialShaderGuids )
					if ( shaderGraphGuids.Contains( guid ) ) shaderGraphPaths.Add( path );
				// UnityAsset.Source is already the absolute on-disk source (Asset.Path is relative to
				// Assets/, so rebuilding a path from it would lose the Assets/ segment).
				var scenePaths = archive.Assets.Where( a => a.Kind == UnityAssetKind.Scene )
					.Select( a => a.Source )
					.Distinct( StringComparer.OrdinalIgnoreCase );
				var urpComponents = UnityUrp.CountComponents( scenePaths );
				// ONE grouped line for every emission-disabled URP/Lit asset, deduplicated by the
				// archive asset path (never by material name). UnityImport owns the asset path; the
				// material only reports the condition and the exact serialized colour.
				if ( emissionReported.Count > 0 )
				{
					var grouped = emissionReported
						.GroupBy( e => e.Path, StringComparer.OrdinalIgnoreCase )
						.Select( g => g.First() )
						.OrderBy( e => e.Path, StringComparer.OrdinalIgnoreCase )
						.ToArray();
					var names = string.Join( ", ", grouped.Select( e => Path.GetFileNameWithoutExtension( e.Path ) ) );
					var colours = string.Join( ", ", grouped.Select( e => e.Color ).Distinct( StringComparer.Ordinal ) );
					information.Add( $"{grouped.Length} emission-disabled URP/Lit material(s) reported, not converted: {names}; source _EmissionColor {colours}; _EMISSION is OFF in each source material." );
				}
				information.Add( new UrpCounts( allVmatPaths.Count, urpLitPaths.Count, shaderGraphPaths.Count, urpComponents.Components ).Report );
			}
			if ( UnityHdrp.UnsupportedMaterials( transmissionMaterials, subsurfaceMaterials ) is string unsupportedSurface )
				information.Add( unsupportedSurface );
			var variants = mirroredPrefabs.Values.Count( v => v != null );
			if ( variants > 0 ) information.Add( $"{variants} mirrored prefab variant(s) and {mirroredModels.Count} mirrored model(s) were generated for placements with a negative scale (s&box would draw those inside out)." );
			operation = "extracting texture channels";
			currentAsset = null;
			progress?.Report( new( 0.8, $"Preparing {channelRequests.Count} texture channels", "Converting textures" ) );
			channelTimer.Start();
			if ( channelRequests.Count > 0 ) extractChannels( channelRequests, cancel );
			channelTimer.Stop();
			// The engine's alpha-weighted mip generator rejects NPOT sources. Resize every staged PNG
			// in place to the next power of two, including derived channels bound as TextureTranslucency.
			var npot = new List<(string Relative, NpotTextureRequest Request, int Width, int Height)>();
			foreach ( var relative in files )
			{
				if ( !relative.EndsWith( ".png", StringComparison.OrdinalIgnoreCase ) ) continue;
				var staged = Path.Combine( stage, relative + ".iup" );
				if ( PngDimensions( staged ) is not { } size || (IsPowerOfTwo( size.Width ) && IsPowerOfTwo( size.Height )) ) continue;
				npot.Add( (DocumentPath( prefix + relative ), new( staged, NextPowerOfTwo( size.Width ), NextPowerOfTwo( size.Height ) ), size.Width, size.Height ) );
			}
			foreach ( var request in channelRequests )
			{
				if ( PngDimensions( request.Destination ) is not { } size || (IsPowerOfTwo( size.Width ) && IsPowerOfTwo( size.Height )) ) continue;
				var relative = generatedChannelPaths.TryGetValue( request.Destination, out var name ) ? name : Path.GetFileName( request.Destination );
				npot.Add( (DocumentPath( prefix + relative ), new( request.Destination, NextPowerOfTwo( size.Width ), NextPowerOfTwo( size.Height ) ), size.Width, size.Height ) );
			}
			if ( npot.Count > 0 )
			{
				if ( resizeNpot == null )
					warnings.Add( $"npot-texture-unresized: {npot.Count} staged PNG(s) are not power-of-two and no resize callback was supplied: {string.Join( "; ", npot.Take( 5 ).Select( n => n.Relative ) )}." );
				else
				{
					resizeNpot( npot.Select( n => n.Request ).ToArray(), cancel );
					foreach ( var (relative, request, width, height) in npot )
					{
						information.Add( $"{relative}: {width}x{height} resized to {request.Width}x{request.Height} so the engine's alpha-weighted mip generator accepts it." );
						conversions++;
					}
				}
			}
			progress?.Report( new( 0.95, "Choosing generated filenames…", "Naming generated files" ) );
			generatedFiles.Complete( Output, cancel );
			foreach ( var document in documents )
			{
				cancel.ThrowIfCancellationRequested();
				File.WriteAllText( document.File, generatedFiles.ResolveDocument( document.Text ) );
			}

			// Task 26: report-only URP facts are emitted AFTER the .vmat files exist on disk, so the
			// census asserts an exact generated path rather than merely a planned filename. The whole
			// block is behind the existing project-level URP gate; Standard/HDRP keep their old output.
			if ( urpMaterialPaths.Count > 0 )
			{
				bool GeneratedOnDisk( string path )
				{
					var relative = path.StartsWith( "imported/", StringComparison.OrdinalIgnoreCase ) ? path["imported/".Length..] : path;
					return File.Exists( DiskPath( stage, relative + ".iup" ) );
				}
				if ( shaderGraphMaterials.Count > 0 )
				{
					if ( UnityUrp.RequireGraphVmatOnDisk )
					{
						var bad = shaderGraphMaterials
							.Where( m => !GeneratedOnDisk( m.VmatPath ) || m.VmatPath.EndsWith( UnityPrimitives.PlaceholderMaterial, StringComparison.OrdinalIgnoreCase ) )
							.Select( m => $"{m.SourcePath} -> {m.VmatPath}" )
							.Distinct( StringComparer.Ordinal ).OrderBy( s => s, StringComparer.Ordinal ).ToArray();
						if ( bad.Length > 0 )
							throw new InvalidDataException( $"Shader Graph material(s) without a generated .vmat on disk: {string.Join( "; ", bad.Take( 5 ) )}" );
					}
					information.AddRange( UnityUrp.ShaderGraphReport( shaderGraphMaterials, GeneratedOnDisk ) );
				}
				information.Add( UnityUrp.SsrReport );
				var terrainLayers = selected.Count( a => a.Path.EndsWith( ".terrainlayer", StringComparison.OrdinalIgnoreCase ) && plan.Find( a ).Tmat );
				if ( terrainLayers > 0 )
					information.Add( convertedTerrains.Count > 0
						? $"URP terrain: {convertedTerrains.Count} TerrainData asset(s) and {terrainLayers} .terrainlayer material(s) converted to TerrainStorage (.terrain + .terrain_d) and .tmat."
						: $"URP terrain: {terrainLayers} .terrainlayer material(s) converted to .tmat; Unity Terrain heightmap/control-map data is not converted to Sandbox.Terrain (serialisation UNVERIFIED); reported, not converted." );
			}
			// v1.0: ONE grouped conversion line per graph (generated path, node/subgraph counts, grouped
			// diagnostic codes) or one failure line naming why the hand-written route was kept.
			if ( graphMaterialCounts.Count > 0 )
			{
				var graphReport = graphMaterialCounts.Select( entry =>
				{
					graphConversions.TryGetValue( entry.Key, out var converted );
					var codes = converted?.Diagnostics.Select( d => d.Code ).ToArray() ?? Array.Empty<string>();
					return new UnityUrp.ShaderGraphConversion(
						Path.GetFileNameWithoutExtension( GraphAssetPath( entry.Key ) ), GraphAssetPath( entry.Key ), entry.Value,
						generatedShaderPaths.GetValueOrDefault( entry.Key ) ?? string.Empty,
						converted?.NodesEmitted ?? 0, converted?.InlinedSubgraphCount ?? 0, codes,
						converted == null ? graphFailures.GetValueOrDefault( entry.Key, "conversion failed" ) : null );
				} ).ToArray();
				information.AddRange( UnityUrp.ShaderGraphConversionReport( graphReport ) );
			}
			// Task 48.1: grouped replacement-library decisions. Runs after every material converted, so
			// the counts are complete; this is the on-disk audit trail for "which route won and why".
			information.AddRange( UnityShaderHeuristic.Summarise( detectedMaterials ) );
			// A Unity script is not a copied asset, so the old "unsupported files (such as scripts)" line
			// only counts what the importer genuinely cannot carry.
			var unsupported = archive.Assets.Count( a => a.Kind == UnityAssetKind.Unsupported && !a.Path.EndsWith( ".cs", StringComparison.OrdinalIgnoreCase ) );
			if ( unsupported > 0 ) information.Add( $"{(codeConversions == null ? "Scripts and " : "")}{unsupported} unsupported files were excluded." );
			var scenesOff = options.Scenes ? 0 : archive.Assets.Count( a => a.Kind == UnityAssetKind.Scene );
			if ( scenesOff > 0 ) information.Add( $"{scenesOff} Unity scene(s) were not converted; enable scene import under Advanced to write s&box scenes for them." );
			var issues = unresolved.Distinct().ToArray();
			// The policy runs AFTER every conversion has reported, so it sees the whole warning set and
			// can account for each line it moves; it appends its own grouped Information counters.
			var reportedWarnings = ApplyWarningsPolicy( warnings, issues, information );
			var report = new
			{
				Package = Path.GetFileName( archive.FileName ), Assets = selected.Length, Converted = conversions,
				Files = files.ToArray(), Unresolved = issues,
				ShaderGraphConversion = new { ShaderGraphSettings.ConversionEnabled, ShaderGraphSettings.ReplaceHandPorts, GeneratedShaders = generatedShaderPaths.Count },
				ShaderHeuristics = UnityShaderHeuristic.Counts( detectedMaterials ),
				TextureProcessing = new { ChannelsGenerated = channelRequests.Count, SourceDecodes = channelRequests.Select( r => r.Source ).Distinct().Count(), ElapsedMilliseconds = channelTimer.ElapsedMilliseconds },
				Selection = plan.Assets.Select( a => new { Source = a.Asset.Path, a.Explicit, a.OutputLabel,
					RequiredBy = a.RequiredBy.Select( d => new { Source = d.Asset.Path, d.Reason } ).ToArray() } ).ToArray(),
				MaterialConversions = selected.Where( a => convertedMaterials.ContainsKey( a.Guid ) ).Select( a => new
				{
					Source = a.Path, convertedMaterials[a.Guid].ShaderName, convertedMaterials[a.Guid].ShaderGuid,
					Conversion = "Common material properties; shader programs are not translated",
					Vmat = plan.Find( a ).Vmat, Tmat = plan.Find( a ).Tmat
				} ).ToArray(),
				SceneConversions = sceneConversions.ToArray(),
				Information = information.ToArray(), Warnings = reportedWarnings
			};
			operation = "preparing import details";
			currentAsset = null;
			var reportJson = JsonSerializer.Serialize( report, new JsonSerializerOptions { WriteIndented = true } );
			// The code section only exists when code import ran, so a default import's report is unchanged.
			if ( codeConversions != null )
			{
				var node = JsonNode.Parse( reportJson );
				node["CodeConversions"] = codeConversions;
				reportJson = node.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );
			}
			cancel.ThrowIfCancellationRequested();
			var prepared = new ImportResult( stage, selected.Length, conversions, files.Select( f => Path.Combine( stage, f + ".iup" ) ).ToArray(), reportedWarnings )
				{ Unresolved = issues, Information = information.ToArray(), ReportJson = reportJson,
				  CodeFiles = codeFiles.ToArray(), CodeDeletes = codeDeletes.ToArray() };
			preserveStage = true;

			return prepared;
		}
		catch ( Exception ex )
		{
			failure = ex;
			if ( ex is IOException or UnauthorizedAccessException )
			{
				failure = new IOException( $"Import failed while {operation}" + (currentAsset == null ? "" : $" for '{currentAsset}'") +
					$". Staging folder: '{stage}'. Windows error {ex.HResult & 0xffff}: {ex.Message}", ex );
				throw failure;
			}
			throw;
		}
		finally
		{
			if ( !preserveStage && Directory.Exists( stage ) )
			{
				try { ImportWorkspace.RemoveTree( stage ); }
				catch ( Exception cleanup ) when ( cleanup is IOException or UnauthorizedAccessException )
				{
					// Preserve the original conversion/cancellation error if cleanup also fails.
					if ( failure == null ) throw new IOException( $"Could not remove staging folder '{stage}'. {cleanup.Message}", cleanup );
					failure.Data["StagingCleanupError"] = $"Could not remove '{stage}': {cleanup}";
				}
			}
		}
	}

	/// <summary>
	/// The on-disk location for <paramref name="relative"/> under <paramref name="root"/>.
	/// A folder or file that already exists is reused whatever its case, so earlier imports are
	/// updated in place and never duplicated. Anything new is created lowercase: the native
	/// resource compiler asks for sources by their lowercase path, and on Linux the editor only
	/// finds a differently cased folder that existed when it started.
	/// </summary>
	internal static string DiskPath( string root, string relative )
	{
		var current = root;
		foreach ( var part in relative.Replace( '\\', '/' ).Split( '/', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var lower = part.ToLowerInvariant();
			string name = null;
			if ( Directory.Exists( current ) )
			{
				if ( Exists( Path.Combine( current, lower ) ) ) name = lower;
				else if ( Exists( Path.Combine( current, part ) ) ) name = part;
				else
				{
					try { name = Directory.EnumerateFileSystemEntries( current ).Select( Path.GetFileName ).FirstOrDefault( n => n.Equals( part, StringComparison.OrdinalIgnoreCase ) ); }
					catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException ) { }
				}
			}
			current = Path.Combine( current, name ?? lower );
		}
		return current;
		static bool Exists( string path ) => File.Exists( path ) || Directory.Exists( path );
	}

	/// <summary>The project's import folder, Assets/imported (or an existing Assets/Imported).</summary>
	internal static string ImportedDirectory( string assetsDirectory ) => DiskPath( Path.GetFullPath( assetsDirectory ), "Imported" );

	/// <summary>Stage subtree holding generated code files, so one staging tree carries both roots.</summary>
	internal const string CodeStagePrefix = "code/";

	/// <summary>
	/// The project's Code folder, or null when this destination is not an s&amp;box project. Generated
	/// components are only written where the compiler will see them: a .unitypackage imported into a
	/// scratch folder must not grow a stray Code/ tree.
	/// </summary>
	internal static string CodeDirectory( string assetsDirectory )
	{
		var assets = Path.GetFullPath( assetsDirectory );
		var project = Path.GetDirectoryName( assets );
		if ( string.IsNullOrEmpty( project ) || !Directory.Exists( project ) ) return null;
		var code = Path.Combine( project, "Code" );
		if ( !Directory.Exists( code ) ) return null;
		try { return Directory.EnumerateFiles( project, "*.sbproj" ).Any() ? code : null; }
		catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException ) { return null; }
	}

	/// <summary>
	/// Refuses a path that passes through a link inside the s&amp;box project, which could send
	/// generated files somewhere outside it. Links at or above the project folder (the nearest
	/// ancestor holding a .sbproj) are where the user keeps the project and are allowed: a
	/// symlinked home or development folder, or Wine/Proton, which reports its drive mappings
	/// (Z:\, and mount points such as Z:\home) as reparse points. If no project folder can be
	/// found, every link is refused.
	/// </summary>
	internal static void CheckDirectory( string path )
	{
		var chain = new List<DirectoryInfo>();
		for ( var current = new DirectoryInfo( Path.GetFullPath( path ) ); current != null; current = current.Parent ) chain.Add( current );
		static bool IsLink( DirectoryInfo d ) => (Directory.Exists( d.FullName ) || File.Exists( d.FullName )) && File.GetAttributes( d.FullName ).HasFlag( FileAttributes.ReparsePoint );
		// Most paths have no link at all; only then is the project folder worth looking for.
		if ( !chain.Any( IsLink ) ) return;
		// The project folder is searched from the destination upwards, so it is found inside the
		// project, whose folders are readable, before any unreadable folder above it is reached.
		var project = chain.FindIndex( d => Directory.Exists( d.FullName ) && IsProjectFolder( d.FullName ) );
		var inside = project < 0 ? chain : chain.Take( project );
		if ( inside.FirstOrDefault( IsLink ) is DirectoryInfo link )
			throw new IOException( $"Import destination cannot pass through a symbolic link inside the project: {link.FullName}" );
	}

	static bool IsProjectFolder( string directory )
	{
		try { return Directory.EnumerateFiles( directory, "*.sbproj" ).Any(); }
		catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException ) { return false; }
	}

	sealed record ModelGroup( string[] Meshes, Dictionary<string, string> Remaps );

	/// <summary>
	/// Decides whether one model can represent every mesh in an FBX. ModelDoc keys material
	/// remaps by slot name, so meshes that share a slot but were given different Unity materials
	/// need a model each; otherwise a single model imports the whole file.
	/// </summary>
	static List<ModelGroup> ModelSplit( UnityModel info, Dictionary<string, string> materialPaths, UnityAsset[] selected, Func<UnityAsset, string> materialFor )
	{
		var meshes = info.RenderedMeshes;
		var single = new List<ModelGroup> { new( meshes, null ) };
		// A skinned FBX stays one model: its meshes share a skeleton, and bodygroups switch between them.
		if ( info.Skinned ) return single;
		if ( meshes.Length < 2 ) return single;
		// Unity names the LOD levels of one logical object after a shared stem. Keep every level of a stem
		// in one model: separate models draw every level at once, which is the reported z-fighting.
		var families = meshes.GroupBy( UnityModel.LodBase, StringComparer.OrdinalIgnoreCase )
			.Select( family => family.OrderBy( m => UnityLod.Level( m ) ?? int.MaxValue ).ToArray() )
			.ToArray();
		if ( families.Length < 2 ) return single;
		// Conflicts are judged on each family's highest-detail mesh. Lower levels are approximations,
		// folded into the same remap table rather than given a second model of their own.
		var assignments = families.Select( family => (Mesh: family[0], Slots: info.MeshSlotMaterials.GetValueOrDefault( family[0] )) ).ToArray();
		if ( assignments.Any( a => a.Slots == null || a.Slots.Count == 0 ) ) return single;
		// A slot mapped to two different materials across meshes is what a single table cannot express.
		var conflicting = assignments.SelectMany( a => a.Slots ).GroupBy( s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase )
			.Any( g => g.Distinct( StringComparer.OrdinalIgnoreCase ).Count() > 1 );
		if ( !conflicting ) return single;
		var groups = new List<ModelGroup>();
		foreach ( var (mesh, slots) in assignments )
		{
			var remaps = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
			foreach ( var (slot, guid) in slots )
			{
				var material = selected.FirstOrDefault( a => a.Guid.Equals( guid, StringComparison.OrdinalIgnoreCase ) && materialFor( a ) != null );
				if ( material == null ) return single;
				remaps[slot.ToLowerInvariant() + ".vmat"] = materialFor( material );
			}
			var family = families.First( f => f[0].Equals( mesh, StringComparison.OrdinalIgnoreCase ) );
			// Fill any distinct slots declared by lower LODs in the same split family.
			var lod0Renderer = info.RendererSlots.Values.FirstOrDefault( b => b.Mesh.Equals( family[0], StringComparison.OrdinalIgnoreCase ) );
			var lod0Slots = lod0Renderer?.EffectiveSlots.ToArray() ?? Array.Empty<string>();
			foreach ( var lower in family.Skip( 1 ) )
			{
				if ( info.MeshSlotMaterials.TryGetValue( lower, out var lowerAssigned ) )
					foreach ( var (slot, guid) in lowerAssigned )
						if ( selected.FirstOrDefault( a => a.Guid.Equals( guid, StringComparison.OrdinalIgnoreCase ) && materialFor( a ) != null ) is UnityAsset mat )
							remaps.TryAdd( slot.ToLowerInvariant() + ".vmat", materialFor( mat ) );
				var lowerRenderer = info.RendererSlots.Values.FirstOrDefault( b => b.Mesh.Equals( lower, StringComparison.OrdinalIgnoreCase ) );
				if ( lowerRenderer == null ) continue;
				var lowerSlots = lowerRenderer.EffectiveSlots.ToArray();
				for ( var i = 0; i < lowerSlots.Length; i++ )
				{
					var key = lowerSlots[i].ToLowerInvariant() + ".vmat";
					if ( remaps.ContainsKey( key ) ) continue;
					var peerKey = i < lod0Slots.Length ? lod0Slots[i].ToLowerInvariant() + ".vmat" : null;
					var target = peerKey != null && remaps.TryGetValue( peerKey, out var indexed ) ? indexed : remaps.Values.FirstOrDefault();
					if ( target != null ) remaps[key] = target;
				}
			}
			groups.Add( new( family, remaps ) );
		}
		return groups;
	}

	/// <summary>The BodyGroupList node (a sibling of RenderMeshList, three tabs in) or nothing when the model has no bodygroups.</summary>
	static string BodyGroupList( IReadOnlyList<UnityModel.BodyGroup> groups )
	{
		if ( groups.Count == 0 ) return "";
		var text = new StringBuilder( "\n\t\t\t{\n\t\t\t\t_class = \"BodyGroupList\"\n\t\t\t\tchildren = \n\t\t\t\t[\n" );
		foreach ( var group in groups )
		{
			text.Append( "\t\t\t\t\t{\n\t\t\t\t\t\t_class = \"BodyGroup\"\n\t\t\t\t\t\tname = " ).Append( UnityMaterial.Quote( group.Name ) ).Append( "\n\t\t\t\t\t\tchildren = \n\t\t\t\t\t\t[\n" );
			foreach ( var choice in group.Choices )
			{
				text.Append( "\t\t\t\t\t\t\t{\n\t\t\t\t\t\t\t\t_class = \"BodyGroupChoice\"\n\t\t\t\t\t\t\t\tname = " ).Append( UnityMaterial.Quote( choice.Name ) ).Append( '\n' );
				if ( choice.Meshes.Length == 0 ) text.Append( "\t\t\t\t\t\t\t\tmeshes = [  ]\n" );
				else
				{
					text.Append( "\t\t\t\t\t\t\t\tmeshes = \n\t\t\t\t\t\t\t\t[\n" );
					foreach ( var m in choice.Meshes ) text.Append( "\t\t\t\t\t\t\t\t\t" ).Append( UnityMaterial.Quote( m ) ).Append( ",\n" );
					text.Append( "\t\t\t\t\t\t\t\t]\n" );
				}
				text.Append( "\t\t\t\t\t\t\t},\n" );
			}
			text.Append( "\t\t\t\t\t\t]\n\t\t\t\t\t\thidden_in_tools = false\n\t\t\t\t\t},\n" );
		}
		return text.Append( "\t\t\t\t]\n\t\t\t}," ).ToString();
	}

	/// <summary>One RenderMeshFile node (five tabs in). ModelDoc names the compiled mesh after the node's name.</summary>
	static string RenderMeshFile( string name, string file, string[] filter, bool excludeByDefault, double scale )
	{
		const string t = "\t\t\t\t\t";
		var items = string.Join( "", filter.Select( m => $"\n{t}\t\t\t{UnityMaterial.Quote( m )}," ) );
		return $"{t}{{\n{t}\t_class = \"RenderMeshFile\"\n" + (name == null ? "" : $"{t}\tname = {UnityMaterial.Quote( name )}\n") +
			$"{t}\tfilename = {UnityMaterial.Quote( file )}\n{t}\timport_translation = [ 0.0, 0.0, 0.0 ]\n{t}\timport_rotation = [ 0.0, 0.0, 0.0 ]\n" +
			$"{t}\timport_scale = {scale.ToString( "0.0########", System.Globalization.CultureInfo.InvariantCulture )}\n" +
			$"{t}\talign_origin_x_type = \"None\"\n{t}\talign_origin_y_type = \"None\"\n{t}\talign_origin_z_type = \"None\"\n{t}\tparent_bone = \"\"\n" +
			$"{t}\timport_filter = \n{t}\t{{\n{t}\t\texclude_by_default = {(excludeByDefault ? "true" : "false")}\n{t}\t\texception_list = \n{t}\t\t[{items}\n{t}\t\t]\n{t}\t}}\n{t}}},";
	}

	/// <summary>
	/// The LODGroupList node: one LODGroup per level. switch_threshold comes from the Unity
	/// LODGroup's screenRelativeHeight/m_Size when present (a labelled NEW MAPPING), otherwise
	/// from UnityLod's 0/50 fallback step (ModelDoc threshold units, no unit conversion). Serialized shape from
	/// engine/Definitions/modeldoc/ModelDocApp.def:296-299 and citizen_lodgrouplist.vmdl_prefab:9-73.
	/// </summary>
	static string LodGroupList( IEnumerable<IGrouping<int, string>> levels, double[] heights, double size )
	{
		const string t = "			";
		var text = new StringBuilder( $"{t}{{\n{t}	_class = \"LODGroupList\"\n{t}	children = \n{t}	[\n" );
		var prevThreshold = 0.0;
		foreach ( var level in levels.OrderBy( g => g.Key ) )
		{
			// NEW MAPPING when heights are present: derived from source coverage in metres converted
			// to s&box world units. Null falls back to UnityLod.SwitchDistance(level.Key), kept
			// monotonic if a model has more LOD levels than serialized LODGroup entries.
			var raw = UnityLod.SwitchDistance( level.Key, heights, size ) ?? UnityLod.SwitchDistance( level.Key );
			var threshold = level.Key <= 0 ? raw : Math.Max( prevThreshold, raw );
			prevThreshold = threshold;
			text.Append( $"{t}		{{\n{t}			_class = \"LODGroup\"\n" );
			text.Append( $"{t}			switch_threshold = {threshold.ToString( "0.0########", System.Globalization.CultureInfo.InvariantCulture )}\n" );
			text.Append( $"{t}			meshes = \n{t}			[\n" );
			foreach ( var mesh in level ) text.Append( $"{t}				{UnityMaterial.Quote( mesh )},\n" );
			text.Append( $"{t}			]\n{t}		}},\n" );
		}
		return text.Append( $"{t}	]\n{t}}}," ).ToString();
	}

	static string ModelDocument( string mesh, Dictionary<string, string> remaps, string defaultMaterial, string[] meshes, string[] collisionMeshes, double scale, bool convex, IReadOnlyList<UnityModel.BodyGroup> bodyGroups, double[] lodHeights, double lodSize )
	{
		const string indent = "							";
		// Unity LODGroup heights, when present, give switch distances as a labelled NEW mapping;
		// otherwise UnityLod.SwitchDistance maps mesh-name digits using SwitchDistanceStep.
		var levels = meshes.Where( m => UnityLod.Level( m ) is not null )
			.GroupBy( m => UnityLod.Level( m ).Value ).OrderBy( g => g.Key ).ToArray();
		var lodGroups = bodyGroups.Count == 0 && levels.Length > 1 ? LodGroupList( levels, lodHeights, lodSize ) : "";
		// Unity's convex MeshCollider is one convex hull of the mesh. A non-convex one collides
		// with the exact triangles, which is s&box's mesh collision (static bodies only).
		var shape = convex ? """
									_class = "PhysicsHullFromRender"
									parent_bone = ""
									surface_prop = "default"
									collision_tags = "solid"
									faceMergeAngle = 20.0
									maxHullVertices = 32
									hull_mode = "HullPerMesh"
			""" : """
									_class = "PhysicsMeshFromRender"
									parent_bone = ""
									surface_prop = "default"
									collision_tags = "solid"
			""";
		var physics = collisionMeshes.Length == 0 ? "" : $$"""

						{
							_class = "PhysicsShapeList"
							children = 
							[
								{
			{{shape}}
								},
							]
						},
			""";
		// A bodygroup choice names RenderMeshFile nodes, so a model with bodygroups imports each mesh through its own
		// named node (the Citizen's layout); one unnamed node importing everything compiles to a single "unnamed_1" mesh.
		// A single block that imports N meshes also compounds import_scale N times (0.01^N), which rendered the
		// two-mesh windmill at 1e-4 and the three-mesh warpgate at 1e-6, so multi-mesh FBXs get one block per mesh.
		var renderMeshes = lodGroups.Length > 0 || bodyGroups.Count > 0 || meshes.Length > 1
			? string.Join( "\n", meshes.Select( m => RenderMeshFile( m, mesh, new[] { m }, true, scale ) ) )
			: RenderMeshFile( null, mesh, meshes, meshes.Length > 0, scale );
		var remapEntries = string.Join( "", remaps.OrderBy( r => r.Key, StringComparer.Ordinal ).Select( r =>
			$"\n{indent}	{{\n{indent}		from = {UnityMaterial.Quote( r.Key )}\n{indent}		to = {UnityMaterial.Quote( r.Value )}\n{indent}	}}," ) );
		return $$"""
		<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:modeldoc30:version{8c2d7a91-9c42-4bf0-883a-5a3b1762d4f1} -->
		{
			rootNode = 
			{
				_class = "RootNode"
				children = 
				[{{physics}}
					{
						_class = "RenderMeshList"
						children = 
						[
		{{renderMeshes}}
						]
					},{{lodGroups}}
					{
						_class = "MaterialGroupList"
						children = 
						[
							{
								_class = "DefaultMaterialGroup"
								remaps = 
								[{{remapEntries}}
								]
								use_global_default = {{(defaultMaterial != null ? "true" : "false")}}
								global_default_material = {{UnityMaterial.Quote( defaultMaterial ?? "" )}}
							},
						]
					},{{BodyGroupList( bodyGroups )}}
					{
						_class = "ModelModifierList"
						children = 
						[
							{
								_class = "ModelModifier_ScaleAndMirror"
								scale = 39.369999
								mirror_x = false
								mirror_y = false
								mirror_z = false
								flip_bone_forward = false
								swap_left_and_right_bones = false
							},
						]
					},
				]
				model_archetype = ""
				primary_associated_entity = ""
				anim_graph_name = ""
				base_model_name = ""
			}
		}
		""";
	}
}

/// <summary>
/// The importer's ownership list for generated code, read back from Code/imported/code-manifest.json.
/// It answers one question: which generated file did the last run write, and with what hash — so a
/// hand-edited file is never silently overwritten and a stale one can be pruned.
/// </summary>
internal sealed class CodeManifest
{
	internal sealed record Entry( string Guid, string File, string Sha256, bool HandEdited = false );

	/// <summary>GUID to entry. Null when there is no readable manifest (a first run, or a hand-deleted one).</summary>
	public Dictionary<string, Entry> Entries { get; } = new( StringComparer.OrdinalIgnoreCase );
	public IEnumerable<Entry> Values => Entries.Values;

	public bool TryGetValue( string guid, out Entry entry ) => Entries.TryGetValue( guid, out entry );

	public static CodeManifest Read( string path )
	{
		if ( string.IsNullOrEmpty( path ) || !File.Exists( path ) ) return null;
		try
		{
			var root = System.Text.Json.Nodes.JsonNode.Parse( File.ReadAllText( path ) );
			if ( root?["Scripts"] is not System.Text.Json.Nodes.JsonArray scripts ) return null;
			var manifest = new CodeManifest();
			foreach ( var script in scripts.OfType<System.Text.Json.Nodes.JsonObject>() )
			{
				if ( script["Guid"]?.GetValue<string>() is not { Length: 32 } guid ) continue;
				if ( script["File"]?.GetValue<string>() is not { Length: > 0 } file ) continue;
				if ( script["Sha256"]?.GetValue<string>() is not { Length: 64 } sha ) continue;
				manifest.Entries[guid] = new Entry( guid, file, sha, script["HandEdited"]?.GetValue<bool>() == true );
			}
			return manifest;
		}
		catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException )
		{
			// A corrupt manifest means no provenance: report nothing as ours rather than delete files.
			return null;
		}
	}
}
