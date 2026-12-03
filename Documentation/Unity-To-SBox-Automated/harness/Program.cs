using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using ImportUnityPackage;

// Headless command-line front end for the Unity Importer Plus pipeline. This is the SAME driver
// the harness has always used (Editor/Core via UnityImport.Run + ImportOptions.Auto); it now has
// real argument parsing and two console-output modes. Verbose is the default and is byte-for-byte
// the legacy output, so every existing gate/baseline keeps working.
//   harness [--scenes] [--code] [-h|--human] <package.unitypackage|unity-project-dir> <assetsDirectory> [report.json]
//   harness [--folders A,B] <unity-project-dir> <assetsDirectory> [report.json]
//   harness --help
// NOTE: -h / --human means "Human-Readable" (reduced verbosity), NOT help; --help is the help switch.
internal static class Program
{
	// Exposed, tweakable knobs (task Stylistic Notes: named properties, never inline magic).
	internal static class CliSettings
	{
		public const string ScenesFlag = "--scenes";
		public const string CodeFlag = "--code";
		public const string FoldersFlag = "--folders";
		public const string FoldersPrefix = "--folders=";
		public const string ShaderGraphFlag = "--shadergraph";
		public const string ImportShadersFlag = "--import-shaders";
		public const string NoShaderGraphFlag = "--no-shadergraph";
		public const string SubgraphsFlag = "--subgraphs";
		public static readonly string[] HumanFlags = { "-h", "--human" };
		public static readonly string[] HelpFlags = { "--help" };
		public const string DefaultReportFile = "import-report.json";
		public const char FolderSeparator = ',';
		public const string AllFoldersAnswer = "*";
		public const string Usage = "usage: harness [--import-shaders] [--scenes] [--code] [-h|--human] [--folders A,B] <package.unitypackage|unity-project-dir> <assetsDirectory> [report.json]\n       harness --shadergraph <file.shadergraph> [--subgraphs <dir>] <outDir>";

		// Per-section output caps. int.MaxValue lists everything (the legacy/default behaviour);
		// the human values are small so the summary stays compact. Change any of these to tune output.
		public static int VerboseAssetLimit = int.MaxValue;
		public static int HumanAssetLimit = 0;          // human summary omits the per-asset listing
		public static int VerboseIssueLimit = int.MaxValue;
		public static int HumanIssueLimit = 3;          // human digest shows at most 3 detailed issues per section

		// Progress reporting is opt-in: the legacy harness used a silent Progress<T>, so both default
		// to false. Flip one to true to add progress lines without touching conversion code.
		public static bool VerboseProgress = false;
		public static bool HumanProgress = false;

		public static int Limit( Verbosity mode, bool asset ) => mode == Verbosity.Human
			? ( asset ? HumanAssetLimit : HumanIssueLimit )
			: ( asset ? VerboseAssetLimit : VerboseIssueLimit );

		public static bool Progress( Verbosity mode ) => mode == Verbosity.Human ? HumanProgress : VerboseProgress;
	}

	internal enum Verbosity { Verbose, Human }

	private sealed class Invocation
	{
		public bool Scenes;
		public bool Code;
		public Verbosity Verbosity = Verbosity.Verbose;
		public string Package;
		public string Assets;
		public string Report;
		public string RequestedFolders;
		public string ShaderGraph;
		public string SubgraphDirectory;
		public bool ImportShaders;
		public bool NoShaderGraph;
		public bool IsProject;
	}

	private static int Main( string[] args )
	{
		if ( args.Any( a => CliSettings.HelpFlags.Contains( a, StringComparer.Ordinal ) ) )
		{
			PrintHelp();
			return 0;
		}
		try
		{
			if ( !TryParse( args, out var cmd, out var error ) )
			{
				Console.Error.WriteLine( error );
				Console.Error.WriteLine( CliSettings.Usage );
				return 2;
			}
			return Run( cmd );
		}
		catch ( Exception ex ) when ( ex is ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException )
		{
			// Folder selection and project detection are user errors: a clean message, not a stack trace.
			Console.Error.WriteLine( $"error: {ex.Message}" );
			return 2;
		}
	}

	// Flags may appear in any order; the positional contract is unchanged. A DIRECTORY first
	// positional is a Unity project; a FILE remains a .unitypackage.
	private static bool TryParse( string[] args, out Invocation cmd, out string error )
	{
		cmd = new Invocation();
		error = null;
		var positional = new List<string>();
		for ( int i = 0; i < args.Length; i++ )
		{
			var a = args[i];
			if ( a == CliSettings.ShaderGraphFlag )
			{
				if ( ++i >= args.Length ) { error = "--shadergraph needs a .shadergraph file"; return false; }
				cmd.ShaderGraph = Path.GetFullPath( args[i] );
			}
			else if ( a == CliSettings.SubgraphsFlag )
			{
				if ( ++i >= args.Length ) { error = "--subgraphs needs a directory"; return false; }
				cmd.SubgraphDirectory = Path.GetFullPath( args[i] );
			}
			else if ( a == CliSettings.ScenesFlag ) cmd.Scenes = true;
			else if ( a == CliSettings.CodeFlag ) cmd.Code = true;
			else if ( a == CliSettings.ImportShadersFlag ) cmd.ImportShaders = true;
			else if ( a == CliSettings.NoShaderGraphFlag ) cmd.NoShaderGraph = true;
			else if ( CliSettings.HumanFlags.Contains( a, StringComparer.Ordinal ) ) cmd.Verbosity = Verbosity.Human;
			else if ( a.StartsWith( CliSettings.FoldersPrefix, StringComparison.Ordinal ) ) cmd.RequestedFolders = a[CliSettings.FoldersPrefix.Length..];
			else if ( a == CliSettings.FoldersFlag )
			{
				if ( ++i >= args.Length ) { error = "--folders needs a comma-separated list of Assets subfolders"; return false; }
				cmd.RequestedFolders = args[i];
			}
			else if ( a.Length > 1 && a[0] == '-' ) { error = $"unknown option: {a}"; return false; }
			else positional.Add( a );
		}
		var graphMode = cmd.ShaderGraph != null;
		var minimum = graphMode ? 1 : 2;
		var maximum = graphMode ? 1 : 3;
		if ( positional.Count < minimum || positional.Count > maximum )
		{
			error = graphMode ? "expected <outDir> after --shadergraph <file>" : "expected <package.unitypackage|unity-project-dir> <assetsDirectory> [report.json]";
			return false;
		}
		cmd.Package = graphMode ? cmd.ShaderGraph : Path.GetFullPath( positional[0] );
		cmd.IsProject = !graphMode && Directory.Exists( cmd.Package );
		if ( !cmd.IsProject && cmd.RequestedFolders != null )
		{
			error = "--folders applies only to a Unity project directory";
			return false;
		}
		cmd.Assets = Path.GetFullPath( positional[graphMode ? 0 : 1] );
		cmd.Report = !graphMode && positional.Count == 3 ? positional[2] : CliSettings.DefaultReportFile;
		return true;
	}

	/// <summary>Interactive numbered prompt on a terminal; --folders for scripts/LLMs and piped stdin.</summary>
	private static string[] SelectFolders( string project, string requested )
	{
		var available = UnityProjectFolders.ListAssetFolders( project );
		if ( !string.IsNullOrWhiteSpace( requested ) && requested.Trim() != CliSettings.AllFoldersAnswer )
		{
			var wanted = requested.Split( CliSettings.FolderSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
			var unknown = wanted.Where( f => !available.Contains( f, StringComparer.OrdinalIgnoreCase ) ).ToArray();
			if ( unknown.Length > 0 ) throw new ArgumentException( $"Unknown Assets/ subfolder(s): {string.Join( ", ", unknown )}. Available: {string.Join( ", ", available )}" );
			return wanted;
		}
		if ( Console.IsInputRedirected || available.Length == 0 )
		{
			Console.WriteLine( $"Assets/ subfolders: {(available.Length == 0 ? "(none)" : string.Join( ", ", available ))} (all selected)" );
			return available;
		}
		Console.WriteLine( "Which Assets/ subfolders should be imported?" );
		for ( int i = 0; i < available.Length; i++ ) Console.WriteLine( $"  {i + 1}. {available[i]}" );
		Console.Write( "Enter numbers (comma-separated; Enter = all, * = all): " );
		var answer = Console.ReadLine();
		if ( string.IsNullOrWhiteSpace( answer ) || answer.Trim() == CliSettings.AllFoldersAnswer ) return available;
		var chosen = new List<string>();
		foreach ( var token in answer.Split( CliSettings.FolderSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) )
		{
			if ( !int.TryParse( token, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) || number < 1 || number > available.Length )
				throw new ArgumentException( $"Invalid folder number: {token}" );
			var folder = available[number - 1];
			if ( !chosen.Contains( folder, StringComparer.OrdinalIgnoreCase ) ) chosen.Add( folder );
		}
		return chosen.ToArray();
	}

	private static int Run( Invocation cmd )
	{
		if ( cmd.ShaderGraph != null ) return RunShaderGraph( cmd );
		// Shader conversion is opt-in: --import-shaders enables it; every other run (including the
		// compatibility --no-shadergraph) leaves it off, so no generated shader is written and graph
		// materials keep their hand-written material routes.
		if ( cmd.ImportShaders ) ShaderGraphSettings.Enable(); else ShaderGraphSettings.Disable();
		Directory.CreateDirectory( cmd.Assets );
		var channelsScript = Path.Combine( AppContext.BaseDirectory, "channels.py" );
		// Portable launcher: py -3 on Windows, python3 elsewhere (unchanged from the harness).
		var python = OperatingSystem.IsWindows() ? "py" : "python3";

		// Stand-in for Editor/TextureChannels.cs, which needs the engine's Bitmap: one Pillow call per request.
		void Extract( IReadOnlyList<TextureChannelRequest> requests, CancellationToken cancel )
		{
			foreach ( var r in requests )
			{
				var psi = new ProcessStartInfo( python ) { RedirectStandardError = true };
				if ( OperatingSystem.IsWindows() ) psi.ArgumentList.Add( "-3" );
				foreach ( var a in new[] { channelsScript, r.Source, r.Destination, r.Channel.ToString(), r.Scale.ToString( CultureInfo.InvariantCulture ), r.Invert ? "1" : "0" } ) psi.ArgumentList.Add( a );
				using var p = Process.Start( psi );
				var err = p.StandardError.ReadToEnd();
				p.WaitForExit();
				if ( p.ExitCode != 0 ) throw new InvalidDataException( $"channel extraction failed for {r.Source}: {err}" );
			}
		}

		void ResizeNpot( IReadOnlyList<NpotTextureRequest> requests, CancellationToken cancel )
		{
			cancel.ThrowIfCancellationRequested();
			var psi = new ProcessStartInfo( python ) { RedirectStandardError = true };
			if ( OperatingSystem.IsWindows() ) psi.ArgumentList.Add( "-3" );
			foreach ( var a in new[] { channelsScript, "--resize", JsonSerializer.Serialize( requests ) } ) psi.ArgumentList.Add( a );
			using var p = Process.Start( psi );
			var err = p.StandardError.ReadToEnd();
			p.WaitForExit();
			if ( p.ExitCode != 0 ) throw new InvalidDataException( $"NPOT resize failed: {err}" );
		}

		var progress = new Progress<ImportProgress>( _ => { if ( CliSettings.Progress( cmd.Verbosity ) ) Console.WriteLine( "  importing..." ); } );
		UnityArchive archive;
		if ( cmd.IsProject )
		{
			var folders = SelectFolders( cmd.Package, cmd.RequestedFolders );
			Console.WriteLine( $"unity project: {cmd.Package}" );
			Console.WriteLine( $"selected folders: {(folders.Length == 0 ? "(none)" : string.Join( ", ", folders ))}" );
			archive = UnityArchive.ReadDirectory( cmd.Package, progress, CancellationToken.None, cmd.Assets, folders );
		}
		else archive = UnityArchive.Read( cmd.Package, progress, CancellationToken.None, cmd.Assets );
		using ( archive )
		{
			var result = UnityImport.Run( archive, cmd.Assets, ImportOptions.Auto( scenes: cmd.Scenes, code: cmd.Code ), progress, CancellationToken.None, extractChannels: Extract, resizeNpot: ResizeNpot );

			PrintReport( archive, result, cmd.Verbosity, cmd.Report );

			// The report path and bytes are identical in both modes; only the console text differs.
			File.WriteAllText( cmd.Report, result.ReportJson );
			return result.Unresolved.Length == 0 ? 0 : 1;
		}
	}

	private static int RunShaderGraph( Invocation cmd )
	{
		var text = File.ReadAllText( cmd.ShaderGraph );
		var resolver = cmd.SubgraphDirectory == null ? null : new ShaderGraphSubgraphResolver( cmd.SubgraphDirectory );
		var converted = UnityShaderGraphConverter.Convert( text, Path.GetFileName( cmd.ShaderGraph ), resolver );
		var name = Path.GetFileNameWithoutExtension( cmd.ShaderGraph );
		var encoder = new UTF8Encoding( false );
		// A parse-error conversion must never leave a generated shader on disk.
		if ( converted.Diagnostics.Any( d => d.Code == "sg-parse-error" ) ) return 2;
		Directory.CreateDirectory( cmd.Assets );
		File.WriteAllText( Path.Combine( cmd.Assets, name + ".shader" ), converted.ShaderText, encoder );
		// JsonSerializer uses the platform newline; golden files and generated shaders are LF.
		var diagnostics = JsonSerializer.Serialize( converted.Diagnostics, new JsonSerializerOptions { WriteIndented = true } ).Replace( "\r\n", "\n" );
		File.WriteAllText( Path.Combine( cmd.Assets, name + ".diagnostics.json" ), diagnostics, encoder );
		var manifest = JsonSerializer.Serialize( converted.Parameters, new JsonSerializerOptions { WriteIndented = true } ).Replace( "\r\n", "\n" );
		File.WriteAllText( Path.Combine( cmd.Assets, name + ".manifest.json" ), manifest, encoder );
		Console.WriteLine( converted.ShaderText );
		Console.WriteLine( diagnostics );
		// Only non-zero inlining adds a line: graph-free s1/s2 stdout stays byte-identical.
		if ( converted.InlinedSubgraphCount > 0 )
			Console.WriteLine( $"inlined subgraphs: {converted.InlinedSubgraphCount.ToString( CultureInfo.InvariantCulture )}" );
		return 0;
	}

	// One formatting routine for both modes: the mode only selects the exposed caps above (DRY).
	private static void PrintReport( UnityArchive archive, ImportResult result, Verbosity mode, string reportPath )
	{
		Console.WriteLine( $"archive assets: {archive.Assets.Count}" );
		foreach ( var a in archive.Assets.OrderBy( a => a.Path ).Take( CliSettings.Limit( mode, asset: true ) ) )
			Console.WriteLine( $"  {a.Kind,-12} {a.Path}" );

		Console.WriteLine( $"assets={result.AssetCount} converted={result.ConvertedCount} files={result.Files.Length} changed={result.ChangedFiles.Length}" );

		if ( mode == Verbosity.Human )
		{
			// Compact digest: counts per category, then unresolved issues grouped by code.
			Console.WriteLine( $"issues: unresolved={result.Unresolved.Length} warnings={result.Warnings.Length} info={result.Information.Length}" );
			foreach ( var g in result.Unresolved.GroupBy( i => i.Code ).OrderByDescending( g => g.Count() ).ThenBy( g => g.Key ) )
				Console.WriteLine( $"  {g.Key}: {g.Count()}" );
		}

		var issueLimit = CliSettings.Limit( mode, asset: false );
		foreach ( var i in result.Unresolved.Take( issueLimit ) ) Console.WriteLine( $"UNRESOLVED {i.Severity} {i.Code} {i.Asset}: {i.Message}" );
		foreach ( var w in result.Warnings.Take( issueLimit ) ) Console.WriteLine( $"WARN {w}" );
		foreach ( var i in result.Information.Take( issueLimit ) ) Console.WriteLine( $"INFO {i}" );
		if ( mode == Verbosity.Human && ( result.Unresolved.Length > issueLimit || result.Warnings.Length > issueLimit || result.Information.Length > issueLimit ) )
			Console.WriteLine( $"  (details truncated; full list in {reportPath})" );
	}

	private static void PrintHelp()
	{
		Console.WriteLine( "Unity Importer Plus - headless command-line importer" );
		Console.WriteLine();
		Console.WriteLine( CliSettings.Usage );
		Console.WriteLine();
		Console.WriteLine( "Arguments:" );
		Console.WriteLine( "  <package.unitypackage>  Unity package file to import (legacy mode)" );
		Console.WriteLine( "   OR <project-dir>        Unity project directory (Assets/ + ProjectSettings/); prompts for Assets/ subfolders" );
		Console.WriteLine( "  <assetsDirectory>       Output assets root (required; created if missing)" );
		Console.WriteLine( "  [report.json]           Report path (default: " + CliSettings.DefaultReportFile + " in the current directory)" );
		Console.WriteLine( "Options:" );
		Console.WriteLine( "  --scenes                 Also convert Unity scenes" );
		Console.WriteLine( "  --code                   Also convert Unity runtime scripts to generated components (default: off)" );
		Console.WriteLine( "  --import-shaders         Opt in to Shader Graph conversion (default: off; graph materials keep hand-written routes)" );
		Console.WriteLine( "  --no-shadergraph         Explicitly disable Shader Graph conversion (kept for compatibility; same as the default)" );
		Console.WriteLine( "  --folders A,B            Import only these immediate Assets/ subfolders (non-interactive; '*' = all)" );
		Console.WriteLine( "  -h, --human              Human-Readable output: reduced verbosity (NOT help)" );
		Console.WriteLine( "  --shadergraph <file>     Convert a Unity .shadergraph to VFX .shader (S1; <outDir> is the 2nd positional)" );
		Console.WriteLine( "  --subgraphs <dir>        Resolve *.shadersubgraph GUIDs under <dir> and inline them" );
		Console.WriteLine( "  --help                   Show this help" );
		Console.WriteLine();
		Console.WriteLine( "Output is verbose by default; -h/--human prints counts plus a compact issue digest." );
		Console.WriteLine( "Exit code: 0 on success, 1 when the report has unresolved issues, 2 on bad arguments." );
	}
}
