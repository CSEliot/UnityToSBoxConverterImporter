using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ImportUnityPackage;

public sealed record ShaderGraphDiagnostic( string Code, string NodeId, string NodeType, string Message );
public sealed record GraphProperty( string Id, string Name, string Reference, string Type, double Default );
public sealed record GraphSlot( string Id, int SlotId, int SlotType, string OutputName, double DefaultValue );
public sealed record GraphNode( string Id, string Type, string Name, IReadOnlyList<GraphSlot> Slots, string PropertyId, double Value, string Descriptor );
public sealed record GraphEdge( string FromNode, int FromSlot, string ToNode, int ToSlot );
public sealed record GraphModel( IReadOnlyList<GraphProperty> Properties, IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges, IReadOnlyList<GraphNode> ActiveBlocks )
{
	public GraphNode Node( string id ) => Nodes.FirstOrDefault( n => n.Id == id );
	public GraphProperty Property( string id ) => Properties.FirstOrDefault( p => p.Id == id );
}

/// <summary>Builds the typed DAG from the parsed object index; missing references become diagnostics.</summary>
public static class ShaderGraphModelBuilder
{
	public static GraphModel Build( ShaderGraphDocument doc, ICollection<ShaderGraphDiagnostic> diagnostics )
	{
		if ( doc.Graph.ValueKind != JsonValueKind.Object ) throw new InvalidDataException( "sg-parse-error: no GraphData object in Shader Graph." );
		var graph = doc.Graph;

		var properties = new List<GraphProperty>();
		foreach ( var reference in ShaderGraphDocument.Refs( graph, "m_Properties" ) )
		{
			var id = ShaderGraphDocument.Id( reference );
			if ( !doc.TryGet( id, out var obj ) )
			{
				diagnostics.Add( new( "sg-unresolved-input", id, "ShaderProperty", "Property object is missing from the graph file." ) );
				continue;
			}
			var referenceName = ShaderGraphDocument.String( obj, "m_OverrideReferenceName" );
			if ( referenceName.Length == 0 ) referenceName = ShaderGraphDocument.String( obj, "m_DefaultReferenceName" );
			properties.Add( new( id, ShaderGraphDocument.String( obj, "m_Name" ), referenceName,
				ShaderGraphDocument.ShortType( obj ), ShaderGraphDocument.Number( obj, "m_Value" ) ) );
		}

		var nodes = new List<GraphNode>();
		foreach ( var reference in ShaderGraphDocument.Refs( graph, "m_Nodes" ) )
		{
			var id = ShaderGraphDocument.Id( reference );
			if ( !doc.TryGet( id, out var obj ) )
			{
				diagnostics.Add( new( "sg-unresolved-input", id, "Node", "Node object is missing from the graph file." ) );
				continue;
			}
			var slots = new List<GraphSlot>();
			foreach ( var slotRef in ShaderGraphDocument.Refs( obj, "m_Slots" ) )
			{
				var slotId = ShaderGraphDocument.Id( slotRef );
				if ( !doc.TryGet( slotId, out var slot ) ) continue;
				slots.Add( new( slotId, (int)ShaderGraphDocument.Number( slot, "m_Id" ), (int)ShaderGraphDocument.Number( slot, "m_SlotType" ),
					ShaderGraphDocument.String( slot, "m_ShaderOutputName" ), ShaderGraphDocument.Number( slot, "m_DefaultValue" ) ) );
			}
			nodes.Add( new( id, ShaderGraphDocument.ShortType( obj ), ShaderGraphDocument.String( obj, "m_Name" ), slots,
				ShaderGraphDocument.Id( ShaderGraphDocument.Child( obj, "m_Property" ) ), ShaderGraphDocument.Number( obj, "m_Value" ),
				ShaderGraphDocument.String( obj, "m_SerializedDescriptor" ) ) );
		}
		if ( nodes.Count > ShaderGraphSettings.MaxNodesPerGraph )
			throw new InvalidDataException( $"sg-graph-too-large: {nodes.Count} nodes exceed the {ShaderGraphSettings.MaxNodesPerGraph} node limit." );

		var edges = new List<GraphEdge>();
		var edgeIndex = 0;
		foreach ( var reference in ShaderGraphDocument.Refs( graph, "m_Edges" ) )
		{
			var from = ShaderGraphDocument.Child( reference, "m_OutputSlot" );
			var to = ShaderGraphDocument.Child( reference, "m_InputSlot" );
			var fromId = ShaderGraphDocument.Id( ShaderGraphDocument.Child( from, "m_Node" ) );
			var toId = ShaderGraphDocument.Id( ShaderGraphDocument.Child( to, "m_Node" ) );
			var missing = !doc.ByObjectId.ContainsKey( fromId ) ? fromId : !doc.ByObjectId.ContainsKey( toId ) ? toId : null;
			if ( missing != null )
			{
				// Never let a dead endpoint quietly turn into a slot default / all-zero output.
				diagnostics.Add( new( "sg-unresolved-input", missing, "GraphEdge",
					$"Edge {edgeIndex} ({fromId}:{ShaderGraphDocument.Number( from, "m_SlotId" )} -> {toId}:{ShaderGraphDocument.Number( to, "m_SlotId" )}) references missing node id '{missing}'; edge was skipped and a stub may be emitted." ) );
				edgeIndex++;
				continue;
			}
			edges.Add( new( fromId, (int)ShaderGraphDocument.Number( from, "m_SlotId" ), toId, (int)ShaderGraphDocument.Number( to, "m_SlotId" ) ) );
			edgeIndex++;
		}

		var model = new GraphModel( properties, nodes, edges, Array.Empty<GraphNode>() );
		var blocks = new List<GraphNode>();
		foreach ( var contextName in new[] { "m_VertexContext", "m_FragmentContext" } )
		{
			var context = ShaderGraphDocument.Child( graph, contextName );
			foreach ( var reference in ShaderGraphDocument.Refs( context, "m_Blocks" ) )
			{
				var node = model.Node( ShaderGraphDocument.Id( reference ) );
				if ( node != null ) blocks.Add( node );
				else diagnostics.Add( new( "sg-unresolved-input", ShaderGraphDocument.Id( reference ), "BlockNode", "Active block node is missing from the graph file." ) );
			}
		}
		return model with { ActiveBlocks = blocks };
	}
}

/// <summary>SSA emission state: declarations, HLSL lines, and node-id to temp lookup.</summary>
public sealed class ShaderGraphEmitContext
{
	readonly GraphModel model;
	readonly ICollection<ShaderGraphDiagnostic> diagnostics;
	readonly Dictionary<(string Node, int Slot), string> temps = new();
	readonly Dictionary<string, string> nodeTemps = new( StringComparer.Ordinal );
	readonly HashSet<string> emitted = new( StringComparer.Ordinal );
	readonly HashSet<string> visiting = new( StringComparer.Ordinal );
	readonly HashSet<string> declared = new( StringComparer.Ordinal );
	readonly List<string> declarations = new();
	readonly List<string> lines = new();

	public ShaderGraphEmitContext( GraphModel model, ICollection<ShaderGraphDiagnostic> diagnostics )
	{
		this.model = model;
		this.diagnostics = diagnostics;
	}

	public IReadOnlyList<string> Declarations => declarations;
	public IReadOnlyList<string> Lines => lines;
	public int TempCount => emitted.Count;
	public GraphModel Model => model;

	public string Format( double value ) => value.ToString( ShaderGraphSettings.NumericFormat, CultureInfo.InvariantCulture );

	public string Input( GraphNode node, int slotIndex )
	{
		if ( node == null || slotIndex < 0 || slotIndex >= node.Slots.Count ) return Format( 0 );
		var slot = node.Slots[slotIndex];
		var edge = model.Edges.FirstOrDefault( e => e.ToNode == node.Id && e.ToSlot == slot.SlotId );
		if ( edge == null ) return Format( slot.DefaultValue );
		var upstream = model.Node( edge.FromNode );
		if ( upstream == null )
		{
			diagnostics.Add( new( "sg-unresolved-input", node.Id, node.Type, $"Input {slot.SlotId} references missing node {edge.FromNode}." ) );
			return Format( 0 );
		}
		return Emit( upstream );
	}

	public string Emit( GraphNode node )
	{
		if ( nodeTemps.TryGetValue( node.Id, out var existing ) ) return existing;
		if ( visiting.Contains( node.Id ) )
		{
			diagnostics.Add( new( "sg-unresolved-input", node.Id, node.Type, "Cycle detected; a stub value was emitted." ) );
			return Format( 0 );
		}
		visiting.Add( node.Id );
		string expression;
		if ( ShaderGraphNodeTable.TryGet( node.Type, out var template ) ) expression = template( this, node );
		else
		{
			diagnostics.Add( new( "sg-unsupported-node", node.Id, node.Type, $"Node type '{node.Type}' is not supported at S1; a stub value was emitted." ) );
			expression = Format( 0 );
		}
		visiting.Remove( node.Id );

		var temp = "t" + emitted.Count.ToString( CultureInfo.InvariantCulture );
		lines.Add( $"{ShaderGraphSettings.DefaultPrecision} {temp} = {expression};" );
		emitted.Add( node.Id );
		nodeTemps[node.Id] = temp;
		foreach ( var slot in node.Slots.Where( s => s.SlotType == 1 ) ) temps[( node.Id, slot.SlotId )] = temp;
		return temp;
	}

	public string PropertyExpression( GraphNode node )
	{
		var property = model.Property( node.PropertyId );
		if ( property == null )
		{
			diagnostics.Add( new( "sg-unresolved-input", node.Id, node.Type, $"Property {node.PropertyId} is missing from the graph file." ) );
			return Format( 0 );
		}
		return Uniform( property );
	}

	string Uniform( GraphProperty property )
	{
		var name = ShaderGraphSettings.UniformPrefix + "fl" + Pascal( property.Reference );
		if ( declared.Add( name ) )
			declarations.Add( $"{ShaderGraphSettings.DefaultPrecision} {name} < Default( {Format( property.Default )} ); UiGroup( \"ShaderGraph,{( declared.Count * 10 ).ToString( CultureInfo.InvariantCulture )}\" ); >;" );
		return name;
	}

	static string Pascal( string reference )
	{
		var chars = ( reference ?? string.Empty ).Where( char.IsLetterOrDigit ).ToArray();
		if ( chars.Length == 0 ) return "Property";
		return char.ToUpperInvariant( chars[0] ) + new string( chars.Skip( 1 ).ToArray() );
	}
}
