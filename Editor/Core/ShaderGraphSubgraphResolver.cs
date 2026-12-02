using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ImportUnityPackage;

/// <summary>
/// S3: engine-free catalog of authored <c>*.shadersubgraph</c> assets. The catalog is built from
/// line-2 <c>guid:</c> of each <c>.shadersubgraph.meta</c> sidecar, walked in ordinal path order,
/// so a given root always produces the same guid -> asset mapping. Parsed subgraphs are cached by
/// guid; expansion itself stays per-site because each site carries its own overrides.
/// </summary>
public sealed class ShaderGraphSubgraphResolver
{
	readonly Dictionary<string, Loaded> loaded = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, string> paths = new( StringComparer.OrdinalIgnoreCase );
	readonly List<ShaderGraphDiagnostic> catalogDiagnostics = new();
	readonly string root;

	public sealed record Loaded( ShaderGraphDocument Document, string Path, IReadOnlyList<ShaderGraphDiagnostic> Diagnostics );

	public ShaderGraphSubgraphResolver( string root )
	{
		if ( string.IsNullOrWhiteSpace( root ) ) throw new ArgumentException( "A subgraph root directory is required.", nameof( root ) );
		this.root = Path.GetFullPath( root );
		if ( !Directory.Exists( this.root ) ) throw new DirectoryNotFoundException( $"Subgraph root does not exist: {this.root}" );

		// Ordinal file order + first-wins duplicate handling: no filesystem enumeration order leaks
		// into a conversion, and a duplicate guid is reported instead of picked arbitrarily.
		foreach ( var meta in Directory.EnumerateFiles( this.root, "*.shadersubgraph.meta", SearchOption.AllDirectories )
			.OrderBy( path => path, StringComparer.Ordinal ) )
		{
			var guid = ReadMetaGuid( meta );
			if ( guid.Length == 0 ) continue;
			var asset = Path.ChangeExtension( meta, null );
			if ( !File.Exists( asset ) ) continue;
			if ( !paths.TryAdd( guid, asset ) )
				catalogDiagnostics.Add( new( "sg-subgraph-ambiguous", guid, "SubGraph",
					$"Duplicate subgraph guid '{guid}': '{paths[guid]}' wins; '{asset}' was ignored." ) );
		}
	}

	public string Root => root;
	public int CatalogCount => paths.Count;
	public IReadOnlyList<ShaderGraphDiagnostic> CatalogDiagnostics => catalogDiagnostics.ToArray();

	static string ReadMetaGuid( string meta )
	{
		var line = File.ReadLines( meta ).Skip( 1 ).FirstOrDefault() ?? string.Empty;
		var marker = "guid:";
		if ( !line.StartsWith( marker, StringComparison.OrdinalIgnoreCase ) ) return string.Empty;
		var guid = line[marker.Length..].Trim();
		return IsGuid( guid ) ? guid.ToLowerInvariant() : string.Empty;
	}

	static bool IsGuid( string value )
	{
		if ( value.Length != 32 ) return false;
		foreach ( var c in value ) if ( !Uri.IsHexDigit( c ) ) return false;
		return true;
	}

	/// <summary>Returns a cached structural parse. A broken asset is a stub-worthy diagnostic, never a throw.</summary>
	public bool TryOpen( string guid, out Loaded result )
	{
		if ( guid == null ) { result = null; return false; }
		var key = guid.ToLowerInvariant();
		if ( loaded.TryGetValue( key, out result ) ) return result.Document != null;
		if ( !paths.TryGetValue( key, out var path ) )
		{
			result = new Loaded( null, string.Empty, new[] { new ShaderGraphDiagnostic( "sg-missing-subgraph", key, "SubGraph",
				$"No *.shadersubgraph.meta in '{root}' declares guid '{key}'." ) } );
			loaded[key] = result;
			return false;
		}
		try
		{
			var document = ShaderGraphDocument.Parse( File.ReadAllText( path ) );
			result = new Loaded( document, path, Array.Empty<ShaderGraphDiagnostic>() );
		}
		catch ( Exception ex ) when ( ex is InvalidDataException or IOException or UnauthorizedAccessException )
		{
			result = new Loaded( null, path, new[] { new ShaderGraphDiagnostic( "sg-missing-subgraph", key, "SubGraph",
				$"Subgraph '{path}' could not be parsed: {ex.Message}" ) } );
		}
		loaded[key] = result;
		return result.Document != null;
	}
}

/// <summary>Result of one deterministic subgraph expansion pass.</summary>
public sealed record SubgraphInlineResult( GraphModel Model, int InlinedSubgraphCount );

/// <summary>
/// S3: repeatedly inlines the ordinal-first SubGraphNode until none remain. Iteration (rather than
/// recursion) keeps nesting deterministic; each inlined subgraph node inherits the guid stack and
/// depth of its site so a cycle or an over-deep chain is detected at the site that introduces it.
/// </summary>
public static class ShaderGraphSubgraphInliner
{
	const string SubGraphNodeType = "SubGraphNode";
	const string OutputNodeType = "SubGraphOutputNode";
	const string PropertyNodeType = "PropertyNode";
	const string MissingCode = "sg-missing-subgraph";
	const string CycleCode = "sg-subgraph-cycle";
	const string DepthCode = "sg-graph-too-large";
	const string UnresolvedCode = "sg-unresolved-input";
	const string UnsupportedCode = "sg-unsupported-node";

	sealed record ExpansionContext( IReadOnlyList<string> Guids, int Depth );
	sealed record Origin( ShaderGraphDocument Document, string InnerId );

	public static SubgraphInlineResult Inline( GraphModel model, ShaderGraphDocument document,
		ShaderGraphSubgraphResolver resolver, ICollection<ShaderGraphDiagnostic> diagnostics )
	{
		if ( model == null || document == null || resolver == null ) throw new ArgumentNullException( nameof( resolver ) );

		var used = new HashSet<string>( document.ByObjectId.Keys, StringComparer.Ordinal );
		var properties = new List<GraphProperty>( model.Properties );
		var nodes = new List<GraphNode>( model.Nodes );
		var edges = new List<GraphEdge>( model.Edges );
		var origins = new Dictionary<string, Origin>( StringComparer.Ordinal );
		var contexts = new Dictionary<string, ExpansionContext>( StringComparer.Ordinal );
		foreach ( var node in nodes ) origins[node.Id] = new Origin( document, node.Id );
		var blockIds = model.ActiveBlocks.Select( block => block.Id ).ToArray();
		var inlined = 0;

		while ( true )
		{
			var site = nodes.Where( n => n.Type == SubGraphNodeType ).OrderBy( n => n.Id, StringComparer.Ordinal ).FirstOrDefault();
			if ( site == null ) break;
			contexts.TryGetValue( site.Id, out var context );
			context ??= new ExpansionContext( Array.Empty<string>(), 0 );

			origins.TryGetValue( site.Id, out var origin );
			var siteDocument = origin?.Document ?? document;
			siteDocument.TryGet( origin?.InnerId ?? site.Id, out var element );
			var guid = SerializedGuid( element );
			if ( guid.Length == 0 )
			{
				Stub( ref nodes, ref edges, used, diagnostics, site, MissingCode,
					$"SubGraphNode '{site.Id}' has no readable m_SerializedSubGraph.subGraph.guid; a zero stub was emitted." );
				continue;
			}
			if ( context.Guids.Contains( guid, StringComparer.OrdinalIgnoreCase ) )
			{
				Stub( ref nodes, ref edges, used, diagnostics, site, CycleCode,
					$"Subgraph cycle at '{site.Id}': guid '{guid}' is already on the expansion stack ({string.Join( " -> ", context.Guids )}); a zero stub was emitted." );
				continue;
			}
			var depth = context.Depth + 1;
			if ( depth > ShaderGraphSettings.MaxSubgraphDepth )
			{
				Stub( ref nodes, ref edges, used, diagnostics, site, DepthCode,
					$"Subgraph at '{site.Id}' exceeds the maximum depth of {ShaderGraphSettings.MaxSubgraphDepth}; a zero stub was emitted." );
				continue;
			}
			if ( !resolver.TryOpen( guid, out var subgraph ) )
			{
				foreach ( var problem in subgraph.Diagnostics ) diagnostics.Add( problem );
				Stub( ref nodes, ref edges, used, diagnostics, site, MissingCode,
					$"Subgraph '{guid}' referenced by '{site.Id}' is unavailable; a zero stub was emitted." );
				continue;
			}
			foreach ( var problem in subgraph.Diagnostics ) diagnostics.Add( problem );

			GraphModel subModel;
			var subDiagnostics = new List<ShaderGraphDiagnostic>();
			try { subModel = ShaderGraphModelBuilder.Build( subgraph.Document, subDiagnostics ); }
			catch ( InvalidDataException ex )
			{
				Stub( ref nodes, ref edges, used, diagnostics, site, DepthCode,
					$"Subgraph '{guid}' could not be expanded: {ex.Message} A zero stub was emitted." );
				continue;
			}
			foreach ( var problem in subDiagnostics )
				diagnostics.Add( problem with { NodeId = Unique( site.Id + "_" + problem.NodeId, used ) } );

			var stack = context.Guids.Append( guid ).ToArray();
			var nodeMap = new Dictionary<string, string>( StringComparer.Ordinal );
			var propMap = new Dictionary<string, string>( StringComparer.Ordinal );
			var droppedNodes = new HashSet<string>( StringComparer.Ordinal );
			var droppedMappedProperties = new HashSet<string>( StringComparer.Ordinal );
			var newEdges = new List<GraphEdge>();

			foreach ( var property in subModel.Properties )
			{
				var id = Unique( site.Id + "_" + property.Id, used );
				propMap[property.Id] = id;
				properties.Add( property with { Id = id } );
			}
			foreach ( var node in subModel.Nodes )
			{
				var id = Unique( site.Id + "_" + node.Id, used );
				nodeMap[node.Id] = id;
				origins[id] = new Origin( subgraph.Document, node.Id );
				if ( node.Type == SubGraphNodeType ) contexts[id] = new ExpansionContext( stack, depth );
				var slots = node.Slots.Select( s => new GraphSlot( Unique( id + "_" + s.Id, used ), s.SlotId, s.SlotType,
					s.OutputName, s.DefaultValue, s.Value, s.ValueComponents ) ).ToArray();
				nodes.Add( new GraphNode( id, node.Type, node.Name, slots,
					node.PropertyId != null && propMap.TryGetValue( node.PropertyId, out var mappedProperty ) ? mappedProperty : node.PropertyId,
					node.Value, node.Descriptor, node.ComparisonType, node.OutputChannel, node.Space, node.Color ) );
			}

			var parentInputs = ReadSlots( element, 0, siteDocument ).OrderBy( s => s.SlotId ).ToArray();
			var parentOutputs = ReadSlots( element, 1, siteDocument );
			var propertyIds = ReadIntArray( element, "m_PropertyIds" );
			var propertyGuids = ReadStringArray( element, "m_PropertyGuids" );
			var innerPropertyNodes = subModel.Nodes.Where( n => n.Type == PropertyNodeType ).ToArray();

			foreach ( var input in parentInputs )
			{
				var parentEdge = edges.FirstOrDefault( e => e.ToNode == site.Id && e.ToSlot == input.SlotId );
				var innerProperty = FindProperty( subgraph.Document, subModel, propertyIds, propertyGuids, input );
				if ( innerProperty == null ) continue;
				var mappedProperty = propMap[innerProperty.Id];
				if ( parentEdge == null )
				{
					// Unconnected slots keep their authored literal (or the subgraph default) in a
					// cloned uniform; the pass-through PropertyNode stays so the value is preserved.
					var literal = site.Slots.FirstOrDefault( s => s.SlotId == input.SlotId );
					var values = literal != null && literal.ValueComponents.Count > 0
						? literal.ValueComponents : innerProperty.Components;
					var scalar = literal != null && literal.ValueComponents.Count == 0 && literal.Value != 0
						? literal.Value : values.Count > 0 ? values[0] : innerProperty.Default;
					ReplaceProperty( properties, mappedProperty, innerProperty with { Id = mappedProperty, Default = scalar, Components = values } );
					continue;
				}

				// Connected input: bypass the subgraph's pass-through PropertyNode entirely so no
				// duplicate g_* uniform is declared for this site.
				droppedMappedProperties.Add( mappedProperty );
				foreach ( var propertyNode in innerPropertyNodes.Where( n => n.PropertyId == innerProperty.Id ) )
				{
					droppedNodes.Add( propertyNode.Id );
					foreach ( var inner in subModel.Edges.Where( e => e.FromNode == propertyNode.Id ) )
						newEdges.Add( new GraphEdge( parentEdge.FromNode, parentEdge.FromSlot, nodeMap[inner.ToNode], inner.ToSlot ) );
				}
				edges.Remove( parentEdge );
			}

			var outputNodes = subModel.Nodes.Where( n => n.Type == OutputNodeType ).ToArray();
			foreach ( var outputNode in outputNodes ) droppedNodes.Add( outputNode.Id );
			foreach ( var parentEdge in edges.Where( e => e.FromNode == site.Id ).ToArray() )
			{
				var outputSlot = site.Slots.FirstOrDefault( s => s.SlotId == parentEdge.FromSlot && s.SlotType == 1 );
				var name = parentOutputs.FirstOrDefault( s => s.SlotId == parentEdge.FromSlot ).OutputName
					?? outputSlot?.OutputName ?? string.Empty;
				var source = FindOutputSource( subModel, outputNodes, parentEdge.FromSlot, name );
				if ( source == null )
				{
					diagnostics.Add( new( UnresolvedCode, site.Id, SubGraphNodeType,
						$"Subgraph output slot {parentEdge.FromSlot} ('{name}') has no upstream source in '{guid}'; a zero stub was emitted." ) );
					var stubId = AddStubNode( site, nodes, used, parentEdge.FromSlot );
					newEdges.Add( new GraphEdge( stubId, parentEdge.FromSlot, parentEdge.ToNode, parentEdge.ToSlot ) );
				}
				else newEdges.Add( new GraphEdge( nodeMap[source.Value.FromNode], source.Value.FromSlot, parentEdge.ToNode, parentEdge.ToSlot ) );
				edges.Remove( parentEdge );
			}

			foreach ( var inner in subModel.Edges )
			{
				if ( droppedNodes.Contains( inner.FromNode ) || droppedNodes.Contains( inner.ToNode ) ) continue;
				newEdges.Add( new GraphEdge( nodeMap[inner.FromNode], inner.FromSlot, nodeMap[inner.ToNode], inner.ToSlot ) );
			}

			ReportDropdowns( element, subgraph.Document, site, diagnostics );
			nodes.Remove( site );
			foreach ( var edge in edges.Where( e => e.FromNode == site.Id || e.ToNode == site.Id ).ToArray() ) edges.Remove( edge );
			var seen = new HashSet<(string, int, string, int)>();
			foreach ( var edge in newEdges )
				if ( seen.Add( ( edge.FromNode, edge.FromSlot, edge.ToNode, edge.ToSlot ) ) ) edges.Add( edge );
			foreach ( var property in properties.Where( p => droppedMappedProperties.Contains( p.Id ) ).ToArray() )
				properties.Remove( property );
			nodes.RemoveAll( n => droppedNodes.Contains( n.Id ) );
			if ( nodes.Count > ShaderGraphSettings.MaxNodesPerGraph )
				throw new InvalidDataException( $"sg-graph-too-large: {nodes.Count} nodes after inlining '{site.Id}' exceed the {ShaderGraphSettings.MaxNodesPerGraph} node limit." );
			inlined++;
		}

		var resultNodes = nodes.OrderBy( n => n.Id, StringComparer.Ordinal ).ToArray();
		var byId = resultNodes.ToDictionary( n => n.Id, StringComparer.Ordinal );
		var blocks = blockIds.Where( byId.ContainsKey ).Select( id => byId[id] ).ToArray();
		return new SubgraphInlineResult( new GraphModel( properties.ToArray(), resultNodes, edges.ToArray(), blocks, model.RenderFace ), inlined );
	}

	static void ReplaceProperty( List<GraphProperty> properties, string id, GraphProperty replacement )
	{
		for ( var i = 0; i < properties.Count; i++ )
			if ( properties[i].Id == id ) { properties[i] = replacement; return; }
	}

	static string Unique( string prefix, HashSet<string> used )
	{
		if ( used.Add( prefix ) ) return prefix;
		for ( var i = 1; ; i++ )
		{
			var candidate = prefix + "_" + i.ToString( CultureInfo.InvariantCulture );
			if ( used.Add( candidate ) ) return candidate;
		}
	}

	static string SerializedGuid( JsonElement element )
	{
		var serialized = ShaderGraphDocument.String( element, "m_SerializedSubGraph" );
		if ( serialized.Length == 0 ) return string.Empty;
		try
		{
			using var json = JsonDocument.Parse( serialized );
			var guid = ShaderGraphDocument.String( ShaderGraphDocument.Child( json.RootElement, "subGraph" ), "guid" );
			return guid.Length == 32 && guid.All( Uri.IsHexDigit ) ? guid.ToLowerInvariant() : string.Empty;
		}
		catch ( JsonException ) { return string.Empty; }
	}

	sealed record SerializedSlot( int SlotId, string OutputName );

	static SerializedSlot[] ReadSlots( JsonElement element, int slotType, ShaderGraphDocument document )
	{
		var result = new List<SerializedSlot>();
		foreach ( var reference in ShaderGraphDocument.Refs( element, "m_Slots" ) )
		{
			var id = ShaderGraphDocument.Id( reference );
			if ( !document.TryGet( id, out var slot ) || (int)ShaderGraphDocument.Number( slot, "m_SlotType" ) != slotType ) continue;
			result.Add( new SerializedSlot( (int)ShaderGraphDocument.Number( slot, "m_Id" ),
				ShaderGraphDocument.String( slot, "m_ShaderOutputName" ) ) );
		}
		return result.ToArray();
	}

	static int[] ReadIntArray( JsonElement element, string name )
	{
		if ( element.ValueKind != JsonValueKind.Object || !element.TryGetProperty( name, out var array ) || array.ValueKind != JsonValueKind.Array )
			return Array.Empty<int>();
		return array.EnumerateArray().Where( v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32( out _ ) )
			.Select( v => v.GetInt32() ).ToArray();
	}

	static string[] ReadStringArray( JsonElement element, string name )
	{
		if ( element.ValueKind != JsonValueKind.Object || !element.TryGetProperty( name, out var array ) || array.ValueKind != JsonValueKind.Array )
			return Array.Empty<string>();
		return array.EnumerateArray().Where( v => v.ValueKind == JsonValueKind.String ).Select( v => v.GetString() ).ToArray();
	}

	static GraphProperty FindProperty( ShaderGraphDocument document, GraphModel model, int[] propertyIds, string[] propertyGuids, SerializedSlot input )
	{
		var index = Array.IndexOf( propertyIds, input.SlotId );
		if ( index >= 0 && index < propertyGuids.Length )
		{
			var byGuid = model.Properties.FirstOrDefault( p =>
			{
				document.TryGet( p.Id, out var obj );
				return string.Equals( ShaderGraphDocument.String( ShaderGraphDocument.Child( obj, "m_Guid" ), "m_GuidSerialized" ),
					propertyGuids[index], StringComparison.OrdinalIgnoreCase );
			} );
			if ( byGuid != null ) return byGuid;
		}
		var name = input.OutputName;
		if ( name.Length == 0 ) return null;
		return model.Properties.FirstOrDefault( p => string.Equals( p.Reference, name, StringComparison.Ordinal ) )
			?? model.Properties.FirstOrDefault( p => string.Equals( p.Reference, name, StringComparison.OrdinalIgnoreCase ) );
	}

	static (string FromNode, int FromSlot)? FindOutputSource( GraphModel model, IReadOnlyList<GraphNode> outputNodes, int slotId, string name )
	{
		foreach ( var output in outputNodes )
		{
			var named = model.Edges.FirstOrDefault( e => e.ToNode == output.Id &&
				output.Slots.Any( s => s.SlotId == e.ToSlot && s.SlotType == 0 &&
					string.Equals( s.OutputName, name, StringComparison.OrdinalIgnoreCase ) && name.Length > 0 ) );
			if ( named != default ) return ( named.FromNode, named.FromSlot );
			var numeric = model.Edges.FirstOrDefault( e => e.ToNode == output.Id && e.ToSlot == slotId );
			if ( numeric != default ) return ( numeric.FromNode, numeric.FromSlot );
		}
		return null;
	}

	static string AddStubNode( GraphNode site, List<GraphNode> nodes, HashSet<string> used, int outputSlot )
	{
		var id = Unique( site.Id + "_stub", used );
		var slots = site.Slots.Where( s => s.SlotType == 1 ).Select( s =>
			new GraphSlot( Unique( id + "_" + s.Id, used ), s.SlotId, 1, string.Empty, 0, 0, Array.Empty<double>() ) ).ToArray();
		if ( slots.Length == 0 ) slots = new[] { new GraphSlot( Unique( id + "_out", used ), outputSlot, 1, string.Empty, 0, 0, Array.Empty<double>() ) };
		nodes.Add( new GraphNode( id, "Vector1Node", "SubgraphStub", slots, string.Empty, 0, string.Empty, 0, 0, 0, Array.Empty<double>() ) );
		return id;
	}

	static void Stub( ref List<GraphNode> nodes, ref List<GraphEdge> edges, HashSet<string> used,
		ICollection<ShaderGraphDiagnostic> diagnostics, GraphNode site, string code, string message )
	{
		diagnostics.Add( new( code, site.Id, SubGraphNodeType, message ) );
		var stubId = AddStubNode( site, nodes, used, site.Slots.FirstOrDefault()?.SlotId ?? 1 );
		foreach ( var edge in edges.Where( e => e.FromNode == site.Id ).ToArray() )
			edges.Add( new GraphEdge( stubId, edge.FromSlot, edge.ToNode, edge.ToSlot ) );
		nodes.Remove( site );
		foreach ( var edge in edges.Where( e => e.FromNode == site.Id || e.ToNode == site.Id ).ToArray() ) edges.Remove( edge );
	}

	static void ReportDropdowns( JsonElement element, ShaderGraphDocument document, GraphNode site, ICollection<ShaderGraphDiagnostic> diagnostics )
	{
		var dropdowns = ReadStringArray( element, "m_Dropdowns" );
		var selected = ReadStringArray( element, "m_DropdownSelectedEntries" );
		for ( var i = 0; i < dropdowns.Length; i++ )
		{
			var choice = i < selected.Length ? selected[i] : string.Empty;
			var known = document.Objects.Any( o => ShaderGraphDocument.ShortType( o ) == "ShaderDropdown" &&
				string.Equals( ShaderGraphDocument.String( o, "m_DefaultReferenceName" ), dropdowns[i], StringComparison.OrdinalIgnoreCase ) );
			diagnostics.Add( new( UnsupportedCode, site.Id, SubGraphNodeType,
				$"Subgraph dropdown override '{dropdowns[i]}' = '{choice}' " +
				( known ? "cannot be applied by the S3 inliner yet; the subgraph default was kept."
					: "has no matching ShaderDropdown in the subgraph; the subgraph default was kept." ) ) );
		}
	}
}
