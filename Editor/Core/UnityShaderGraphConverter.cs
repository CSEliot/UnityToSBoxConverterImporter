using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ImportUnityPackage;

public sealed record ConvertedGraph( string ShaderText, IReadOnlyList<ShaderGraphDiagnostic> Diagnostics,
	int NodesEmitted, int ObjectCount, int PropertyCount, IReadOnlyList<GraphParameter> Parameters,
	int InlinedSubgraphCount = 0, IReadOnlyDictionary<string, GraphParameter> ParametersByReference = null );

/// <summary>
/// Engine-free façade for the deterministic Unity .shadergraph -> s&box VFX .shader conversion.
/// This is a NEW MAPPING from the graph inputs, not a translation of Unity-compiled HLSL.
/// </summary>
public static class UnityShaderGraphConverter
{
	/// <summary>
	/// Graphs whose .vmat route stays on a hand-written port until the generated shader is proven on real
	/// content. Water is the only graph SKIPPED here (its visible plane must keep the authored
	/// water_surface palette, so zero vmats would bind a generated water shader); glass keeps its own vmat
	/// route inside UnityMaterial. The list is ordinal and developer-tweakable, not a silent fallback.
	/// </summary>
	static readonly HashSet<string> HandPortGraphs = new( StringComparer.OrdinalIgnoreCase )
	{
		"water.shadergraph"
	};

	/// <summary>
	/// Graphs whose surface is self-lit (particles-unlit, sky dome/box, clouds, aurora). They are emitted
	/// with an unlit PS; running them through ShadingModelStandard was the degenerate-lighting source.
	/// Matched by file-name token so a renamed copy still classifies the same way.
	/// </summary>
	static readonly string[] UnlitGraphTokens =
	{
		"particlesunlit", "skydome", "skybox", "clouds", "aurora"
	};

	public static bool IsHandPortGraph( string sourceName ) =>
		HandPortGraphs.Contains( Path.GetFileName( sourceName ?? string.Empty ) );

	/// <summary>True when the graph's output is a colour, not a lit surface description.</summary>
	public static bool IsUnlitGraph( string sourceName )
	{
		var name = Path.GetFileName( sourceName ?? string.Empty ).ToLowerInvariant();
		return UnlitGraphTokens.Any( token => name.Contains( token, StringComparison.Ordinal ) );
	}

	public static ConvertedGraph Convert( string text, string sourceName = "ShaderGraph", ShaderGraphSubgraphResolver subgraphs = null )
	{
		if ( string.IsNullOrWhiteSpace( sourceName ) ) sourceName = "ShaderGraph";
		// A hand-port graph is not converted: reporting it once is better than generating a shader no .vmat
		// binds (the dead water_sg.shader) or shipping a palette the material must not use.
		if ( IsHandPortGraph( sourceName ) )
			throw new InvalidDataException(
				$"a hand-written material port owns this graph, so no generated shader is written and every material of it keeps the hand-written route ({string.Join( ", ", HandPortGraphs )})" );
		var document = ShaderGraphDocument.Parse( text );
		var diagnostics = new List<ShaderGraphDiagnostic>();
		var model = ShaderGraphModelBuilder.Build( document, diagnostics );
		var inlined = 0;
		if ( subgraphs != null )
		{
			diagnostics.AddRange( subgraphs.CatalogDiagnostics );
			var result = ShaderGraphSubgraphInliner.Inline( model, document, subgraphs, diagnostics );
			model = result.Model;
			inlined = result.InlinedSubgraphCount;
		}
		var manifest = new ShaderGraphManifest( model.Properties );
		// One line per graph, not one per node: a graph with a wind chain otherwise reports the same
		// script global dozens of times. The manifest skipped these properties, so the report is the
		// only place a reader learns the graph depended on a Unity-side value.
		var scriptGlobals = ShaderGraphPipelineGlobals.Describe( model.Properties.Select( property => property.Reference ) );
		if ( scriptGlobals.Length > 0 )
			diagnostics.Add( new( "sg-pipeline-global", string.Empty, "ShaderProperty", scriptGlobals ) );
		var context = new ShaderGraphEmitContext( model, diagnostics, manifest );
		// Header count = parameter declarations actually emitted (script globals declare nothing), so
		// the artifact states what it contains instead of the raw graph property count.
		var emitted = ShaderGraphEmitter.Emit( sourceName, document.Count, manifest.Parameters.Count,
			model, context, manifest, diagnostics, IsUnlitGraph( sourceName ) );

		if ( ShaderGraphSettings.UnsupportedPolicy == ShaderGraphUnsupportedPolicy.Fail && diagnostics.Count > 0 )
			throw new InvalidDataException( "sg-conversion-skipped: unsupported Shader Graph content under the Fail policy." );
		// Never hand back shader text for a parse-error conversion, even if a caller changes the policy.
		if ( diagnostics.Any( d => string.Equals( d.Code, "sg-parse-error", StringComparison.Ordinal ) ) )
			return new( string.Empty, diagnostics.ToArray(), 0, document.Count, model.Properties.Count, manifest.Parameters.ToArray(), inlined, manifest.ByReference );

		return new( emitted.Text, diagnostics.ToArray(), context.TempCount, document.Count,
			model.Properties.Count, manifest.Parameters.ToArray(), inlined, manifest.ByReference );
	}
}
