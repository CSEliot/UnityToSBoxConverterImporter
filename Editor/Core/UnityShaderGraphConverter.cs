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
	public static ConvertedGraph Convert( string text, string sourceName = "ShaderGraph", ShaderGraphSubgraphResolver subgraphs = null )
	{
		if ( string.IsNullOrWhiteSpace( sourceName ) ) sourceName = "ShaderGraph";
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
		var context = new ShaderGraphEmitContext( model, diagnostics, manifest );
		var emitted = ShaderGraphEmitter.Emit( sourceName, document.Count, model.Properties.Count,
			model, context, manifest, diagnostics );

		if ( ShaderGraphSettings.UnsupportedPolicy == ShaderGraphUnsupportedPolicy.Fail && diagnostics.Count > 0 )
			throw new InvalidDataException( "sg-conversion-skipped: unsupported Shader Graph content under the Fail policy." );
		// Never hand back shader text for a parse-error conversion, even if a caller changes the policy.
		if ( diagnostics.Any( d => string.Equals( d.Code, "sg-parse-error", StringComparison.Ordinal ) ) )
			return new( string.Empty, diagnostics.ToArray(), 0, document.Count, model.Properties.Count, manifest.Parameters.ToArray(), inlined, manifest.ByReference );

		return new( emitted.Text, diagnostics.ToArray(), context.TempCount, document.Count,
			model.Properties.Count, manifest.Parameters.ToArray(), inlined, manifest.ByReference );
	}
}
