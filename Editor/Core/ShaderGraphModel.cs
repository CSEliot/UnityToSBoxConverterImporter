using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ImportUnityPackage;

public sealed record ShaderGraphDiagnostic( string Code, string NodeId, string NodeType, string Message );

/// <summary>A serialized slot m_Id, distinct from the slot's position in m_Slots (they differ in real graphs).</summary>
public readonly record struct SlotId( int Value );

public sealed record GraphProperty( string Id, string Name, string Reference, string Type, double Default,
	IReadOnlyList<double> Components, double RangeMin, double RangeMax, bool HasRange, int FloatType, bool IsTexture );

/// <summary>
/// One serialized slot. <see cref="HasUvChannel"/> is true only for Unity's UVMaterialSlot, which is
/// the only slot type that serializes m_Channel; an unconnected UV slot must resolve to the mesh UV
/// interpolant, never to its serialized (0,0) literal. DefaultComponents keeps m_DefaultValue, which
/// carries a node's semantic default (e.g. Divide/Power B = 1) that Unity does not copy into m_Value.
/// </summary>
public sealed record GraphSlot( string Id, int SlotId, int SlotType, string OutputName,
	double DefaultValue, double Value, IReadOnlyList<double> ValueComponents,
	bool HasUvChannel = false, int Channel = 0, IReadOnlyList<double> DefaultComponents = null );

public sealed record GraphNode( string Id, string Type, string Name, IReadOnlyList<GraphSlot> Slots,
	string PropertyId, double Value, string Descriptor, int ComparisonType, int OutputChannel, int Space,
	IReadOnlyList<double> Color );
public sealed record GraphEdge( string FromNode, int FromSlot, string ToNode, int ToSlot );
public sealed record GraphModel( IReadOnlyList<GraphProperty> Properties, IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges, IReadOnlyList<GraphNode> ActiveBlocks, int RenderFace = 0 )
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
			var type = ShaderGraphDocument.ShortType( obj );
			var components = Components( obj, "m_Value", 4 );
			var range = ShaderGraphDocument.Child( obj, "m_RangeValues" );
			var min = ShaderGraphDocument.Number( range, "x" );
			var max = ShaderGraphDocument.Number( range, "y" );
			var valueElement = ShaderGraphDocument.Child( obj, "m_Value" );
			var scalar = valueElement.ValueKind == JsonValueKind.True ? 1.0
				: valueElement.ValueKind == JsonValueKind.False ? 0.0
				: ShaderGraphDocument.Number( obj, "m_Value" );
			if ( components.Count == 0 && type == "BooleanShaderProperty" ) components = new[] { scalar };
			properties.Add( new( id, ShaderGraphDocument.String( obj, "m_Name" ), referenceName, type,
				components.Count > 0 ? components[0] : scalar, components,
				min, max, range.ValueKind == JsonValueKind.Object && max > min,
				(int)ShaderGraphDocument.Number( obj, "m_FloatType" ), type.Contains( "Texture", StringComparison.Ordinal ) ) );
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
				var valueComponents = Components( slot, "m_Value", 4 );
				var defaultComponents = Components( slot, "m_DefaultValue", 4 );
				// UVMaterialSlot is the only slot type that serializes m_Channel; it is what identifies a
				// UV input, whose unconnected default is the mesh UV rather than the (0,0) literal.
				var hasChannel = slot.TryGetProperty( "m_Channel", out var channelElement )
					&& channelElement.ValueKind == JsonValueKind.Number;
				slots.Add( new( slotId, (int)ShaderGraphDocument.Number( slot, "m_Id" ), (int)ShaderGraphDocument.Number( slot, "m_SlotType" ),
					ShaderGraphDocument.String( slot, "m_ShaderOutputName" ), ShaderGraphDocument.Number( slot, "m_DefaultValue" ),
					ShaderGraphDocument.Number( slot, "m_Value" ), valueComponents,
					hasChannel, hasChannel ? (int)ShaderGraphDocument.Number( slot, "m_Channel" ) : 0, defaultComponents ) );
			}
			// ColorNode serializes m_Color as { color: { r, g, b, a }, mode: 0 } rather than m_Value.
			var color = Components( ShaderGraphDocument.Child( ShaderGraphDocument.Child( obj, "m_Color" ), "color" ), string.Empty, 4 );
			nodes.Add( new( id, ShaderGraphDocument.ShortType( obj ), ShaderGraphDocument.String( obj, "m_Name" ), slots,
				ShaderGraphDocument.Id( ShaderGraphDocument.Child( obj, "m_Property" ) ), ShaderGraphDocument.Number( obj, "m_Value" ),
				ShaderGraphDocument.String( obj, "m_SerializedDescriptor" ),
				(int)ShaderGraphDocument.Number( obj, "m_ComparisonType" ), (int)ShaderGraphDocument.Number( obj, "m_OutputChannel" ),
				(int)ShaderGraphDocument.Number( obj, "m_Space" ), color ) );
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

		var model = new GraphModel( properties, nodes, edges, Array.Empty<GraphNode>(), doc.RenderFace );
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

	/// <summary>Reads scalar and x/y/z/w (or r/g/b/a) serialized vectors without assuming an array.</summary>
	internal static IReadOnlyList<double> Components( JsonElement element, string field, int count )
	{
		var value = field.Length == 0 ? element : ShaderGraphDocument.Child( element, field );
		if ( value.ValueKind == JsonValueKind.Number ) return new[] { value.GetDouble() };
		if ( value.ValueKind != JsonValueKind.Object ) return Array.Empty<double>();
		var result = new double[count];
		var found = 0;
		var keys = new[] { new[] { "x", "r" }, new[] { "y", "g" }, new[] { "z", "b" }, new[] { "w", "a" } };
		for ( var i = 0; i < count && i < keys.Length; i++ )
			foreach ( var key in keys[i] )
				if ( value.TryGetProperty( key, out var component ) && component.ValueKind == JsonValueKind.Number && component.TryGetDouble( out var number ) )
				{
					result[i] = number;
					found++;
					break;
				}
		return found == 0 ? Array.Empty<double>() : result;
	}
}

/// <summary>SSA emission state: declarations, HLSL lines, and node-id to temp lookup.</summary>
public sealed class ShaderGraphEmitContext
{
	readonly GraphModel model;
	readonly ICollection<ShaderGraphDiagnostic> diagnostics;
	readonly ShaderGraphManifest manifest;
	readonly Dictionary<(string Node, int Slot), string> temps = new();
	readonly Dictionary<(string Node, int Slot), string> boundOutputs = new();
	readonly Dictionary<string, string> nodeTemps = new( StringComparer.Ordinal );
	readonly Dictionary<string, string> tempTypes = new( StringComparer.Ordinal );
	readonly Dictionary<string, string> tempNameTypes = new( StringComparer.Ordinal );
	readonly HashSet<string> emitted = new( StringComparer.Ordinal );
	readonly HashSet<string> visiting = new( StringComparer.Ordinal );
	readonly HashSet<string> declared = new( StringComparer.Ordinal );
	readonly HashSet<string> usedCommonFunctions = new( StringComparer.Ordinal );
	readonly List<string> declarations = new();
	readonly List<string> lines = new();

	/// <summary>S2b: common HLSL functions injected into COMMON only when a node requests them.</summary>
	public IReadOnlyCollection<string> UsedCommonFunctions => usedCommonFunctions;

	/// <summary>S2b: the emitter adds the vColor/vMeshColor interpolant pair only when needed.</summary>
	public bool UsesVertexColor { get; private set; }

	public ShaderGraphEmitContext( GraphModel model, ICollection<ShaderGraphDiagnostic> diagnostics, ShaderGraphManifest manifest = null )
	{
		this.model = model;
		this.diagnostics = diagnostics;
		this.manifest = manifest;
	}

	public IReadOnlyList<string> Declarations => declarations;
	public IReadOnlyList<string> Lines => lines;
	public int TempCount => emitted.Count;
	public GraphModel Model => model;

	public string Format( double value ) => value.ToString( ShaderGraphSettings.NumericFormat, CultureInfo.InvariantCulture );

	/// <summary>Index lookup, kept only for nodes whose serialized slot order is proven (A/B/Out).</summary>
	public string Input( GraphNode node, int slotIndex )
	{
		if ( node == null || slotIndex < 0 || slotIndex >= node.Slots.Count ) return Format( 0 );
		return Input( node, node.Slots[slotIndex] );
	}

	/// <summary>Slot-id lookup: an edge endpoint is m_Id, not a position in m_Slots.</summary>
	public string Input( GraphNode node, SlotId slotId )
	{
		if ( node == null ) return Format( 0 );
		var slot = node.Slots.FirstOrDefault( s => s.SlotId == slotId.Value );
		if ( slot == null )
		{
			diagnostics.Add( new( "sg-unresolved-input", node.Id, node.Type, $"Slot id {slotId.Value} does not exist on this node." ) );
			return Format( 0 );
		}
		return Input( node, slot );
	}

	public string Input( GraphNode node, GraphSlot slot )
	{
		if ( node == null || slot == null ) return Format( 0 );
		var edge = model.Edges.FirstOrDefault( e => e.ToNode == node.Id && e.ToSlot == slot.SlotId );
		if ( edge == null ) return SlotDefault( slot, node );
		var upstream = model.Node( edge.FromNode );
		if ( upstream == null )
		{
			diagnostics.Add( new( "sg-unresolved-input", node.Id, node.Type, $"Input {slot.SlotId} references missing node {edge.FromNode}." ) );
			return Format( 0 );
		}
		// S2b: resolve the specific upstream output slot (Split/Sample/Time have distinct expressions).
		return Output( upstream, new SlotId( edge.FromSlot ) );
	}

	/// <summary>
	/// The value of an unconnected input slot. A UV slot is the mesh UV (its serialized (0,0) is not a
	/// value); otherwise the authored literal wins, then the node's semantic default (Divide/Power B = 1,
	/// which Unity leaves in m_DefaultValue), then zero.
	/// </summary>
	string SlotDefault( GraphSlot slot, GraphNode node )
	{
		if ( slot.HasUvChannel ) return UvExpression( slot.Channel, node );
		if ( slot.ValueComponents is { Count: > 0 } authored && authored.Any( value => value != 0 ) ) return Format( authored[0] );
		if ( slot.DefaultComponents is { Count: > 0 } defaults && defaults.Any( value => value != 0 ) ) return Format( defaults[0] );
		return Format( slot.ValueComponents.Count > 0 ? slot.ValueComponents[0] : slot.Value );
	}

	/// <summary>The authored literal lives on the input slot's m_Value, not on node.m_Value.</summary>
	public string Literal( GraphNode node, int slotId )
	{
		if ( node == null ) return Format( 0 );
		var slot = node.Slots.FirstOrDefault( s => s.SlotId == slotId );
		if ( slot != null && slot.ValueComponents.Count > 0 ) return Format( slot.ValueComponents[0] );
		var output = node.Slots.FirstOrDefault( s => s.SlotType == 1 );
		if ( output != null && output.ValueComponents.Count > 0 ) return Format( output.ValueComponents[0] );
		return Format( node.Value );
	}

	public string ColorLiteral( GraphNode node )
	{
		var c = node?.Color ?? Array.Empty<double>();
		return $"float4( {Part( c, 0 )}, {Part( c, 1 )}, {Part( c, 2 )}, {Part( c, 3 )} )";
	}

	static string Part( IReadOnlyList<double> values, int index ) =>
		FormatStatic( index < values.Count ? values[index] : 0 );

	static string FormatStatic( double value ) => value.ToString( ShaderGraphSettings.NumericFormat, CultureInfo.InvariantCulture );

	public string Emit( GraphNode node ) => Emit( node, null );

	/// <summary>One expression temp per node; a template may request a wider type for multi-output swizzles.</summary>
	public string Emit( GraphNode node, string type )
	{
		if ( nodeTemps.TryGetValue( node.Id, out var existing ) ) return existing;
		if ( visiting.Contains( node.Id ) )
		{
			diagnostics.Add( new( "sg-unresolved-input", node.Id, node.Type, "Cycle detected; a stub value was emitted." ) );
			return Format( 0 );
		}
		visiting.Add( node.Id );
		string expression;
		var unsupported = false;
		if ( ShaderGraphNodeTable.TryGet( node.Type, out var template ) ) expression = template( this, node );
		else
		{
			unsupported = true;
			diagnostics.Add( new( "sg-unsupported-node", node.Id, node.Type, $"Node type '{node.Type}' is not supported at S1; a stub value was emitted." ) );
			expression = StubValue( node );
		}
		visiting.Remove( node.Id );

		var temp = "t" + emitted.Count.ToString( CultureInfo.InvariantCulture );
		var declaredType = type ?? ShaderGraphNodeTable.OutputType( node.Type ) ?? TypeFromWidth( WidthOf( expression ) );
		// An unsupported multi-output node must declare float4: a scalar stub would alias every
		// output swizzle into one temp (generic_standard m.Metalness/m.Roughness).
		if ( unsupported && node.Slots.Count( s => s.SlotType == 1 ) > 1 ) declaredType = "float4";
		lines.Add( $"{declaredType} {temp} = {expression};" );
		emitted.Add( node.Id );
		nodeTemps[node.Id] = temp;
		tempTypes[node.Id] = declaredType;
		tempNameTypes[temp] = declaredType;
		foreach ( var slot in node.Slots.Where( s => s.SlotType == 1 ) ) temps[( node.Id, slot.SlotId )] = temp;
		BindOutputs( node, temp );
		return temp;
	}

	/// <summary>
	/// An unsupported node's stub is zero so an additive path (emission) gains no fabricated light, but a
	/// stub that reaches a multiply — or the base-colour block — is the multiplicative identity instead, so
	/// it cannot annihilate an otherwise textured albedo. The consumer walk is ordinal and bounded, so the
	/// choice is deterministic and reported (the sg-unsupported-node diagnostic is unchanged).
	/// </summary>
	string StubValue( GraphNode node )
	{
		if ( node == null ) return Format( 0 );
		const int maxConsumerHops = 12;
		var seen = new HashSet<string>( StringComparer.Ordinal ) { node.Id };
		var frontier = new List<string> { node.Id };
		for ( var hop = 0; hop < maxConsumerHops && frontier.Count > 0; hop++ )
		{
			var next = new List<string>();
			foreach ( var id in frontier )
				foreach ( var edge in model.Edges.Where( e => e.FromNode == id ) )
				{
					var consumer = model.Node( edge.ToNode );
					if ( consumer == null ) continue;
					if ( IsMultiplicativeConsumer( consumer ) ) return Format( 1 );
					if ( IsAdditiveConsumer( consumer ) ) continue;
					if ( seen.Add( consumer.Id ) ) next.Add( consumer.Id );
				}
			frontier = next;
		}
		return Format( 0 );
	}

	static bool IsMultiplicativeConsumer( GraphNode consumer ) =>
		string.Equals( consumer.Type, "MultiplyNode", StringComparison.Ordinal )
		|| string.Equals( consumer.Descriptor, "SurfaceDescription.BaseColor", StringComparison.Ordinal );

	static bool IsAdditiveConsumer( GraphNode consumer ) =>
		string.Equals( consumer.Type, "AddNode", StringComparison.Ordinal )
		|| string.Equals( consumer.Type, "SubtractNode", StringComparison.Ordinal )
		|| string.Equals( consumer.Descriptor, "SurfaceDescription.Emission", StringComparison.Ordinal );

	/// <summary>A future node template may bind a distinct output expression without re-emitting the node.</summary>
	public void BindOutput( GraphNode node, int slotId, string expression )
	{
		if ( node != null ) boundOutputs[( node.Id, slotId )] = expression;
	}

	/// <summary>Returns the output expression for one serialized slot id; multi-output nodes get distinct swizzles.</summary>
	public string Output( GraphNode node, SlotId slotId )
	{
		if ( node == null ) return Format( 0 );
		if ( boundOutputs.TryGetValue( ( node.Id, slotId.Value ), out var bound ) ) return bound;
		var temp = Emit( node );
		// Time outputs are semantic expressions, not swizzles; resolve them lazily so unused
		// delta-time stubs never add diagnostics to a graph that does not read them.
		if ( node.Type == "TimeNode" && slotId.Value >= 0 && slotId.Value <= 4 )
			return TimeOutput( node, slotId );
		var outputs = node.Slots.Where( s => s.SlotType == 1 ).ToArray();
		if ( outputs.Length <= 1 ) return temp;
		var slot = outputs.FirstOrDefault( s => s.SlotId == slotId.Value );
		if ( slot == null ) return temp;
		return Swizzle( temp, slot.OutputName, Array.IndexOf( outputs, slot ) );
	}

	/// <summary>Binds per-output swizzles after a node's expression temp has been emitted.</summary>
	void BindOutputs( GraphNode node, string temp )
	{
		if ( node.Type == "TimeNode" ) return;
		var outputs = node.Slots.Where( s => s.SlotType == 1 ).ToArray();
		if ( outputs.Length <= 1 ) return;
		for ( var i = 0; i < outputs.Length; i++ )
			boundOutputs[( node.Id, outputs[i].SlotId )] = Swizzle( temp, outputs[i].OutputName, i );
	}

	/// <summary>
	/// Multi-letter swizzles are valid only on vector temps. A stub (or any scalar-typed node) can
	/// carry vector-named output slots, so keep the scalar expression instead of emitting invalid
	/// `.xyz` on a `float` — the consumer broadcasts it naturally.
	/// </summary>
	string Swizzle( string temp, string name, int position )
	{
		if ( WidthOf( temp ) <= 1 ) return temp;
		var spelling = ( name ?? string.Empty ).Trim();
		// Whole-vector outputs are the temp itself; accept any case serialization.
		if ( spelling.Length == 0 || string.Equals( spelling, "RGBA", StringComparison.OrdinalIgnoreCase )
			|| string.Equals( spelling, "XYZW", StringComparison.OrdinalIgnoreCase ) ) return temp;
		// Colour-letter swizzles on t<digits> temporaries trip the Dev HLSL lexer; use xyzw only.
		var mapped = new System.Text.StringBuilder();
		foreach ( var character in spelling )
		{
			var letter = char.ToLowerInvariant( character );
			var colorIndex = "rgba".IndexOf( letter );
			var xyzwIndex = colorIndex >= 0 ? colorIndex : "xyzw".IndexOf( letter );
			if ( xyzwIndex < 0 ) { mapped.Clear(); break; }
			mapped.Append( "xyzw"[xyzwIndex] );
		}
		if ( mapped.Length > 0 && mapped.Length <= 4 ) return temp + "." + mapped;
		return position >= 0 && position < 4 ? temp + "." + "xyzw"[position] : temp;
	}

	/// <summary>Unity's ComparisonType enum: Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual.</summary>
	public string ComparisonOperator( GraphNode node )
	{
		var op = node?.ComparisonType ?? 0;
		return op switch
		{
			0 => "==",
			1 => "!=",
			2 => "<",
			3 => "<=",
			4 => ">",
			5 => ">=",
			_ => ReportUnknownComparison( node, op )
		};
	}

	string ReportUnknownComparison( GraphNode node, int op )
	{
		diagnostics.Add( new( "sg-unsupported-node", node?.Id ?? string.Empty, node?.Type ?? "ComparisonNode",
			$"ComparisonType {op} has no s&box mapping; '==' was emitted." ) );
		return "==";
	}

	/// <summary>S2b literals: values are serialized on input slots (m_Value), not on node.m_Value.</summary>
	public string SlotValue( GraphNode node, int slotId )
	{
		var slot = node?.Slots.FirstOrDefault( s => s.SlotId == slotId );
		if ( slot == null ) return Format( 0 );
		return Format( slot.ValueComponents.Count > 0 ? slot.ValueComponents[0] : slot.Value );
	}

	public string SlotComponent( GraphNode node, int slotId, int index )
	{
		var slot = node?.Slots.FirstOrDefault( s => s.SlotId == slotId );
		if ( slot == null ) return Format( 0 );
		if ( slot.ValueComponents.Count > index ) return Format( slot.ValueComponents[index] );
		return index == 0 ? Format( slot.Value ) : Format( 0 );
	}

	public string VectorLiteral( GraphNode node, params int[] slotIds )
	{
		var parts = slotIds.Select( id => SlotValue( node, id ) );
		return $"float{slotIds.Length}( {string.Join( ", ", parts )} )";
	}

	/// <summary>True when a slot has an incoming edge, so a literal template must not ignore it.</summary>
	public bool HasInputEdge( GraphNode node, int slotId ) =>
		node != null && model.Edges.Any( e => e.ToNode == node.Id && e.ToSlot == slotId );

	/// <summary>Constant-vector node: connected components use their upstream expression, literals otherwise.</summary>
	public string VectorInput( GraphNode node, params int[] slotIds )
	{
		var parts = slotIds.Select( id => HasInputEdge( node, id )
			? Input( node, new SlotId( id ) )
			: SlotValue( node, id ) );
		return $"float{slotIds.Length}( {string.Join( ", ", parts )} )";
	}

	/// <summary>UV channel 0/1 maps to the two halves of the standard vTextureCoords interpolant.</summary>
	public string UvChannel( GraphNode node ) => UvExpression( node?.OutputChannel ?? 0, node );

	/// <summary>The mesh-UV expression for a Unity UV channel. Channels 2+ have no s&amp;box mapping.</summary>
	public string UvExpression( int channel, GraphNode node = null )
	{
		if ( channel == 1 ) return "i.vTextureCoords.zw";
		if ( channel >= 2 )
			diagnostics.Add( new( "sg-unsupported-node", node?.Id ?? string.Empty, node?.Type ?? "UVNode",
				$"UV output channel {channel} has no s&box mapping; channel 0 was emitted." ) );
		return "i.vTextureCoords.xy";
	}

	/// <summary>Time#0..2 are verified engine bindings; Unity's delta-time uniforms have no s&box equivalent.</summary>
	public string TimeOutput( GraphNode node, SlotId slot )
	{
		var time = ShaderGraphSettings.TimeUniform;
		return slot.Value switch
		{
			0 => time,
			1 => $"sin( {time} )",
			2 => $"cos( {time} )",
			3 => TimeStub( node, slot, "Delta Time" ),
			4 => TimeStub( node, slot, "Smooth Delta" ),
			_ => Format( 0 )
		};
	}

	string TimeStub( GraphNode node, SlotId slot, string label )
	{
		diagnostics.Add( new( "sg-unsupported-node", node?.Id ?? string.Empty, node?.Type ?? "TimeNode",
			$"Time output '{label}' (unity_DeltaTime) has no s&box shader uniform; a zero stub was emitted." ) );
		return Format( 0 );
	}

	public void UseCommon( string name )
	{
		if ( !string.IsNullOrEmpty( name ) ) usedCommonFunctions.Add( name );
	}

	public GraphNode Upstream( GraphNode node, SlotId inputSlot )
	{
		if ( node == null ) return null;
		var edge = model.Edges.FirstOrDefault( e => e.ToNode == node.Id && e.ToSlot == inputSlot.Value );
		return edge == null ? null : model.Node( edge.FromNode );
	}

	public string SamplerName => manifest?.SamplerName ?? "g_sAniso";

	public string TextureNameForSample( GraphNode node )
	{
		var source = Upstream( node, new SlotId( 1 ) );
		if ( source == null )
		{
			diagnostics.Add( new( "sg-unresolved-input", node?.Id ?? string.Empty, node?.Type ?? "SampleTexture2DNode",
				"Texture input has no upstream PropertyNode; a zero stub was emitted." ) );
			return Format( 0 );
		}
		if ( source.Type != "PropertyNode" )
			diagnostics.Add( new( "sg-unsupported-node", source.Id, source.Type,
				"Texture input is not a PropertyNode; the texture could not be resolved." ) );
		return PropertyExpression( source );
	}

	public string VertexColorExpression()
	{
		UsesVertexColor = true;
		return "i." + ShaderGraphSettings.VertexColorInput;
	}

	public static string NormalWorldExpression() => "i.vNormalWs";

	/// <summary>
	/// Unity PositionNode spaces: 0 object, 1 view, 2 world, 3 tangent. Only object space survives the
	/// axis conversion unchanged (the mesh basis is the same); the world position is s&box Z-up, so a
	/// graph that uses it as height must get it back in Unity axes first.
	/// </summary>
	public string PositionExpression( GraphNode node )
	{
		if ( ( node?.Space ?? 2 ) == 0 ) return "i.vPositionOs";
		UseCommon( "SgUnityWorldPosition" );
		return "SgUnityWorldPosition( m.WorldPosition )";
	}

	/// <summary>Width inference for typed block assignments; 0 means untyped/bool.</summary>
	public int WidthOf( string expression )
	{
		var e = ( expression ?? string.Empty ).Trim();
		while ( e.Length > 1 && e[0] == '(' && e[^1] == ')' ) e = e[1..^1].Trim();
		if ( e.Length == 0 ) return 0;
		if ( e[0] == 't' && e.Skip( 1 ).All( char.IsDigit ) && tempNameTypes.TryGetValue( e, out var declared ) )
			return WidthOfType( declared );
		if ( e.Length > 6 && e.StartsWith( "float", StringComparison.Ordinal ) && char.IsDigit( e[5] ) && e[6] == '(' )
			return e[5] - '0';
		if ( e.Contains( ".Sample(", StringComparison.Ordinal ) ) return 4;
		if ( e.Contains( " > ", StringComparison.Ordinal ) || e.Contains( " < ", StringComparison.Ordinal )
			|| e.Contains( " == ", StringComparison.Ordinal ) || e.Contains( " != ", StringComparison.Ordinal )
			|| e.Contains( " >= ", StringComparison.Ordinal ) || e.Contains( " <= ", StringComparison.Ordinal ) ) return 0;
		// A conditional expression's type is the wider of its two arms, not its bool condition
		// (BranchNode). Scan for the top-level '?' after the outer parentheses are stripped, so a
		// parenthesised float4 ternary is declared float4 instead of falling through to scalar.
		var question = TopLevelIndexOf( e, '?' );
		if ( question > 0 )
		{
			var colon = TopLevelIndexOf( e, ':', question + 1 );
			if ( colon > question )
				return Math.Max( WidthOf( e[( question + 1 )..colon] ), WidthOf( e[( colon + 1 )..] ) );
		}
		// A binary expression is as wide as its widest operand: t4 * t8.w is float4, not float1.
		// Split on the LAST top-level operator of the loosest precedence so nested terms recurse.
		foreach ( var operators in new[] { "+-", "*/" } )
		{
			var index = LastTopLevelOperator( e, operators );
			if ( index > 0 ) return Math.Max( WidthOf( e[..index] ), WidthOf( e[( index + 1 )..] ) );
		}
		// The whole expression is one swizzle (t4.xyz) only when the dot is inside the first token.
		var dot = e.IndexOf( '.' );
		if ( dot > 0 )
		{
			var swizzle = e[( dot + 1 )..];
			var head = e[..dot];
			if ( head.All( c => char.IsLetterOrDigit( c ) || c == '_' )
				&& swizzle.Length is > 0 and <= 4 && swizzle.All( c => "xyzwrgba".Contains( c ) ) ) return swizzle.Length;
		}
		var token = new string( e.TakeWhile( c => char.IsLetterOrDigit( c ) || c == '_' ).ToArray() );
		if ( tempNameTypes.TryGetValue( token, out var nodeType ) ) return WidthOfType( nodeType );
		var parameter = manifest?.ParameterByName( token );
		if ( parameter != null ) return WidthOfType( parameter.HlslType );
		foreach ( var function in new[] { "saturate", "sin", "cos", "normalize", "floor", "frac", "abs", "max", "min", "pow", "lerp" } )
			if ( e.StartsWith( function + "(", StringComparison.Ordinal ) )
				return SplitTopLevelArguments( e ).Select( WidthOf ).DefaultIfEmpty( 1 ).Max();
		if ( e.StartsWith( "SgUnityWorldPosition", StringComparison.Ordinal )
			|| e.StartsWith( "m.WorldPosition", StringComparison.Ordinal ) || e.StartsWith( "i.vNormalWs", StringComparison.Ordinal )
			|| e.StartsWith( "i.vPositionOs", StringComparison.Ordinal ) ) return 3;
		return 1;
	}

	/// <summary>Top-level comma-separated arguments of a call expression, or the expression itself.</summary>
	static IEnumerable<string> SplitTopLevelArguments( string expression )
	{
		var open = expression.IndexOf( '(' );
		if ( open < 0 ) { yield return expression; yield break; }
		var depth = 0;
		var start = open + 1;
		for ( var i = open; i < expression.Length; i++ )
		{
			var c = expression[i];
			if ( c == '(' ) depth++;
			else if ( c == ')' )
			{
				depth--;
				if ( depth == 0 )
				{
					if ( i > start ) yield return expression[start..i];
					yield break;
				}
			}
			else if ( c == ',' && depth == 1 )
			{
				yield return expression[start..i];
				start = i + 1;
			}
		}
	}

	/// <summary>
	/// Widens <paramref name="expression"/> to <paramref name="width"/> for an HLSL call whose
	/// arguments must share one type. A scalar broadcasts; a shorter vector is padded with 0.0.
	/// </summary>
	public string Widen( string expression, int width )
	{
		var current = WidthOf( expression );
		if ( width <= 1 || current == width ) return expression;
		var type = TypeFromWidth( width );
		if ( current <= 1 ) return $"{type}( {expression} )";
		var components = string.Join( ", ", "xyzw".Take( current ).Select( c => $"{expression}.{c}" ) );
		var padding = string.Join( ", ", Enumerable.Repeat( "0.0", width - current ) );
		return $"{type}( {components}{( padding.Length > 0 ? ", " + padding : "" )} )";
	}

	/// <summary>
	/// Divides by <paramref name="b"/> without a near-zero divisor. step() is component-wise, so
	/// this stays valid for scalar, float2, float3 and float4 divisors.
	/// </summary>
	public string SafeDivide( string a, string b )
	{
		var keep = $"step( 1e-4, abs( {b} ) )";
		return $"{a} / ( {b} * {keep} + ( 1.0 - {keep} ) )";
	}

	/// <summary>Index of <paramref name="token"/> outside any parentheses, or -1. Used for ternaries.</summary>
	static int TopLevelIndexOf( string expression, char token, int start = 0 )
	{
		var depth = 0;
		for ( var i = start; i < expression.Length; i++ )
		{
			var c = expression[i];
			if ( c == '(' ) depth++;
			else if ( c == ')' ) depth--;
			else if ( c == token && depth == 0 ) return i;
		}
		return -1;
	}

	/// <summary>Index of the last top-level operator from <paramref name="operators"/>, or -1.
	/// A leading sign is not an operator, and operators inside parentheses belong to a sub-expression.</summary>
	static int LastTopLevelOperator( string expression, string operators )
	{
		var depth = 0;
		var found = -1;
		for ( var i = 0; i < expression.Length; i++ )
		{
			var c = expression[i];
			if ( c == '(' ) depth++;
			else if ( c == ')' ) depth--;
			else if ( depth == 0 && i > 0 && operators.Contains( c ) ) found = i;
		}
		return found;
	}

	static int WidthOfType( string type )
	{
		if ( string.IsNullOrEmpty( type ) ) return 1;
		if ( type.StartsWith( "float", StringComparison.Ordinal ) && type.Length > 5 && char.IsDigit( type[5] ) ) return type[5] - '0';
		return type == "bool" ? 0 : 1;
	}

	static string FirstArgument( string expression )
	{
		var open = expression.IndexOf( '(' );
		if ( open < 0 ) return expression;
		var depth = 0;
		for ( var i = open; i < expression.Length; i++ )
		{
			if ( expression[i] == '(' ) depth++;
			else if ( expression[i] == ')' )
			{
				depth--;
				if ( depth == 0 ) return expression[( open + 1 )..i];
			}
			else if ( expression[i] == ',' && depth == 1 ) return expression[( open + 1 )..i];
		}
		return expression[( open + 1 )..];
	}

	public static string TypeFromWidth( int width ) => width switch
	{
		0 => "bool",
		2 => "float2",
		3 => "float3",
		4 => "float4",
		_ => ShaderGraphSettings.DefaultPrecision
	};

	/// <summary>Typed float3 target: scalar broadcast, vector .xyz, no vector-in-vector construction.</summary>
	public string AsFloat3( string expression )
	{
		var e = ( expression ?? string.Empty ).Trim();
		return WidthOf( e ) switch
		{
			3 => e,
			4 => e + ".xyz",
			1 => $"float3( {e}, {e}, {e} )",
			_ => ReportWidthMismatch( e )
		};
	}

	public string AsScalar( string expression )
	{
		var e = ( expression ?? string.Empty ).Trim();
		return WidthOf( e ) > 1 ? e + ".x" : e;
	}

	string ReportWidthMismatch( string expression )
	{
		diagnostics.Add( new( "sg-type-mismatch", string.Empty, "BlockNode",
			$"Expression '{expression}' cannot be broadcast to float3; a zero stub was emitted." ) );
		return "float3( 0.000000, 0.000000, 0.000000 )";
	}

	public string PropertyExpression( GraphNode node )
	{
		var property = model.Property( node.PropertyId );
		if ( property == null )
		{
			diagnostics.Add( new( "sg-unresolved-input", node.Id, node.Type, $"Property {node.PropertyId} is missing from the graph file." ) );
			return Format( 0 );
		}
		if ( ShaderGraphPipelineGlobals.IsScriptGlobal( property.Reference ) )
		{
			// Never a per-material uniform. A g_* name derived from a Unity script global collides with
			// the engine's own per-view uniform (g_vWindDirection is a member of the view constant
			// buffer in core/shaders/vr_common.fxc), so a generated material of that name would shadow
			// the real wind with its serialized zero. The converter reports the whole set once per
			// graph (sg-pipeline-global) instead of once per node.
			if ( ShaderGraphPipelineGlobals.TryEngineExpression( property.Reference, out var engine ) ) return engine;
			return Format( property.Default );
		}
		return Uniform( property );
	}

	string Uniform( GraphProperty property )
	{
		if ( manifest != null ) return manifest.UniformName( property );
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

/// <summary>
/// A Unity script/pipeline global is a lookup into a channel some C# or SRP code writes
/// (<c>Shader.SetGlobalVector</c>), not a value the graph carries. Minting a per-material uniform for
/// it invents a zero, and because the minted name is <c>g_</c> + the reference, <c>_WindDirection</c>
/// becomes <c>g_vWindDirection</c> — the exact name of the engine's per-view wind uniform. The
/// generated material then shadows the real wind with its serialized zero.
/// </summary>
public static class ShaderGraphPipelineGlobals
{
	/// <summary>Reference names that only Unity C# or the render pipeline can supply.</summary>
	public static readonly HashSet<string> References = new( StringComparer.OrdinalIgnoreCase )
	{
		"_WindDirection", "_TerrainHeightMap", "_TerrainPos", "_TerrainSize", "_GaleStrength",
		"_WindIntensity", "_Use_Global_Weather_Controller", "unity_LODFade"
	};

	public static bool IsScriptGlobal( string reference ) =>
		!string.IsNullOrEmpty( reference ) && References.Contains( reference );

	/// <summary>
	/// Exact engine equivalents only. s&box carries wind per view
	/// (core/shaders/vr_common.fxc:34-35 <c>g_vWindDirection</c>,
	/// <c>g_vWindStrengthFreqMulHighStrength</c>), so Unity's wind direction maps onto a real value
	/// that the engine updates every frame. Anything without an exact equivalent stays at its
	/// serialized default and is named in the report rather than given invented semantics.
	/// </summary>
	public static bool TryEngineExpression( string reference, out string expression )
	{
		if ( string.Equals( reference, "_WindDirection", StringComparison.OrdinalIgnoreCase ) )
		{
			expression = "g_vWindDirection.xyz";
			return true;
		}
		expression = null;
		return false;
	}

	/// <summary>One deterministic line naming every script global a graph depends on, sorted.</summary>
	public static string Describe( IEnumerable<string> references )
	{
		var named = ( references ?? Array.Empty<string>() ).Where( IsScriptGlobal )
			.Distinct( StringComparer.OrdinalIgnoreCase )
			.OrderBy( name => name, StringComparer.OrdinalIgnoreCase ).ToArray();
		if ( named.Length == 0 ) return string.Empty;

		var aliased = named.Where( name => TryEngineExpression( name, out _ ) ).ToArray();
		var defaults = named.Where( name => !TryEngineExpression( name, out _ ) ).ToArray();
		var parts = new List<string>();
		if ( aliased.Length > 0 )
			parts.Add( $"{string.Join( ", ", aliased )} bound to the engine per-view wind buffer" );
		if ( defaults.Length > 0 )
			parts.Add( $"{string.Join( ", ", defaults )} left at the graph's serialized default (no s&box equivalent)" );
		return $"Unity script globals are not material uniforms: {string.Join( "; ", parts )}.";
	}
}
