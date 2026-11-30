using System;
using System.Collections.Generic;
using System.Linq;

namespace ImportUnityPackage;

/// <summary>
/// Deterministic node-template table. S1 covers the five classes needed to prove parsing, reachability,
/// topological emission and uniform declaration; further slices add rows, not new dispatch machinery.
/// </summary>
public static class ShaderGraphNodeTable
{
	public delegate string Template( ShaderGraphEmitContext context, GraphNode node );

	static readonly Dictionary<string, Template> Templates = new( StringComparer.Ordinal )
	{
		["PropertyNode"] = ( context, node ) => context.PropertyExpression( node ),
		["Vector1Node"] = ( context, node ) => context.Format( node.Value ),
		["MultiplyNode"] = ( context, node ) => $"{context.Input( node, 0 )} * {context.Input( node, 1 )}",
		["AddNode"] = ( context, node ) => $"{context.Input( node, 0 )} + {context.Input( node, 1 )}",
		["BlockNode"] = ( context, node ) => context.Input( node, 0 )
	};

	public static bool TryGet( string nodeType, out Template template ) => Templates.TryGetValue( nodeType, out template );

	public static IReadOnlyList<string> SupportedTypes => Templates.Keys.OrderBy( key => key, StringComparer.Ordinal ).ToArray();
}
