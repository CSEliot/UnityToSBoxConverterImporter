using System;
using System.Collections.Generic;
using System.Linq;

namespace ImportUnityPackage;

/// <summary>
/// Deterministic node-template table. The S1 rows are kept byte-compatible; S2b adds the 25-row
/// census mapping (28 Unity types). Every key is the serialized Unity <c>m_Type</c> short name.
/// This is a NEW MAPPING from graph inputs, not a translation of Unity-compiled HLSL.
/// </summary>
public static class ShaderGraphNodeTable
{
	public delegate string Template( ShaderGraphEmitContext context, GraphNode node );

	static readonly Dictionary<string, Template> Templates = new( StringComparer.Ordinal )
	{
		// S1 rows (byte-compatible with s1.shadergraph).
		["PropertyNode"] = ( context, node ) => context.PropertyExpression( node ),
		["Vector1Node"] = ( context, node ) => context.HasInputEdge( node, 1 )
			? context.Input( node, new SlotId( 1 ) ) : context.Literal( node, 1 ),
		["MultiplyNode"] = ( context, node ) => $"{context.Input( node, new SlotId( 0 ) )} * {context.Input( node, new SlotId( 1 ) )}",
		["AddNode"] = ( context, node ) => $"{context.Input( node, new SlotId( 0 ) )} + {context.Input( node, new SlotId( 1 ) )}",
		["BlockNode"] = ( context, node ) => context.Input( node, new SlotId( 0 ) ),

		// S2b: pure pass-through and property/constant family.
		["RedirectNodeData"] = ( context, node ) => context.Input( node, new SlotId( 0 ) ),
		["Vector2Node"] = ( context, node ) => context.VectorInput( node, 1, 2 ),
		["Vector3Node"] = ( context, node ) => context.VectorInput( node, 1, 2, 3 ),
		["ColorNode"] = ( context, node ) => context.ColorLiteral( node ),

		// S2b: scalar/vector math.
		["SubtractNode"] = ( context, node ) => $"{context.Input( node, new SlotId( 0 ) )} - {context.Input( node, new SlotId( 1 ) )}",
		["DivideNode"] = ( context, node ) => $"{context.Input( node, new SlotId( 0 ) )} / max( {context.Input( node, new SlotId( 1 ) )}, 1e-5 )",
		["PowerNode"] = ( context, node ) => $"pow( max( {context.Input( node, new SlotId( 0 ) )}, 0.0 ), {context.Input( node, new SlotId( 1 ) )} )",
		["SaturateNode"] = ( context, node ) => $"saturate( {context.Input( node, new SlotId( 0 ) )} )",
		["OneMinusNode"] = ( context, node ) => $"1.0 - {context.Input( node, new SlotId( 0 ) )}",
		["LerpNode"] = ( context, node ) =>
			$"lerp( {context.Input( node, new SlotId( 0 ) )}, {context.Input( node, new SlotId( 1 ) )}, saturate( {context.Input( node, new SlotId( 2 ) )} ) )",
		["RemapNode"] = ( context, node ) =>
		{
			var input = context.Input( node, new SlotId( 0 ) );
			var inMin = context.SlotComponent( node, 1, 0 );
			var inMax = context.SlotComponent( node, 1, 1 );
			var outMin = context.SlotComponent( node, 2, 0 );
			var outMax = context.SlotComponent( node, 2, 1 );
			return $"{outMin} + ( {input} - {inMin} ) * ( {outMax} - {outMin} ) / max( {inMax} - {inMin}, 1e-5 )";
		},
		["SineNode"] = ( context, node ) => $"sin( {context.Input( node, new SlotId( 0 ) )} )",

		// S2b: branch and comparison.
		["BranchNode"] = ( context, node ) =>
			$"( {context.Input( node, new SlotId( 0 ) )} ? {context.Input( node, new SlotId( 1 ) )} : {context.Input( node, new SlotId( 2 ) )} )",
		["ComparisonNode"] = ( context, node ) =>
			$"{context.Input( node, new SlotId( 0 ) )} {context.ComparisonOperator( node )} {context.Input( node, new SlotId( 1 ) )}",

		// S2b: multi-output nodes (per-output expressions are bound after emission).
		["SplitNode"] = ( context, node ) => context.Input( node, new SlotId( 0 ) ),
		["TimeNode"] = ( context, node ) => context.TimeOutput( node, new SlotId( 0 ) ),
		["SampleTexture2DNode"] = ( context, node ) =>
			$"{context.TextureNameForSample( node )}.Sample( {context.SamplerName}, {context.Input( node, new SlotId( 2 ) )} )",

		// S2b: coordinates, colour, position and normals.
		["UVNode"] = ( context, node ) => context.UvChannel( node ),
		["TilingAndOffsetNode"] = ( context, node ) =>
			$"{context.Input( node, new SlotId( 0 ) )} * {context.Input( node, new SlotId( 1 ) )} + {context.Input( node, new SlotId( 2 ) )}",
		["VertexColorNode"] = ( context, node ) => context.VertexColorExpression(),
		["PositionNode"] = ( context, node ) => context.PositionExpression( node ),
		["NormalVectorNode"] = ( context, node ) => $"normalize( {ShaderGraphEmitContext.NormalWorldExpression()} )",
		["NormalStrengthNode"] = ( context, node ) =>
		{
			var normal = context.Input( node, new SlotId( 0 ) );
			return $"normalize( float3( {normal}.xy * {context.Input( node, new SlotId( 1 ) )}, {normal}.z ) )";
		},
		["NormalBlendNode"] = ( context, node ) =>
		{
			var a = context.Input( node, new SlotId( 0 ) );
			var b = context.Input( node, new SlotId( 1 ) );
			return $"normalize( float3( ( {a}.xy + {b}.xy ) * 0.5, {a}.z * {b}.z ) )";
		},

		// S2b: value noise (function text injected into COMMON on demand).
		["NoiseNode"] = ( context, node ) =>
		{
			context.UseCommon( "SimpleNoise2D" );
			return $"SimpleNoise2D( {context.Input( node, new SlotId( 0 ) )}, {context.Input( node, new SlotId( 1 ) )} )";
		}
	};

	/// <summary>Fixed output types where inference from the expression would be ambiguous.</summary>
	static readonly Dictionary<string, string> OutputTypes = new( StringComparer.Ordinal )
	{
		["Vector2Node"] = "float2",
		["Vector3Node"] = "float3",
		["ColorNode"] = "float4",
		["VertexColorNode"] = "float4",
		["SampleTexture2DNode"] = "float4",
		["UVNode"] = "float2",
		["TilingAndOffsetNode"] = "float2",
		["PositionNode"] = "float3",
		["NormalVectorNode"] = "float3",
		["NormalStrengthNode"] = "float3",
		["NormalBlendNode"] = "float3",
		["ComparisonNode"] = "bool"
	};

	public static bool TryGet( string nodeType, out Template template ) => Templates.TryGetValue( nodeType, out template );

	public static string OutputType( string nodeType ) =>
		nodeType != null && OutputTypes.TryGetValue( nodeType, out var type ) ? type : null;

	public static IReadOnlyList<string> SupportedTypes => Templates.Keys.OrderBy( key => key, StringComparer.Ordinal ).ToArray();
}
