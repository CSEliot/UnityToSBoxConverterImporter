using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ImportUnityPackage;

/// <summary>Resolves renderer/slot assignments from prefab data, independently of publisher or material filenames.</summary>
internal static class UnityPrefabBindings
{
	sealed class Candidate( string path )
	{
		internal readonly string Path = path;
		internal readonly Dictionary<string, HashSet<string>> Slots = new( StringComparer.OrdinalIgnoreCase );
		internal readonly Dictionary<string, Dictionary<string, HashSet<string>>> MeshSlots = new( StringComparer.OrdinalIgnoreCase );
		internal readonly HashSet<string> Materials = new( StringComparer.OrdinalIgnoreCase );
		internal readonly HashSet<string> CollisionMeshes = new( StringComparer.OrdinalIgnoreCase );
		internal readonly HashSet<string> ConvexCollisionMeshes = new( StringComparer.OrdinalIgnoreCase );
		internal readonly List<string> Warnings = new();
		internal bool HasOverrides;
		/// <summary>The skinned meshes this prefab shows (active object, enabled renderer).</summary>
		internal readonly HashSet<string> VisibleSkinnedMeshes = new( StringComparer.OrdinalIgnoreCase );
		internal bool HasSkinnedRenderers;
	}
	static string GuidOf( string reference ) => Regex.Match( reference, @"\bguid:\s*([a-fA-F0-9]{32})" ).Groups[1].Value;
	static long IdOf( string reference ) => long.TryParse( Regex.Match( reference, @"\bfileID:\s*(-?[0-9]+)" ).Groups[1].Value, out var id ) ? id : 0;
	static string Field( string text, string name ) => Regex.Match( text, @"(?m)^\s*" + Regex.Escape( name ) + @":\s*\{([^}\r\n]*)\}" ).Groups[1].Value;

	/// <summary>Unity folds long YAML references onto the next line; read both forms before using a fileID/guid.</summary>
	static string Reference( string body, string name )
	{
		var match = Regex.Match( body, @"(?m)^\s*" + Regex.Escape( name ) + @":[ \t]*(?<value>[^\r\n]*)" );
		if ( !match.Success ) return "";
		var value = match.Groups["value"].Value.Trim();
		if ( value.Length == 0 && match.Index + match.Length < body.Length )
		{
			var folded = Regex.Match( body[(match.Index + match.Length)..], @"^\s*\r?\n[ \t]*(?<value>\S[^\r\n]*)" );
			if ( folded.Success ) value = folded.Groups["value"].Value.Trim();
		}
		return value;
	}

	/// <summary>
	/// Capture a YAML block by INDENTATION DEPTH, not by a field-name lookahead: the latter stops at the
	/// first nested m_* child and silently drops the rest of a block. Returns trimmed lines.
	/// </summary>
	static string[] BlockLines( string body, string field )
	{
		var lines = body.Replace( "\r\n", "\n" ).Split( '\n' );
		var start = -1;
		var indent = 0;
		for ( var i = 0; i < lines.Length; i++ )
		{
			var trimmed = lines[i].TrimStart( ' ', '\t' );
			if ( !trimmed.StartsWith( field + ":", StringComparison.Ordinal ) ) continue;
			start = i + 1;
			indent = lines[i].Length - trimmed.Length;
			break;
		}
		if ( start < 0 ) return Array.Empty<string>();
		var captured = new List<string>();
		for ( var i = start; i < lines.Length; i++ )
		{
			var trimmed = lines[i].TrimStart( ' ', '	' );
			// Unity writes sequence items ("- ...") at the SAME indent as their key; they belong
			// to the block even though a plain same-indent field would end it.
			if ( trimmed.Length == 0 ) continue;
			var depth = lines[i].Length - trimmed.Length;
			if ( depth < indent || ( depth == indent && !trimmed.StartsWith( "-", StringComparison.Ordinal ) ) ) break;
			captured.Add( trimmed );
		}
		return captured.ToArray();
	}

	/// <summary>
	/// Identifies which FBX mesh a prefab's mesh reference points at. Modern Unity hashes the
	/// mesh's hierarchy path; pre-2018 Unity uses recycle IDs listed in the model's own metadata.
	/// </summary>
	static UnityModel.RendererBinding Binding( UnityAsset asset, long meshId )
	{
		var model = asset.ModelInfo;
		var hashed = model.RendererSlots.Values.Where( b => UnityFileId.Hash( "Type:Mesh->" + b.Mesh + "0" ) == meshId ).ToArray();
		if ( hashed.Length == 1 ) return hashed[0];
		if ( hashed.Length > 1 || !model.RecycleNames.TryGetValue( meshId, out var name ) ) return null;
		var recycled = model.RendererSlots.Values.Where( b => b.Mesh.Equals( name, StringComparison.Ordinal ) ).ToArray();
		return recycled.Length == 1 ? recycled[0] : null;
	}

	/// <summary>
	/// The FBX mesh a model-prefab renderer id draws. Unity's recycle map pairs each 2300000+2n renderer with
	/// the mesh sub-asset named after its object, which is the same mesh the wrapper's override addresses
	/// (see UnityModel.FixedRendererMeshes). Without that map the id order is all there is, which only a
	/// single-mesh model makes unambiguous, so anything else stays unidentified rather than guessed.
	/// </summary>
	internal static UnityModel.RendererBinding WrapperRenderer( UnityAsset asset, long rendererId, out int index )
	{
		index = rendererId >= 2300000 && rendererId < 2400000 && (rendererId - 2300000) % 2 == 0 ? (int)((rendererId - 2300000) / 2) : -1;
		if ( index < 0 ) return null;
		var model = asset.ModelInfo;
		if ( model.FixedRendererMeshes.TryGetValue( rendererId, out var mesh ) )
			return model.RendererSlots.Values.FirstOrDefault( b => b.Mesh.Equals( mesh, StringComparison.Ordinal ) )
				?? new UnityModel.RendererBinding( mesh, Array.Empty<string>() );
		if ( model.FixedRendererMeshes.Count > 0 ) return null;
		// Without a recycle map the id order is not recoverable; a single-renderer model is unambiguous.
		if ( model.RendererSlots.Count == 1 ) { index = 0; return model.RendererSlots.Values.First(); }
		if ( model.Meshes.Count == 1 ) { index = 0; return new UnityModel.RendererBinding( model.Meshes[0], Array.Empty<string>() ); }
		return null;
	}

	/// <summary>
	/// The index into a ModelRenderer's Materials list for one slot of a generated model: the model's own
	/// material order, which is what ModelDoc compiles and what the renderer's indexed overrides address.
	/// </summary>
	internal static int? WrapperMaterialSlot( UnityAsset asset, UnityModel.RendererBinding binding, int slot )
	{
		var slots = binding.EffectiveSlots.ToArray();
		if ( slot < 0 || slot >= slots.Length ) return null;
		var rendered = asset.ModelInfo.RenderedMaterials;
		var index = Array.FindIndex( rendered, s => s.Equals( slots[slot], StringComparison.OrdinalIgnoreCase ) );
		return index < 0 ? null : index;
	}

	internal static void Apply( UnityArchive archive )
	{
		var models = archive.Assets.Where( a => a.Kind == UnityAssetKind.Model ).ToDictionary( a => a.Guid, StringComparer.OrdinalIgnoreCase );
		var materialIds = archive.Assets.Where( a => a.Kind == UnityAssetKind.Material ).Select( a => a.Guid ).ToHashSet( StringComparer.OrdinalIgnoreCase );
		// A warning names the materials that compete for a slot, so a reader can act on it without the package.
		var materialNames = archive.Assets.Where( a => a.Kind == UnityAssetKind.Material ).ToDictionary( a => a.Guid, a => Path.GetFileNameWithoutExtension( a.Path ), StringComparer.OrdinalIgnoreCase );
		var candidates = new Dictionary<string, List<Candidate>>( StringComparer.OrdinalIgnoreCase );
		var visible = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var colliders = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var prefab in archive.Assets.Where( a => a.Path.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase ) ) )
		{
			if ( new FileInfo( prefab.Source ).Length > 16 * 1024 * 1024 ) continue;
			var text = File.ReadAllText( prefab.Source );
			var local = new Dictionary<string, Candidate>( StringComparer.OrdinalIgnoreCase );
			Candidate For( string guid )
			{
				if ( !local.TryGetValue( guid, out var candidate ) ) local[guid] = candidate = new( prefab.Path );
				return candidate;
			}
			void Assign( string guid, UnityModel.RendererBinding binding, int index, string material )
			{
				var candidate = For( guid ); candidate.HasOverrides = true;
				var model = models[guid].ModelInfo;
				if ( binding == null ) { candidate.Warnings.Add( "A prefab material override targets an unsupported or unidentified renderer; no slot was guessed." ); return; }
				// ModelDoc currently imports only LOD0 when present. Other LOD overrides must not change its slots.
				if ( model.HighestDetailMeshes.Length > 0 && !model.HighestDetailMeshes.Contains( binding.Mesh ) ) return;
				// A Unity material index can name a declared slot the FBX binding list does not expose
				// (implicit slots, or an index into RenderedMaterials). Accept it when it maps cleanly.
				var mapped = index >= 0 ? WrapperMaterialSlot( models[guid], binding, index ) : null;
				if ( mapped == null && ( index < 0 || index >= Math.Max( 1, binding.Slots.Length ) ) )
				{
					// ModelDoc imports LOD0 only. An override aimed at LOD01+ whose LOD0 counterpart
					// already resolves is not a slot conflict: nothing from that mesh is generated.
					var lod = Regex.Match( binding.Mesh, @"(?i)_lod(\d+)$" );
					var stem = UnityModel.LodBase( binding.Mesh );
					bool lowerLodResolves = lod.Success && lod.Groups[1].Value != "0" &&
						candidate.MeshSlots.Any( m =>
							UnityModel.LodBase( m.Key ).Equals( stem, StringComparison.OrdinalIgnoreCase ) &&
							UnityModel.LodBase( m.Key ).Length != m.Key.Length &&
							m.Value.Values.SelectMany( v => v ).Any( materialIds.Contains ) );
					if ( lowerLodResolves ) return;
					candidate.Warnings.Add( $"A prefab material override puts '{materialNames.GetValueOrDefault( material, material )}' in slot {index} of mesh '{binding.Mesh}', which the FBX gives no material slot for." );
					// Extra Unity material passes cannot be represented by this mesh's implicit slot.
					if ( binding.Slots.Length == 0 )
					{
						if ( !candidate.Slots.TryGetValue( binding.Mesh, out var invalid ) ) candidate.Slots[binding.Mesh] = invalid = new();
						invalid.Add( "" );
					}
					return;
				}
				var slot = binding.Slots.Length == 0 ? binding.Mesh : binding.Slots[index];
				if ( !candidate.Slots.TryGetValue( slot, out var values ) ) candidate.Slots[slot] = values = new( StringComparer.OrdinalIgnoreCase );
				values.Add( material );
				// Record the same assignment per mesh: several meshes can share one FBX material
				// but take different Unity materials, which a single ModelDoc remap table cannot express.
				if ( !candidate.MeshSlots.TryGetValue( binding.Mesh, out var meshSlots ) ) candidate.MeshSlots[binding.Mesh] = meshSlots = new( StringComparer.OrdinalIgnoreCase );
				if ( !meshSlots.TryGetValue( slot, out var meshValues ) ) meshSlots[slot] = meshValues = new( StringComparer.OrdinalIgnoreCase );
				meshValues.Add( material );
				if ( materialIds.Contains( material ) ) candidate.Materials.Add( material );
			}
			var blocks = Regex.Matches( text, @"(?ms)^--- !u!(?<type>[0-9]+) &(?<id>-?[0-9]+)[^\r\n]*\r?\n(?<body>.*?)(?=^--- !u!|\z)" ).Cast<Match>()
				.Select( m => (Type: m.Groups["type"].Value, Id: long.TryParse( m.Groups["id"].Value, out var id ) ? id : 0, Body: m.Groups["body"].Value) ).ToArray();
			// A model wrapper stores its whole content as one PrefabInstance of an FBX and has no Transform of its
			// own; its overrides and colliders then address Unity's fixed model-prefab ids (100000, 400000,
			// 2300000+2n) instead of blocks that appear in the file.
			var hasRootTransform = blocks.Any( b => b.Type is "4" or "224" && Regex.IsMatch( b.Body, @"(?m)^\s*m_Father:" ) && IdOf( Field( b.Body, "m_Father" ) ) == 0 );
			// A skinned mesh shows in Unity when its object and every parent are active; the parent chain runs through the transforms.
			var inactive = blocks.Where( b => b.Type == "1" && Regex.IsMatch( b.Body, @"(?m)^\s*m_IsActive:\s*0\s*$" ) ).Select( b => b.Id ).ToHashSet();
			var transformObject = blocks.Where( b => b.Type is "4" or "224" ).GroupBy( b => b.Id ).ToDictionary( g => g.Key, g => IdOf( Field( g.First().Body, "m_GameObject" ) ) );
			var parentObject = blocks.Where( b => b.Type is "4" or "224" ).GroupBy( b => IdOf( Field( b.Body, "m_GameObject" ) ) )
				.ToDictionary( g => g.Key, g => transformObject.GetValueOrDefault( IdOf( Field( g.First().Body, "m_Father" ) ) ) );
			bool ActiveInHierarchy( long objectId )
			{
				for ( var seen = new HashSet<long>(); objectId != 0 && seen.Add( objectId ); objectId = parentObject.GetValueOrDefault( objectId ) )
					if ( inactive.Contains( objectId ) ) return false;
				return true;
			}
			var filters = new Dictionary<long, List<string>>();
			var rendererBlocks = blocks.Where( b => b.Type == "23" ).ToDictionary( b => b.Id, b => b );
			// Task 36, SOURCE-RECOVERED: Unity's !u!205 LODGroup says which material the furthest LOD
			// actually uses. This is separate from Assign(): that path deliberately discards every
			// renderer that is not on an LOD0 mesh, so its slot tables cannot describe a card slot.
			void ReadLodGroups()
			{
				foreach ( var group in blocks.Where( b => b.Type == "205" ) )
				{
					var entries = new List<List<long>>();
					List<long> current = null;
					var lodLines = BlockLines( group.Body, "m_LODs" );
					for ( var i = 0; i < lodLines.Length; i++ )
					{
						var line = lodLines[i];
						if ( line.StartsWith( "- screenRelativeHeight:", StringComparison.Ordinal ) )
						{
							current = new List<long>();
							entries.Add( current );
							continue;
						}
						if ( current == null || !line.StartsWith( "- renderer:", StringComparison.Ordinal ) ) continue;
						// Unity folds long YAML references across two lines; join before reading the fileID.
						if ( IdOf( line ) == 0 && i + 1 < lodLines.Length && lodLines[i + 1].StartsWith( "fileID:", StringComparison.Ordinal ) ) line += " " + lodLines[++i];
						var id = IdOf( line["- renderer:".Length..] );
						if ( id != 0 ) current.Add( id );
					}
					// Entry order is Unity's own LOD order: last = furthest (smallest screenRelativeHeight).
					if ( entries.Count < 2 ) continue;
					// A LOD entry can list several renderers: Synty trees keep canopy + branches in every
					// near level. Resolve EACH renderer on its own, because requiring one entry-wide
					// mesh/material would discard the single-renderer billboard card at the furthest level.
					List<(string Model, string Mesh, string Material, long Renderer)> ResolveEntry( List<long> renderers )
					{
						var resolved = new List<(string Model, string Mesh, string Material, long Renderer)>();
						foreach ( var id in renderers )
						{
							if ( !rendererBlocks.TryGetValue( id, out var rendererBlock ) ) continue;
							var gameObject = IdOf( Reference( rendererBlock.Body, "m_GameObject" ) );
							if ( !filters.TryGetValue( gameObject, out var meshRefs ) || meshRefs.Count != 1 ) continue;
							if ( !models.TryGetValue( GuidOf( meshRefs[0] ), out var asset ) ) continue;
							if ( Binding( asset, IdOf( meshRefs[0] ) ) is not { } binding ) continue;
							var assigned = GuidOf( string.Join( " ", BlockLines( rendererBlock.Body, "m_Materials" ) ) );
							if ( assigned.Length == 0 || !materialIds.Contains( assigned ) ) continue;
							resolved.Add( (asset.Guid, binding.Mesh, assigned, id) );
						}
						return resolved;
					}
					var levels = entries.Select( ResolveEntry ).ToArray();
					var card = levels[^1].FirstOrDefault();
					// Only a furthest entry that itself draws more than one (mesh, material) is genuinely
					// ambiguous. A multi-renderer LOD0 is normal and must not gate the card.
					var cardMeshes = levels[^1].Select( r => r.Mesh ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
					var cardMaterials = levels[^1].Select( r => r.Material ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
					var cardModels = levels[^1].Select( r => r.Model ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
					if ( cardMeshes.Length == 0 )
					{
						// A furthest entry that names renderers but resolves none is a real regression, not a
						// silent no-op. Attach the report to the nearest resolved family owner when possible.
						if ( levels[^1].Count > 0 )
						{
							var owner = levels.SelectMany( l => l ).Select( r => r.Model ).FirstOrDefault();
							if ( owner != null && models.TryGetValue( owner, out var unresolvedModel ) )
							{
								var issue = new UnityModel.LodCardIssue( prefab.Path, "", "",
									"The furthest LODGroup entry names renderers but none resolved to a mesh and material; no card slot was guessed." );
								if ( !unresolvedModel.ModelInfo.LodMaterialIssues.Contains( issue ) )
									unresolvedModel.ModelInfo.LodMaterialIssues.Add( issue );
							}
						}
						continue; // no card to record
					}
					if ( cardMeshes.Length > 1 || cardMaterials.Length > 1 || cardModels.Length > 1 )
					{
						var owner = cardModels.FirstOrDefault() ?? levels.SelectMany( l => l ).Select( r => r.Model ).FirstOrDefault();
						if ( owner == null || !models.TryGetValue( owner, out var ownerModel ) ) continue;
						var issue = new UnityModel.LodCardIssue( prefab.Path, cardMeshes[0], cardMaterials.FirstOrDefault() ?? "",
							"The furthest LODGroup entry resolves to more than one mesh or material; no card slot was guessed." );
						if ( !ownerModel.ModelInfo.LodMaterialIssues.Contains( issue ) ) ownerModel.ModelInfo.LodMaterialIssues.Add( issue );
						continue;
					}
					// Compare against the near renderer drawing the SAME LOD family: LodBase strips the
					// _LODn suffix, so the canopy LOD0 matches the card while Branches_LOD0 does not.
					// Prefer LOD0, fall back to the nearest lower level of that family, and when no peer
					// exists at all still record the card instead of losing its material.
					(string Model, string Mesh, string Material, long Renderer)? FamilyPeer( int level )
					{
						foreach ( var renderer in levels[level] )
							if ( renderer.Model.Equals( card.Model, StringComparison.OrdinalIgnoreCase ) &&
								UnityModel.LodBase( renderer.Mesh ).Equals( UnityModel.LodBase( card.Mesh ), StringComparison.OrdinalIgnoreCase ) )
								return renderer;
						return null;
					}
					var peer = FamilyPeer( 0 );
					for ( var i = entries.Count - 2; i > 0 && peer == null; i-- ) peer = FamilyPeer( i );
					if ( peer is { } near && near.Material.Equals( card.Material, StringComparison.OrdinalIgnoreCase ) ) continue;
					if ( !models.TryGetValue( card.Model, out var targetModel ) ) continue;
					var target = targetModel.ModelInfo;
					if ( target.LodMaterialGuids.TryGetValue( card.Mesh, out var previous ) )
					{
						if ( previous.Equals( card.Material, StringComparison.OrdinalIgnoreCase ) ) continue;
						var conflict = new UnityModel.LodCardIssue( prefab.Path, card.Mesh, card.Material,
							$"Conflicting furthest-LOD material guid '{previous}' was already recorded; no value was overwritten." );
						if ( !target.LodMaterialIssues.Contains( conflict ) ) target.LodMaterialIssues.Add( conflict );
						continue;
					}
					target.LodMaterialGuids[card.Mesh] = card.Material;
				}
			}
			var colliderObjects = new HashSet<long>();
			var convexObjects = new HashSet<long>();
			foreach ( var block in blocks )
			{
				var mesh = Reference( block.Body, "m_Mesh" );
				var guid = GuidOf( mesh );
				if ( block.Type == "64" )
				{
					if ( models.ContainsKey( guid ) )
					{
						colliders.Add( guid );
						// A wrapper's MeshCollider names the FBX sub-asset it collides with, which is the only
						// collision evidence such a file carries: it has no MeshFilter to pair the collider with.
						if ( !hasRootTransform && Binding( models[guid], IdOf( mesh ) ) is UnityModel.RendererBinding colliderMesh )
						{
							var collided = For( guid );
							collided.CollisionMeshes.Add( colliderMesh.Mesh );
							if ( Regex.IsMatch( block.Body, @"(?m)^\s*m_Convex:\s*1\s*$" ) ) collided.ConvexCollisionMeshes.Add( colliderMesh.Mesh );
						}
					}
					// Unity usually points a MeshCollider at a baked convex .asset, so the mesh it gets
					// collision for is identified by the MeshFilter sharing its GameObject, not by this reference.
					var owner = IdOf( Field( block.Body, "m_GameObject" ) );
					if ( owner != 0 ) colliderObjects.Add( owner );
					if ( owner != 0 && Regex.IsMatch( block.Body, @"(?m)^\s*m_Convex:\s*1\s*$" ) ) convexObjects.Add( owner );
				}
				if ( block.Type is "33" or "137" && models.ContainsKey( guid ) )
				{
					visible.Add( guid );
					if ( block.Type == "33" )
					{
						var gameObject = IdOf( Field( block.Body, "m_GameObject" ) );
						if ( gameObject == 0 ) continue;
						if ( !filters.TryGetValue( gameObject, out var list ) ) filters[gameObject] = list = new();
						list.Add( mesh );
					}
					// Which skinned meshes each prefab shows decides how the generated model lays out its bodygroups.
					else if ( Binding( models[guid], IdOf( mesh ) ) is { } skinned && models[guid].ModelInfo.SkinnedMeshes.Contains( skinned.Mesh ) )
					{
						var candidate = For( guid );
						candidate.HasSkinnedRenderers = true;
						if ( ActiveInHierarchy( IdOf( Field( block.Body, "m_GameObject" ) ) ) && !Regex.IsMatch( block.Body, @"(?m)^\s*m_Enabled:\s*0\s*$" ) )
							candidate.VisibleSkinnedMeshes.Add( skinned.Mesh );
					}
				}
				if ( block.Type == "1001" )
				{
					var source = GuidOf( Field( block.Body, "m_SourcePrefab" ) );
					if ( models.ContainsKey( source ) ) visible.Add( source );
				}
			}
			// Needs the MeshFilter table built above; the LODGroup block can precede its renderers.
			ReadLodGroups();
			foreach ( Match modification in Regex.Matches( text, @"(?ms)^\s*- target:\s*\{(?<target>[^}]+)\}\s*\r?\n(?<body>.*?)(?=^\s*- target:|^--- !u!|\z)" ) )
			{
				var target = modification.Groups["target"].Value;
				var guid = GuidOf( target );
				var property = Regex.Match( modification.Groups["body"].Value, @"propertyPath:\s*m_Materials\.Array\.data\[([0-9]+)\]" );
				if ( !property.Success || !models.TryGetValue( guid, out var asset ) ) continue;
				visible.Add( guid );
				if ( !int.TryParse( property.Groups[1].Value, out var index ) ) continue;
				var targetId = IdOf( target );
				// A wrapper's override names a fixed model-prefab renderer id (2300000+2n), not a block.
				var binding = asset.ModelInfo.RendererSlots.GetValueOrDefault( targetId )
					?? (hasRootTransform ? null : WrapperRenderer( asset, targetId, out _ ));
				// A model root object that carries no mesh draws nothing, and a renderer whose mesh the file no longer
				// carries has no slot either; both are identified, so neither is an unidentified-renderer warning.
				if ( binding == null && (asset.ModelInfo.RendererlessObjects.Contains( targetId ) || asset.ModelInfo.StaleRenderers.Contains( targetId )) ) continue;
				Assign( guid, binding, index, GuidOf( Field( modification.Groups["body"].Value, "objectReference" ) ) );
			}
			// Explicit MeshRenderer + MeshFilter (or SkinnedMeshRenderer) blocks in non-variant prefabs.
			foreach ( var block in blocks.Where( b => b.Type is "23" or "137" ) )
			{
				var refs = block.Type == "137" ? new[] { Field( block.Body, "m_Mesh" ) } :
					filters.GetValueOrDefault( IdOf( Field( block.Body, "m_GameObject" ) ) )?.ToArray() ?? Array.Empty<string>();
				if ( refs.Length != 1 || !models.TryGetValue( GuidOf( refs[0] ), out var asset ) ) continue;
				var slots = Regex.Match( block.Body, @"(?m)^\s*m_Materials:[ \t]*\r?\n(?<items>(?:[ \t]*- \{[^}\r\n]*\}[ \t]*\r?\n)+)" );
				if ( !slots.Success ) continue;
				var binding = Binding( asset, IdOf( refs[0] ) );
				var index = 0;
				foreach ( Match reference in Regex.Matches( slots.Groups["items"].Value, @"\{([^}]+)\}" ) ) Assign( asset.Guid, binding, index++, GuidOf( reference.Value ) );
			}
			// A MeshCollider beside a MeshFilter is the only per-mesh collision evidence a prefab carries.
			foreach ( var (owner, meshes) in filters.Where( f => colliderObjects.Contains( f.Key ) ) )
			{
				if ( meshes.Count != 1 || !models.TryGetValue( GuidOf( meshes[0] ), out var asset ) ) continue;
				if ( Binding( asset, IdOf( meshes[0] ) ) is UnityModel.RendererBinding collided )
				{
					For( asset.Guid ).CollisionMeshes.Add( collided.Mesh );
					if ( convexObjects.Contains( owner ) ) For( asset.Guid ).ConvexCollisionMeshes.Add( collided.Mesh );
				}
			}
			// Keep the prior single-model fallback for legacy prefabs without renderer-slot evidence.
			var references = UnityMaterial.References( text ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
			var modelIds = references.Where( g => models.ContainsKey( g ) && (!colliders.Contains( g ) || visible.Contains( g )) ).ToArray();
			if ( modelIds.Length == 1 && !For( modelIds[0] ).HasOverrides )
				foreach ( var material in references.Where( materialIds.Contains ) ) For( modelIds[0] ).Materials.Add( material );
			foreach ( var (guid, candidate) in local )
			{
				if ( !candidates.TryGetValue( guid, out var list ) ) candidates[guid] = list = new();
				list.Add( candidate );
			}
		}
		foreach ( var (guid, list) in candidates )
		{
			var asset = models[guid]; var model = asset.ModelInfo;
			var named = list.Where( p => Path.GetFileNameWithoutExtension( p.Path ).Equals( Path.GetFileNameWithoutExtension( asset.Path ), StringComparison.OrdinalIgnoreCase ) ).ToArray();
			var chosen = named.Length > 0 ? named : list.ToArray();
			// Resolve per mesh first: two meshes sharing one FBX material may take different Unity
			// materials, which looks like a slot conflict but is expressible as one model per mesh.
			foreach ( var mesh in chosen.SelectMany( c => c.MeshSlots.Keys ).Distinct( StringComparer.OrdinalIgnoreCase ) )
			{
				var perMesh = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
				foreach ( var slot in chosen.SelectMany( c => c.MeshSlots.GetValueOrDefault( mesh )?.Keys ?? Enumerable.Empty<string>() ).Distinct( StringComparer.OrdinalIgnoreCase ) )
				{
					var values = chosen.SelectMany( c => c.MeshSlots.GetValueOrDefault( mesh )?.GetValueOrDefault( slot ) ?? new HashSet<string>() )
						.Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
					if ( values.Length == 1 && materialIds.Contains( values[0] ) ) perMesh[slot] = values[0];
				}
				if ( perMesh.Count > 0 ) model.MeshSlotMaterials[mesh] = perMesh;
			}
			foreach ( var slot in chosen.SelectMany( c => c.Slots.Keys ).Distinct( StringComparer.OrdinalIgnoreCase ) )
			{
				var values = chosen.SelectMany( c => c.Slots.GetValueOrDefault( slot ) ?? new HashSet<string>() ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
				if ( values.Length == 1 && materialIds.Contains( values[0] ) ) model.PrefabSlotMaterials[slot] = values[0];
				else
				{
					model.UnresolvedPrefabSlots.Add( slot );
					// A cross-mesh conflict is already expressed when each mesh takes one of the values
					// for THIS slot and ModelSplit writes one model per mesh. Compare per slot, not the
					// union of every slot on every mesh (which silently swallowed genuine conflicts).
					var perMesh = chosen.SelectMany( c => c.MeshSlots )
						.SelectMany( m => m.Value.TryGetValue( slot, out var perMeshValues ) ? perMeshValues : Enumerable.Empty<string>() )
						.Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
					if ( values.Length > 1 && values.All( materialIds.Contains ) && perMesh.Length == values.Length &&
						values.All( v => perMesh.Contains( v, StringComparer.OrdinalIgnoreCase ) ) ) continue;
					// Genuine single-mesh conflict: name the prefab asset that supplied each competing material.
					var competing = string.Join( " vs ", values.OrderBy( v => v, StringComparer.OrdinalIgnoreCase ).Select( v =>
						$"{materialNames.GetValueOrDefault( v, v )} ({string.Join( ", ", chosen.Where( c => c.Slots.GetValueOrDefault( slot )?.Contains( v, StringComparer.OrdinalIgnoreCase ) == true )
							.Select( c => Path.GetFileName( c.Path ) ).Distinct( StringComparer.OrdinalIgnoreCase ).OrderBy( n => n, StringComparer.OrdinalIgnoreCase ) )})" ) );
					model.AssignmentWarnings.Add( $"Prefab assignment for slot '{slot}' is missing or conflicting ({competing}); no material was guessed." );
				}
			}
			model.PrefabMaterials.AddRange( chosen.SelectMany( c => c.Materials ).Distinct( StringComparer.OrdinalIgnoreCase ) );
			foreach ( var mesh in chosen.SelectMany( c => c.CollisionMeshes ).Distinct( StringComparer.OrdinalIgnoreCase ) ) model.CollisionMeshes.Add( mesh );
			// A mesh is convex only if every prefab colliding with it says so.
			foreach ( var mesh in model.CollisionMeshes.Where( m => chosen.Where( c => c.CollisionMeshes.Contains( m ) ).All( c => c.ConvexCollisionMeshes.Contains( m ) ) ) ) model.ConvexCollisionMeshes.Add( mesh );
			model.AssignmentWarnings.AddRange( chosen.SelectMany( c => c.Warnings ).Distinct() );
			// Every prefab counts here, not just the ones named after the model: an outfit switch is only one if nobody shows two.
			foreach ( var candidate in list.Where( c => c.HasSkinnedRenderers ) )
				model.PrefabVisibleSkinnedMeshes.Add( candidate.VisibleSkinnedMeshes.OrderBy( m => m, StringComparer.OrdinalIgnoreCase ).ToArray() );
		}
		foreach ( var guid in colliders.Where( g => !visible.Contains( g ) ) ) models[guid].ModelInfo.CollisionOnly = true;
	}
}
