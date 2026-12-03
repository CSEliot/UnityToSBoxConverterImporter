using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace ImportUnityPackage;

/// <summary>Which root a staged file lands under: the game's assets, or the project's Code/ folder.</summary>
public enum ImportTarget { Imported, Code }

public sealed class ImportFileChoice
{
	public string Path { get; init; }
	public string Status { get; init; }
	public string Detail { get; init; }
	public bool Conflict { get; init; }
	public bool Replace { get; set; }
	public ImportTarget Target { get; init; }
	/// <summary>Stage-relative path without the .iup suffix; Commit renames from here.</summary>
	internal string Staged { get; init; }
	internal string ExistingHash { get; init; }
	public string Action => ExistingHash == null ? "Add" : !Conflict ? "Reuse" : Replace ? "Replace" : "Keep existing";
}

/// <summary>One-off content comparison. No history, backups, automatic reports or rollback.</summary>
public sealed class ImportMergePlan : IDisposable
{
	readonly ImportPlan original;
	readonly ImportWorkspace workspace;
	ImportResult prepared;
	bool committed;
	public string Destination { get; }
	/// <summary>The project's Code/ root, or null when this destination is not an s&amp;box project.</summary>
	public string CodeDestination { get; }
	public List<ImportFileChoice> Outputs { get; } = new();
	public string[] CleanupWarnings => workspace.Warnings.ToArray();

	ImportMergePlan( ImportPlan plan, string assets )
	{
		original = plan;
		Destination = UnityImport.ImportedDirectory( assets );
		UnityImport.CheckDirectory( Destination );
		CodeDestination = UnityImport.CodeDirectory( assets );
		if ( CodeDestination != null ) UnityImport.CheckDirectory( CodeDestination );
		foreach ( var item in plan.Assets )
			if ( item.Asset.Path.Split( '/' )[0].Equals( ".iup-temp", StringComparison.OrdinalIgnoreCase ) )
				throw new InvalidDataException( $"Reserved importer output path: {item.Asset.Path}" );
		workspace = new ImportWorkspace( assets );
	}

	public static ImportMergePlan Create( ImportPlan plan, string assets, CancellationToken cancel = default )
	{
		cancel.ThrowIfCancellationRequested();
		return new( plan, assets );
	}

	public void Prepare( IProgress<ImportProgress> progress, CancellationToken cancel, ExtractTextureChannel extract = null, ExtractTextureChannels extractChannels = null,
		Action<IReadOnlyList<NpotTextureRequest>, CancellationToken> resizeNpot = null )
	{
		if ( prepared != null ) throw new InvalidOperationException( "This import is already prepared." );
		prepared = UnityImport.PrepareFiles( original, Path.Combine( workspace.DirectoryPath, "output" ), Destination, CodeDestination, progress, cancel, extract, extractChannels, resizeNpot );
		progress?.Report( new( 1, "Comparing destination files…", "Checking conflicts" ) );
		foreach ( var file in prepared.Files ) Add( file, ImportTarget.Imported, false, cancel );
		foreach ( var file in prepared.CodeFiles ) Add( file, ImportTarget.Code, true, cancel );
	}

	/// <summary>One staged file's conflict row. Generated code defaults to Replace: it is importer output.</summary>
	void Add( string file, ImportTarget target, bool replace, CancellationToken cancel )
	{
		var staged = Path.GetRelativePath( prepared.Directory, file ).Replace( '\\', '/' );
		if ( !staged.EndsWith( ".iup", StringComparison.Ordinal ) ) throw new InvalidDataException( "Invalid staging file" );
		staged = staged[..^4];
		// Code files are staged under a "code/" subtree so one stage tree carries both roots.
		var path = target == ImportTarget.Code ? staged[UnityImport.CodeStagePrefix.Length..] : staged;
		var existing = HashFile( Target( target, path ), cancel );
		var incoming = HashFile( file, cancel );
		var conflict = existing != null && existing != incoming;
		Outputs.Add( new() { Path = path, Target = target, Staged = staged, ExistingHash = existing, Conflict = conflict, Replace = replace,
			Status = existing == null ? "New" : conflict ? "Different" : "Identical",
			Detail = conflict ? "Keeping this file retains its current content; it may differ from the rest of the incoming package." : "" } );
	}

	public ImportResult Commit( IProgress<ImportProgress> progress, CancellationToken cancel )
	{
		if ( prepared == null || committed ) throw new InvalidOperationException( "Prepare a new import before writing." );
		committed = true;
		// Recheck all reviewed files before the first write. Individual writes check again below.
		foreach ( var choice in Outputs )
			if ( HashFile( Target( choice.Target, choice.Path ), cancel ) != choice.ExistingHash ) throw new IOException( $"Destination changed since review: {choice.Path}. Review the import again." );
		var writes = Outputs.Where( c => c.ExistingHash == null || c.Conflict && c.Replace ).ToArray();
		var createdDirectories = new List<string>();
		try
		{
			for ( var i = 0; i < writes.Length; i++ )
			{
				cancel.ThrowIfCancellationRequested();
				var choice = writes[i];
				progress?.Report( new( (double)i / Math.Max( 1, writes.Length ), $"Writing {choice.Path}" ) );
				cancel.ThrowIfCancellationRequested();
				var target = Target( choice.Target, choice.Path );
				CreateOutputDirectories( Path.GetDirectoryName( target ), choice.Target == ImportTarget.Code ? CodeDestination : Destination, createdDirectories );
				// Staging is on the same filesystem. Rename a complete file; never leave a partial copy.
				ImportStorage.Retry( () =>
				{
					if ( HashFile( target, cancel ) != choice.ExistingHash ) throw new IOException( $"Destination changed while writing: {choice.Path}" );
					File.Move( Path.Combine( prepared.Directory, choice.Staged + ".iup" ), target, choice.ExistingHash != null );
				}, cancel );
			}
		}
		finally { RemoveEmptyOutputDirectories( createdDirectories ); }
		// Manifest orphans whose hash still matched are stale generated code. Delete them only after
		// every write succeeded, so a failure above leaves the previous tree exactly as it was.
		foreach ( var path in prepared.CodeDeletes )
		{
			try { if ( File.Exists( path ) ) File.Delete( path ); }
			catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
			{
				workspace.Warnings.Add( $"Stale generated code could not be removed: {path}. {ex.Message}" );
			}
		}
		var report = JsonNode.Parse( prepared.ReportJson );
		report["Destination"] = Destination;
		report["CodeDestination"] = CodeDestination;
		report["Files"] = JsonSerializer.SerializeToNode( Outputs.Where( c => c.Target == ImportTarget.Imported ).Select( c => c.Path ).ToArray() );
		report["CodeFiles"] = JsonSerializer.SerializeToNode( Outputs.Where( c => c.Target == ImportTarget.Code ).Select( c => c.Path ).ToArray() );
		report["Conflicts"] = JsonSerializer.SerializeToNode( Outputs.Where( c => c.Conflict ).Select( c => new { c.Path, c.Action } ).ToArray() );
		progress?.Report( new( 1, "Files imported" ) );
		return prepared with { Directory = Destination,
			Files = Outputs.Where( c => c.Target == ImportTarget.Imported ).Select( c => Target( c.Target, c.Path ) ).ToArray(),
			CodeFiles = Outputs.Where( c => c.Target == ImportTarget.Code ).Select( c => Target( c.Target, c.Path ) ).ToArray(),
			ReportJson = report.ToJsonString( new JsonSerializerOptions { WriteIndented = true } ), ChangedFiles = writes.Select( c => Target( c.Target, c.Path ) ).ToArray() };
	}

	void CreateOutputDirectories( string directory, string root, List<string> created )
	{
		var missing = new Stack<string>();
		while ( !Directory.Exists( directory ) && directory != null && directory.StartsWith( root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase ) )
		{
			missing.Push( directory );
			directory = Path.GetDirectoryName( directory );
		}
		foreach ( var path in missing )
		{
			UnityImport.CheckDirectory( path );
			if ( Directory.Exists( path ) ) continue;
			Directory.CreateDirectory( path );
			created.Add( path );
		}
	}

	void RemoveEmptyOutputDirectories( List<string> created )
	{
		// Only this run's new directories, deepest first. Never delete recursively or undo completed writes.
		foreach ( var path in created.AsEnumerable().Reverse() )
		{
			try
			{
				UnityImport.CheckDirectory( path );
				if ( Directory.Exists( path ) && !Directory.EnumerateFileSystemEntries( path ).Any() )
					ImportStorage.Retry( () => Directory.Delete( path, false ), CancellationToken.None );
			}
			catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
			{
				workspace.Warnings.Add( $"Empty output folder could not be removed: {path}. {ex.Message}" );
			}
		}
	}

	string Target( ImportTarget root, string path )
	{
		var safe = UnityArchive.SafePath( "Assets/" + path );
		var baseDirectory = root == ImportTarget.Code ? CodeDestination : Destination;
		if ( baseDirectory == null ) throw new InvalidDataException( $"Generated code has nowhere to go (no .sbproj and Code folder beside Assets): {path}" );
		// The compiler skips these folders, so a generated file placed there would silently never build.
		if ( root == ImportTarget.Code && safe.Split( '/' ).Any( s => s.Equals( "editor", StringComparison.OrdinalIgnoreCase )
			|| s.Equals( "unittest", StringComparison.OrdinalIgnoreCase ) || s.Equals( "obj", StringComparison.OrdinalIgnoreCase ) ) )
			throw new InvalidDataException( $"Generated code cannot live in a folder the compiler skips: {path}" );
		var target = Path.GetFullPath( UnityImport.DiskPath( baseDirectory, safe ) );
		if ( !target.StartsWith( Path.GetFullPath( baseDirectory ) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase ) )
			throw new InvalidDataException( $"Invalid output path: {path}" );
		UnityImport.CheckDirectory( target );
		if ( Directory.Exists( target ) ) throw new IOException( $"A directory occupies the file destination: {path}" );
		return target;
	}

	/// <summary>The SHA-256 of a string's UTF-8 bytes, lowercase hex — the manifest's file identity.</summary>
	public static string HashText( string text )
	{
		using var hash = SHA256.Create();
		return Convert.ToHexString( hash.ComputeHash( Encoding.UTF8.GetBytes( text ?? "" ) ) ).ToLowerInvariant();
	}

	public static string HashFile( string path, CancellationToken cancel = default )
	{
		if ( !File.Exists( path ) ) return null;
		using var input = File.OpenRead( path );
		using var hash = IncrementalHash.CreateHash( HashAlgorithmName.SHA256 );
		var buffer = new byte[128 * 1024];
		int count;
		while ( (count = input.Read( buffer, 0, buffer.Length )) > 0 ) { cancel.ThrowIfCancellationRequested(); hash.AppendData( buffer, 0, count ); }
		return Convert.ToHexString( hash.GetHashAndReset() ).ToLowerInvariant();
	}

	public void Dispose() => workspace.Dispose();
}
