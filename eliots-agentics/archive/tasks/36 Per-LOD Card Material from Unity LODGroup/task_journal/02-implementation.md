# Task 36 — implementation journal (2026-11-27)

## What landed

Five seams, all on top of the already-landed uncommitted Tasks 37/38 changes (128 insertions in
`UnityImport.cs` / `UnityLod.cs` preserved; HEAD ccc1113):

1. `UnityModel.cs`: `LodCardIssue` record, `LodMaterialGuids` (mesh -> furthest LOD material guid)
   and `LodMaterialIssues`.
2. `UnityPrefabBindings.cs`: `Reference()` (two-line-fold-aware YAML scalar), `BlockLines()`
   (indentation-depth YAML block read; same-indent `- ` sequence items kept inside the block), and a
   bounded `!u!205` `m_LODs` reader invoked after the MeshFilter table is built. It resolves the first
   and last LOD renderers' `m_Materials[0]` guid through the existing models/filters/Binding/materialIds
   machinery and records only a genuine first-vs-last difference. Ambiguity is reported, never guessed.
   It does NOT use `Assign()`, which discards non-LOD0 renderers.
3. `UnityFbxRewrite.cs`: `LongProperty()` and `RewriteLodMaterials()`, which clones the FBX Material
   node under a fresh ID, names the clone with a SYNTHETIC `<slot>_card_<lod>` identifier, retargets only
   the target mesh's OO link, carries the clone's document/texture links, and serializes with the existing
   `ReadNode`/`Size`/`Write`/`Serialize` machinery. Ambiguous or missing slots throw `InvalidDataException`.
4. `UnityImport.cs`: tracks the current mesh source path across the pre-existing repaired/skinned stages;
   resolves the recovered card guid via `MaterialFor` into the already-generated `.vmat`; stages the
   rewritten FBX through `generatedFiles.Add( asset.Path, "iup_lodcards", ".fbx" )` and points
   `meshPath` at it; inserts the second remap AFTER declared-slot pruning and `InheritLowerLodSlots()`,
   and into the split `ModelGroup` that owns the furthest mesh when groups exist.
5. `lod-card-unresolved` issues name prefab, mesh and guid whenever the guid, vmat, mesh binding,
   FBX slot or clone is missing/ambiguous; those assets keep their previous mesh path and remaps.

## Compile gate (exact output, last run)

```
Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:01.73
BUILD_EXIT=0
```

Command: `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental -v:q`
This is the harness gate, which compiles `Editor/Core/*.cs` (0 warnings / 0 errors); no engine-dependent
`Editor/*.cs` GUI file was touched, so the offline editor compile gate is not in scope.

EOL/BOM verified after every edit: `UnityImport.cs` BOM-less LF (0 CRLF, 1316 LF); `UnityLod.cs`
BOM-less CRLF; `UnityModel.cs`, `UnityPrefabBindings.cs`, `UnityFbxRewrite.cs` BOM-less CRLF (CRLF count
equals LF count). The pinned spec's "all Core files are CRLF" is wrong for `UnityImport.cs`; per-file EOL
was preserved.

## Source-recovered vs SYNTHETIC vs NEW MAPPING

| Classification | Data |
|---|---|
| SOURCE-RECOVERED | `m_LODs` entry order and renderer fileIDs; each renderer's `m_GameObject`, MeshFilter `m_Mesh` guid/fileID, `m_Materials[0]` guid; FBX mesh node names; original FBX slot (`lambert2054`); already-generated card `.vmat` path resolved from that guid; prefab path |
| SYNTHETIC (invented; labelled in code comments and report) | slot name `<originalSlot>_card_<lod>` (e.g. `lambert2054_card_2`), cloned FBX Material object ID, staged filename suffix `_iup_lodcards` |
| NEW MAPPING (unchanged by this task) | Task 38's `UnityLod` screen-coverage switch distances; LOD mesh selection and LODGroup emission were not touched |

## Static evidence (no importer CLI, no harness import, no regeneration)

Independent Python re-derivation over `SM_Env_Tree_Fruit_01.prefab` using the same `BlockLines` rules:

```
LOD entries: [[6962542459512288726], [5944899567380154093], [3920303087830386076]]
FIRST renderer 6962542459512288726 gameObject 2657905270868901799 mesh ('5581325446013619422', '4e8aaaaf188060f48bc35472a587077f') material 78b7eb44ddfcb014f9f01e543c2a9151
FURTHEST renderer 3920303087830386076 gameObject 4987919353338166810 mesh ('-8690901931517563349', '4e8aaaaf188060f48bc35472a587077f') material d4b1f2133be4e1444a40f0170e369294
card vmat on disk: True
```

One real bug was caught and fixed by this probe: a same-indent `m_LODs:` sequence item was initially
dropped by the depth check; same-indent `- ` lines are now kept inside their block. After the fix the
probe recovers the three renderer ids and both distinct material guids.

Failing assertions (`task_journal/01-failing-assertions.md`) returned 0/7 before the edit. The four source
assertions (A4-A7) now hold on disk; the three generated-output assertions (A1-A3) still FAIL against
the stale `Assets/imported/` artifact, by design: this task is static-only and must not regenerate it.

## Fallback behaviour

- No `!u!205` block: `LodMaterialGuids` stays empty; no `RewriteLodMaterials` call, no staged FBX, no
  remap key, no new report line, no change to `RenderedMaterials`, `MeshSlotMaterials`, `ModelSplit`,
  `ModelDocument`, or switch distances. This is the byte-identity argument (verification deferred to the
  Director's import run under the 05:54 order).
- Furthest material equals LOD0's: nothing recorded.
- Unresolved material guid, missing generated card `.vmat`, renderer/mesh binding not unique, no unique
  FBX slot, ambiguous FBX node/slot, or non-binary FBX: `Issue(asset.Path, "lod-card-unresolved", ...)`
  naming prefab/mesh/guid, rewrite and remap skipped, previous bytes preserved.
- Split model families: the synthetic remap is added to the group whose `Meshes` contains the furthest
  mesh; no change to `ModelSplit`'s conflict rule or mesh selection.

## Honesty note

`Assets/imported/` is stale, gitignored and Director-owned. No deliverable here claims the Director's
editor view already shows the fix. The generated `.vmdl` will contain the second remap only after the
Director re-imports from fixed HEAD; the in-editor final-LOD look check stays a Director follow-up.
No git add/commit/push, no importer CLI, no verify_output.py, no byte-identity diff, no editor launch,
no new committed tooling.

## Exact diff (`git diff` for the four touched Core files at the time of writing)

Note: `UnityImport.cs` includes the pre-existing uncommitted Tasks 37/38 hunks as well as this task's
hunks; they were not modified or reformatted.

```
diff --git a/Editor/Core/UnityFbxRewrite.cs b/Editor/Core/UnityFbxRewrite.cs
index 1d105aa..d1e581b 100644
--- a/Editor/Core/UnityFbxRewrite.cs
+++ b/Editor/Core/UnityFbxRewrite.cs
@@ -162,6 +162,14 @@ internal static class UnityFbxRewrite
 
 	static string Text( byte[] property ) => property.Length >= 5 && property[0] == (byte)'S' ? Encoding.UTF8.GetString( property, 5, property.Length - 5 ) : null;
 	static long Integer( byte[] property ) => property.Length == 9 && property[0] == (byte)'L' ? BitConverter.ToInt64( property, 1 ) : 0;
+	static byte[] LongProperty( long value )
+	{
+		var property = new byte[9];
+		property[0] = (byte)'L';
+		BitConverter.GetBytes( value ).CopyTo( property, 1 );
+		return property;
+	}
+
 	static byte[] StringProperty( string text )
 	{
 		var bytes = Encoding.UTF8.GetBytes( text );
@@ -239,6 +247,75 @@ internal static class UnityFbxRewrite
 		if ( renamedBones.Count > 0 ) changes.Add( $"{renamedBones.Count} bones sharing a name made distinct ({string.Join( ", ", renamedBones )})" );
 	}
 
+	/// <summary>
+	/// Gives named LOD meshes their own FBX material slot. ModelDoc has no per-mesh material group
+	/// (engine/Definitions/modeldoc/ModelDocApp.def exposes only a model-global DefaultMaterialGroup),
+	/// so the only in-schema route is to DECLARE a second slot on the furthest LOD node and add a second
+	/// remap in the one global table. The slot names supplied here are SYNTHETIC identifiers; the mesh
+	/// names and original slot are SOURCE-RECOVERED from the FBX. Returns null for a non-binary FBX or
+	/// when nothing could be cloned; throws InvalidDataException when a target is ambiguous, never guesses.
+	/// </summary>
+	internal static byte[] RewriteLodMaterials( string source, IReadOnlyDictionary<string, string> meshSlots, out List<string> changes )
+	{
+		changes = new List<string>();
+		if ( meshSlots.Count == 0 ) return null;
+		var data = File.ReadAllBytes( source );
+		if ( data.Length < 27 + 13 || Encoding.ASCII.GetString( data, 0, Magic.Length ) != Magic ) return null;
+		var version = BitConverter.ToUInt32( data, 23 );
+		var wide = version >= 7500;
+		var pos = 27;
+		var roots = new List<Node>();
+		while ( ReadNode( data, ref pos, wide ) is Node node ) roots.Add( node );
+		if ( pos + 16 > data.Length ) throw new InvalidDataException( "FBX footer is missing." );
+		var footerId = data[pos..(pos + 16)];
+		var objects = roots.FirstOrDefault( n => n.Name == "Objects" );
+		var connections = roots.FirstOrDefault( n => n.Name == "Connections" );
+		if ( objects == null || connections == null ) throw new InvalidDataException( "FBX has no Objects/Connections node." );
+		static bool IsObject( Node n ) => n.Properties.Count >= 3 && n.Properties[0][0] == (byte)'L' && Text( n.Properties[1] ) != null && Text( n.Properties[2] ) != null;
+		var materials = objects.Children.Where( n => n.Name == "Material" && IsObject( n ) ).GroupBy( n => Integer( n.Properties[0] ) ).ToDictionary( g => g.Key, g => g.First() );
+		var meshes = objects.Children.Where( n => n.Name == "Model" && IsObject( n ) && Text( n.Properties[2] ) == "Mesh" )
+			.GroupBy( n => Integer( n.Properties[0] ) ).ToDictionary( g => g.Key, g => g.First() );
+		var taken = objects.Children.Where( IsObject ).Select( n => Integer( n.Properties[0] ) ).ToHashSet();
+		var links = connections.Children.Where( c => c.Name == "C" && c.Properties.Count >= 3 ).ToArray();
+		foreach ( var (mesh, synthetic) in meshSlots )
+		{
+			var owners = meshes.Values.Where( m => ObjectName( Text( m.Properties[1] ) ).Display.Equals( mesh, StringComparison.OrdinalIgnoreCase ) ).ToArray();
+			if ( owners.Length != 1 ) throw new InvalidDataException( $"mesh '{mesh}' is not one unambiguous FBX Model node." );
+			var meshId = Integer( owners[0].Properties[0] );
+			var connected = links.Where( c => Text( c.Properties[0] ) == "OO" && Integer( c.Properties[1] ) == meshId && materials.ContainsKey( Integer( c.Properties[2] ) ) )
+				.Select( c => Integer( c.Properties[2] ) ).Distinct().ToArray();
+			if ( connected.Length != 1 ) throw new InvalidDataException( $"mesh '{mesh}' does not have exactly one FBX material slot." );
+			var materialId = connected[0];
+			var original = materials[materialId];
+			var originalName = ObjectName( Text( original.Properties[1] ) );
+			var fresh = materialId + 0x1000000L;
+			while ( taken.Contains( fresh ) ) fresh++;
+			var clone = new Node { Name = "Material", Terminated = original.Terminated };
+			clone.Properties.AddRange( original.Properties.Select( p => (byte[])p.Clone() ) );
+			clone.Properties[0] = LongProperty( fresh );
+			clone.Properties[1] = StringProperty( synthetic + "\0\u0001" + originalName.Class );
+			objects.Children.Add( clone );
+			taken.Add( fresh );
+			// Direct OO link from the cloned slot to THIS mesh only; LOD0/LOD1 keep the original slot.
+			var template = links.First( c => Text( c.Properties[0] ) == "OO" && Integer( c.Properties[1] ) == meshId && Integer( c.Properties[2] ) == materialId );
+			var slotLink = new Node { Name = "C", Terminated = template.Terminated };
+			slotLink.Properties.AddRange( template.Properties.Select( p => (byte[])p.Clone() ) );
+			slotLink.Properties[1] = LongProperty( fresh );
+			connections.Children.Add( slotLink );
+			// Keep the clone's document and texture connections, which its original material declares.
+			foreach ( var link in links.Where( c => Integer( c.Properties[1] ) == materialId &&
+				!( Text( c.Properties[0] ) == "OO" && Integer( c.Properties[2] ) == meshId ) ) )
+			{
+				var extra = new Node { Name = "C", Terminated = link.Terminated };
+				extra.Properties.AddRange( link.Properties.Select( p => (byte[])p.Clone() ) );
+				extra.Properties[1] = LongProperty( fresh );
+				connections.Children.Add( extra );
+			}
+			changes.Add( $"SYNTHETIC slot '{synthetic}' cloned from recovered slot '{originalName.Display}' on mesh '{mesh}'" );
+		}
+		return changes.Count > 0 ? Serialize( data[..27], roots, wide, version, footerId ) : null;
+	}
+
 	static int Size( Node node, bool wide )
 	{
 		var record = wide ? 25 : 13;
diff --git a/Editor/Core/UnityImport.cs b/Editor/Core/UnityImport.cs
index a17fbad..ee659b5 100644
--- a/Editor/Core/UnityImport.cs
+++ b/Editor/Core/UnityImport.cs
@@ -120,6 +120,14 @@ public static class UnityImport
 		return result with { Warnings = result.Warnings.Concat( merge.CleanupWarnings ).Distinct().ToArray() };
 	}
 
+	/// <summary>Directory tail below the first segment (textures/, materials/) of a generated relative path.</summary>
+	static string OutputSubfolder( string path )
+	{
+		var dir = Path.GetDirectoryName( path )?.Replace( '\\', '/' ) ?? "";
+		var slash = dir.IndexOf( '/' );
+		return slash < 0 ? "" : dir.Substring( slash + 1 );
+	}
+
 	internal static ImportResult PrepareFiles( ImportPlan plan, string stageDirectory, string destination,
 		IProgress<ImportProgress> progress, CancellationToken cancel, ExtractTextureChannel extractChannel, ExtractTextureChannels extractChannels = null )
 	{
@@ -174,6 +182,35 @@ public static class UnityImport
 		}
 		var convertedMaterials = new Dictionary<string, UnityMaterial>( StringComparer.OrdinalIgnoreCase );
 		var materialPaths = MaterialOutputPaths( plan, textureSources );
+		// Task 38, NEW MAPPING source data: a Unity !u!205 LODGroup authors screenRelativeHeight
+		// and m_Size. Parse them once for the whole import, keyed by the FBX guid referenced by
+		// the prefab (preferring a prefab named after the model). Models with no LODGroup keep
+		// the legacy 0/50-step output byte-for-byte.
+		var lodModels = selected.Where( a => a.Kind == UnityAssetKind.Model ).ToArray();
+		var lodModelGuids = lodModels.Select( a => a.Guid ).ToHashSet( StringComparer.OrdinalIgnoreCase );
+		var lodModelPaths = lodModels.ToDictionary( a => a.Guid, a => a.Path, StringComparer.OrdinalIgnoreCase );
+		var prefabLodGroups = new Dictionary<string, (double Size, double[] Heights, string Prefab)>( StringComparer.OrdinalIgnoreCase );
+		foreach ( var prefab in selected.Where( a => a.Kind == UnityAssetKind.Prefab && File.Exists( a.Source ) ) )
+		{
+			var text = ReadText( prefab.Source );
+			foreach ( Match block in Regex.Matches( text, @"(?ms)^--- !u!205 &\d+[^\r\n]*\r?\n(?<body>.*?)(?=^--- !u!|\z)" ) )
+			{
+				var body = block.Groups["body"].Value;
+				var sizeMatch = Regex.Match( body, @"(?m)^\s*m_Size:\s*([-+0-9.eE]+)" );
+				var heights = Regex.Matches( body, @"(?m)^\s*-\s+screenRelativeHeight:\s*([-+0-9.eE]+)" )
+					.Select( h => double.TryParse( h.Groups[1].Value, System.Globalization.NumberStyles.Float,
+						System.Globalization.CultureInfo.InvariantCulture, out var v ) ? v : 0 ).ToArray();
+				if ( heights.Length == 0 || heights.Any( h => !double.IsFinite( h ) || h <= 0 ) ||
+					 !double.TryParse( sizeMatch.Groups[1].Value, System.Globalization.NumberStyles.Float,
+						System.Globalization.CultureInfo.InvariantCulture, out var size ) || !double.IsFinite( size ) || size <= 0 ) continue;
+				var refs = UnityMaterial.References( text ).Where( lodModelGuids.Contains ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
+				var named = refs.FirstOrDefault( g => Path.GetFileNameWithoutExtension( lodModelPaths[g] )
+					.Equals( Path.GetFileNameWithoutExtension( prefab.Path ), StringComparison.OrdinalIgnoreCase ) );
+				var guid = named ?? (refs.Length == 1 ? refs[0] : null);
+				// Ambiguous prefab-to-model bindings are skipped, never guessed.
+				if ( guid != null ) prefabLodGroups.TryAdd( guid, (size, heights, prefab.Path) );
+			}
+		}
 		var generatedModels = new Dictionary<(string Guid, string Mesh), string>();
 		// Each generated model's output path and ModelDoc text, for the mirrored variants instances with a negative scale need.
 		var modelOutputs = new Dictionary<string, (string Relative, string Text)>( StringComparer.OrdinalIgnoreCase );
@@ -340,14 +377,61 @@ public static class UnityImport
 				if ( planned.Vmdl )
 				{
 					var meshPath = DocumentPath( prefix + asset.Path );
+					var meshSourcePath = asset.Source;
 					if ( asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase ) && UnityFbxCompatibility.Normalize( asset.Source, cancel ) is byte[] normalized )
 					{
 						var repaired = generatedFiles.Add( asset.Path, "repaired", ".fbx" );
 						File.WriteAllBytes( repaired.File, UnityFbxRewrite.Sanitize( normalized ) ?? normalized );
 						meshPath = repaired.Reference;
+						meshSourcePath = repaired.File;
 						warnings.Add( $"{asset.Path}: removed an exact duplicate vertex array after a closing brace in a derived FBX; original source preserved." );
 					}
 					var info = asset.ModelInfo;
+					// Task 36: UnityPrefabBindings recovered the furthest LOD's own material guid from the
+					// !u!205 LODGroup. The slot name below is SYNTHETIC (invented), never Unity data; the
+					// mesh names, original slot and card .vmat path are SOURCE-RECOVERED.
+					var lodCardPrefab = prefabLodGroups.TryGetValue( asset.Guid, out var lodCardSource ) ? lodCardSource.Prefab : "unknown prefab";
+					var lodCardSlots = new Dictionary<string, (string Mesh, string Slot, string Path)>( StringComparer.OrdinalIgnoreCase );
+					foreach ( var (mesh, guid) in info.LodMaterialGuids )
+					{
+						var cardAsset = selected.FirstOrDefault( a => a.Kind == UnityAssetKind.Material && a.Guid.Equals( guid, StringComparison.OrdinalIgnoreCase ) );
+						var cardPath = cardAsset == null ? null : MaterialFor( cardAsset );
+						var owners = info.RendererSlots.Values.Where( b => b.Mesh.Equals( mesh, StringComparison.OrdinalIgnoreCase ) ).ToArray();
+						var originalSlot = owners.Length == 1 ? owners[0].EffectiveSlots.FirstOrDefault() : null;
+						if ( cardPath == null || originalSlot == null )
+						{
+							Issue( asset.Path, "lod-card-unresolved", $"{lodCardPrefab}: furthest-LOD mesh '{mesh}' material guid '{guid}' has no generated vmat or no unique FBX slot; skipping the card slot and remap." );
+							continue;
+						}
+						var synthetic = $"{Path.GetFileNameWithoutExtension( originalSlot )}_card_{UnityLod.Level( mesh ) ?? 0}"; // SYNTHETIC identifier
+						lodCardSlots[mesh] = (mesh, synthetic, cardPath);
+					}
+					foreach ( var issue in info.LodMaterialIssues )
+						Issue( asset.Path, "lod-card-unresolved", $"{issue.Prefab}: mesh '{issue.Mesh}', guid '{issue.Guid}': {issue.Reason}" );
+					if ( lodCardSlots.Count > 0 && asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase ) )
+					{
+						try
+						{
+							var slotMap = lodCardSlots.ToDictionary( kv => kv.Key, kv => kv.Value.Slot, StringComparer.OrdinalIgnoreCase );
+							if ( UnityFbxRewrite.RewriteLodMaterials( meshSourcePath, slotMap, out var cardChanges ) is byte[] cardFbx )
+							{
+								var cardCopy = generatedFiles.Add( asset.Path, "iup_lodcards", ".fbx" ); // SYNTHETIC staged filename suffix
+								File.WriteAllBytes( cardCopy.File, cardFbx );
+								meshPath = cardCopy.Reference;
+								information.Add( $"{asset.Path}: {string.Join( "; ", cardChanges )}; staged FBX copy, original source preserved." );
+							}
+							else
+							{
+								Issue( asset.Path, "lod-card-unresolved", $"{lodCardPrefab}: no FBX material slot was cloned for the furthest LOD; keeping the current mesh path." );
+								lodCardSlots.Clear();
+							}
+						}
+						catch ( InvalidDataException ex )
+						{
+							Issue( asset.Path, "lod-card-unresolved", $"{lodCardPrefab}: {ex.Message}; skipping the rewrite and its remap." );
+							lodCardSlots.Clear();
+						}
+					}
 					// ModelDoc names render meshes after FBX geometry objects, which Maya leaves unnamed and ModelDoc
 					// then merges into one "unnamed" mesh; a bodygroup can only switch meshes that carry their names.
 					if ( info.Skinned && asset.Path.EndsWith( ".fbx", StringComparison.OrdinalIgnoreCase ) )
@@ -359,6 +443,7 @@ public static class UnityImport
 								var skinnedCopy = generatedFiles.Add( asset.Path, "skinned", ".fbx" );
 								File.WriteAllBytes( skinnedCopy.File, rewritten );
 								meshPath = skinnedCopy.Reference;
+							meshSourcePath = skinnedCopy.File;
 								information.Add( $"{asset.Path}: the model imports a copy of the FBX with {string.Join( " and ", renamed )}; original source preserved." );
 							}
 						}
@@ -481,18 +566,41 @@ public static class UnityImport
 							.ToHashSet( StringComparer.OrdinalIgnoreCase );
 						var textureVmats = outputs.Where( p => p.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase ) )
 							.GroupBy( p => Path.GetFileNameWithoutExtension( p ), StringComparer.OrdinalIgnoreCase )
-							.Where( g => g.Count() == 1 )
-							.ToDictionary( g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase );
+							.ToDictionary( g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase );
 						foreach ( var (slot, albedoFile) in info.MaterialAlbedoFiles )
 						{
 							if ( !lowerOnlySlots.Contains( slot ) ) continue;
 							var slotKey = slot.ToLowerInvariant() + ".vmat";
 							if ( remaps.ContainsKey( slotKey ) ) continue;
-							if ( textureVmats.TryGetValue( Path.GetFileNameWithoutExtension( albedoFile ), out var textureVmat ) )
-								remaps[slotKey] = DocumentPath( prefix + textureVmat );
+							var albedoName = Path.GetFileNameWithoutExtension( albedoFile );
+							if ( textureVmats.TryGetValue( albedoName, out var candidates ) && candidates.Length > 0 )
+							{
+								// SOURCE-GROUNDED disambiguation of duplicate vmat basenames: generated
+								// texture paths carry Unity's folder hierarchy, so a vmat with the same
+								// subfolder under materials/ wins; then the shortest (most specific) path;
+								// then ordinal path order. Equal-rank ties are reported and skipped.
+								var textureDirs = outputs.Where( p => !p.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase ) &&
+										Path.GetFileNameWithoutExtension( p ).Equals( albedoName, StringComparison.OrdinalIgnoreCase ) )
+									.Select( OutputSubfolder ).ToHashSet( StringComparer.OrdinalIgnoreCase );
+								var ranked = candidates.OrderBy( p => textureDirs.Contains( OutputSubfolder( p ) ) ? 0 : 1 )
+									.ThenBy( p => p.Length ).ThenBy( p => p, StringComparer.OrdinalIgnoreCase ).ToArray();
+								var best = ranked[0];
+								var bestMatched = textureDirs.Contains( OutputSubfolder( best ) );
+								var tied = ranked.Where( p => p.Length == best.Length && textureDirs.Contains( OutputSubfolder( p ) ) == bestMatched ).ToArray();
+								if ( tied.Length > 1 )
+								{
+									information.Add( $"{asset.Path}: lower-LOD slot '{slot}' albedo '{albedoName}' matches {tied.Length} equally specific generated vmats ({string.Join( ", ", tied )}); no remap was guessed." );
+									continue;
+								}
+								remaps[slotKey] = DocumentPath( prefix + best );
+							}
 						}
 					}
 					InheritLowerLodSlots();
+					// Insert AFTER declared-slot pruning and AFTER inheritance: neither may remove or
+					// overwrite the SYNTHETIC slot, which exists only on the staged furthest-LOD copy.
+					foreach ( var (_, slot, card) in lodCardSlots.Values )
+						remaps[slot.ToLowerInvariant() + ".vmat"] = card;
 					var defaultMaterial = prefabMaterials.Length == 1 && info.PrefabSlotMaterials.Count == 0 && info.AssignmentWarnings.Count == 0 ? MaterialFor( prefabMaterials[0] ) : null;
 					// Remember the pre-fallback state: the warning loop below must report what the source failed
 					// to resolve, not the neutral remap we synthesize for it.
@@ -510,6 +618,13 @@ public static class UnityImport
 					// table, so each gets its own model naming only that mesh. Decide the models before
 					// synthesizing a neutral material: a split model's own remaps win over the shared table.
 					var meshGroups = ModelSplit( info, materialPaths, selected, MaterialFor );
+					// A split family keeps its own remap table; put the SYNTHETIC card slot in the group
+					// that owns the furthest mesh (Tree_Birch / Tree_Meadow shape).
+					foreach ( var group in meshGroups )
+						if ( group.Remaps != null )
+							foreach ( var (mesh, slot, card) in lodCardSlots.Values )
+								if ( group.Meshes.Contains( mesh, StringComparer.OrdinalIgnoreCase ) )
+									group.Remaps[slot.ToLowerInvariant() + ".vmat"] = card;
 					// A split model's remaps start with the prefab-assigned slots only. Include the FBX's
 					// own material names for each of its meshes too: an embedded slot the prefab never
 					// assigned still has to resolve, or ModelDoc falls back to a bare <slot>.vmat name.
@@ -556,8 +671,14 @@ public static class UnityImport
 					if ( meshGroups.Count > 1 )
 						information.Add( $"{asset.Path}: meshes use different materials through the same FBX material slot; one model was written per mesh, keeping that mesh's LOD levels together." );
 					var lodLevelCount = info.RenderedMeshes.Select( UnityLod.Level ).Where( l => l is not null ).Distinct().Count();
+					prefabLodGroups.TryGetValue( asset.Guid, out var lodSource );
 					if ( lodLevelCount > 1 )
-						information.Add( $"{asset.Path}: {lodLevelCount} LOD levels were packed into one LOD-aware model; the switch distances are a NEW mapping from mesh names (the source has no Unity LODGroup thresholds), tunable via UnityLod." );
+					{
+						var derived = lodSource.Heights != null;
+						information.Add( derived
+							? $"{asset.Path}: {lodLevelCount} LOD levels were packed into one LOD-aware model; switch distances are a NEW MAPPING from {lodSource.Prefab} LODGroup screenRelativeHeight [{string.Join( ", ", lodSource.Heights )}] and m_Size {lodSource.Size} (FOV {UnityLod.FieldOfViewDegrees} deg vertical, {UnityLod.ViewportHeightPixels} px viewport, x{UnityLod.ScreenCoverageMultiplier} global); tunable via UnityLod."
+							: $"{asset.Path}: {lodLevelCount} LOD levels were packed into one LOD-aware model; the switch distances are a NEW mapping from mesh names (the source has no Unity LODGroup thresholds), tunable via UnityLod." );
+					}
 					if ( options.Materials && options.Vmat && !defaultMaterialWasResolved && meshGroups.Count <= 1 )
 						foreach ( var slot in unassignedSlots )
 							Issue( asset.Path, "unassigned-material", $"No converted material was resolved for slot '{slot}'; using a neutral material." );
@@ -572,7 +693,8 @@ public static class UnityImport
 						var modelPath = GeneratedPath( (string.IsNullOrEmpty( modelDirectory ) ? "" : modelDirectory + "/") + name + ".vmdl" );
 						var collision = meshes.Where( m => info.CollisionMeshes.Contains( m ) && (UnityLod.Level( m ) ?? 0) == 0 ).ToArray();
 						var modelText = ModelDocument( meshPath, group.Remaps ?? remaps, group.Remaps != null ? null : defaultMaterial,
-							meshes, collision, scale, collision.Length > 0 && collision.All( info.ConvexCollisionMeshes.Contains ), bodyGroups );
+							meshes, collision, scale, collision.Length > 0 && collision.All( info.ConvexCollisionMeshes.Contains ), bodyGroups,
+							lodSource.Heights, lodSource.Size );
 						documents.Add( (Output( modelPath ), modelText) );
 						modelOutputs[DocumentPath( prefix + modelPath )] = (modelPath, modelText);
 						foreach ( var mesh in meshes ) generatedModels[(asset.Guid, mesh)] = DocumentPath( prefix + modelPath );
@@ -1071,18 +1193,23 @@ public static class UnityImport
 	}
 
 	/// <summary>
-	/// The LODGroupList node: one LODGroup per level, switch_threshold from UnityLod (a NEW mapping),
-	/// and meshes naming the RenderMeshFile nodes of that level. Serialized shape from
-	/// engine/Definitions/modeldoc/ModelDocApp.def:296-299 and the engine's citizen_lodgrouplist.vmdl_prefab:9-73.
+	/// The LODGroupList node: one LODGroup per level. switch_threshold comes from the Unity
+	/// LODGroup's screenRelativeHeight/m_Size when present (a labelled NEW MAPPING), otherwise
+	/// from UnityLod's legacy 0/50 step. Serialized shape from engine/Definitions/modeldoc/
+	/// ModelDocApp.def:296-299 and the engine's citizen_lodgrouplist.vmdl_prefab:9-73.
 	/// </summary>
-	static string LodGroupList( IEnumerable<IGrouping<int, string>> levels )
+	static string LodGroupList( IEnumerable<IGrouping<int, string>> levels, double[] heights, double size )
 	{
-		const string t = "\t\t\t";
+		const string t = "			";
 		var text = new StringBuilder( $"{t}{{\n{t}	_class = \"LODGroupList\"\n{t}	children = \n{t}	[\n" );
 		foreach ( var level in levels.OrderBy( g => g.Key ) )
 		{
+			// NEW MAPPING when heights are present: derived from source coverage via a documented
+			// FOV/viewport convention. Null falls back to the old 0/50 step for prefabs with no
+			// LODGroup, keeping those generated models unchanged.
+			var threshold = UnityLod.SwitchDistance( level.Key, heights, size ) ?? UnityLod.SwitchDistance( level.Key );
 			text.Append( $"{t}		{{\n{t}			_class = \"LODGroup\"\n" );
-			text.Append( $"{t}			switch_threshold = {UnityLod.SwitchDistance( level.Key ).ToString( "0.0########", System.Globalization.CultureInfo.InvariantCulture )}\n" );
+			text.Append( $"{t}			switch_threshold = {threshold.ToString( "0.0########", System.Globalization.CultureInfo.InvariantCulture )}\n" );
 			text.Append( $"{t}			meshes = \n{t}			[\n" );
 			foreach ( var mesh in level ) text.Append( $"{t}				{UnityMaterial.Quote( mesh )},\n" );
 			text.Append( $"{t}			]\n{t}		}},\n" );
@@ -1090,14 +1217,14 @@ public static class UnityImport
 		return text.Append( $"{t}	]\n{t}}}," ).ToString();
 	}
 
-	static string ModelDocument( string mesh, Dictionary<string, string> remaps, string defaultMaterial, string[] meshes, string[] collisionMeshes, double scale, bool convex, IReadOnlyList<UnityModel.BodyGroup> bodyGroups )
+	static string ModelDocument( string mesh, Dictionary<string, string> remaps, string defaultMaterial, string[] meshes, string[] collisionMeshes, double scale, bool convex, IReadOnlyList<UnityModel.BodyGroup> bodyGroups, double[] lodHeights, double lodSize )
 	{
-		const string indent = "						";
-		// Unity has no LODGroup thresholds in this corpus, so every level needs one named mesh node and a
-		// LODGroupList to switch them. Ungrouped meshes keep the old single-node emission.
+		const string indent = "							";
+		// Unity LODGroup heights, when present, give switch distances as a labelled NEW mapping.
+		// Without them every level keeps the legacy 0/50 step from mesh-name digits only.
 		var levels = meshes.Where( m => UnityLod.Level( m ) is not null )
 			.GroupBy( m => UnityLod.Level( m ).Value ).OrderBy( g => g.Key ).ToArray();
-		var lodGroups = bodyGroups.Count == 0 && levels.Length > 1 ? LodGroupList( levels ) : "";
+		var lodGroups = bodyGroups.Count == 0 && levels.Length > 1 ? LodGroupList( levels, lodHeights, lodSize ) : "";
 		// Unity's convex MeshCollider is one convex hull of the mesh. A non-convex one collides
 		// with the exact triangles, which is s&box's mesh collision (static bodies only).
 		var shape = convex ? """
diff --git a/Editor/Core/UnityModel.cs b/Editor/Core/UnityModel.cs
index 2f3dad6..ea39c4a 100644
--- a/Editor/Core/UnityModel.cs
+++ b/Editor/Core/UnityModel.cs
@@ -90,6 +90,19 @@ public sealed class UnityModel
 	public HashSet<string> UnresolvedPrefabSlots { get; } = new( StringComparer.OrdinalIgnoreCase );
 	/// <summary>Per-mesh slot assignments, so meshes sharing one FBX material can keep different materials.</summary>
 	public Dictionary<string, Dictionary<string, string>> MeshSlotMaterials { get; } = new( StringComparer.OrdinalIgnoreCase );
+	/// <summary>
+	/// A Unity !u!205 LODGroup renderer reading that could not be resolved without guessing:
+	/// prefab path, mesh (when identified), guid (when identified) and the reason.
+	/// </summary>
+	public sealed record LodCardIssue( string Prefab, string Mesh, string Guid, string Reason );
+	/// <summary>
+	/// mesh name -> the material guid Unity assigns to the FURTHEST LODGroup renderer drawing that mesh.
+	/// SOURCE-RECOVERED from !u!205 m_LODs; recorded only when it differs from LOD0's material.
+	/// Empty for prefabs without a LODGroup or without a furthest-material difference.
+	/// </summary>
+	public Dictionary<string, string> LodMaterialGuids { get; } = new( StringComparer.OrdinalIgnoreCase );
+	/// <summary>Unresolved/ambiguous LODGroup renderer readings; reported verbatim, never guessed.</summary>
+	public List<LodCardIssue> LodMaterialIssues { get; } = new();
 	/// <summary>Meshes the Unity prefab gave a MeshCollider; only these get generated physics shapes.</summary>
 	public HashSet<string> CollisionMeshes { get; } = new( StringComparer.OrdinalIgnoreCase );
 	/// <summary>Collision meshes whose Unity MeshCollider is convex: one hull for the whole mesh.</summary>
diff --git a/Editor/Core/UnityPrefabBindings.cs b/Editor/Core/UnityPrefabBindings.cs
index 4380671..03c9c6d 100644
--- a/Editor/Core/UnityPrefabBindings.cs
+++ b/Editor/Core/UnityPrefabBindings.cs
@@ -27,6 +27,52 @@ internal static class UnityPrefabBindings
 	static long IdOf( string reference ) => long.TryParse( Regex.Match( reference, @"\bfileID:\s*(-?[0-9]+)" ).Groups[1].Value, out var id ) ? id : 0;
 	static string Field( string text, string name ) => Regex.Match( text, @"(?m)^\s*" + Regex.Escape( name ) + @":\s*\{([^}\r\n]*)\}" ).Groups[1].Value;
 
+	/// <summary>Unity folds long YAML references onto the next line; read both forms before using a fileID/guid.</summary>
+	static string Reference( string body, string name )
+	{
+		var match = Regex.Match( body, @"(?m)^\s*" + Regex.Escape( name ) + @":[ \t]*(?<value>[^\r\n]*)" );
+		if ( !match.Success ) return "";
+		var value = match.Groups["value"].Value.Trim();
+		if ( value.Length == 0 && match.Index + match.Length < body.Length )
+		{
+			var folded = Regex.Match( body[(match.Index + match.Length)..], @"^\s*\r?\n[ \t]*(?<value>\S[^\r\n]*)" );
+			if ( folded.Success ) value = folded.Groups["value"].Value.Trim();
+		}
+		return value;
+	}
+
+	/// <summary>
+	/// Capture a YAML block by INDENTATION DEPTH, not by a field-name lookahead: the latter stops at the
+	/// first nested m_* child and silently drops the rest of a block. Returns trimmed lines.
+	/// </summary>
+	static string[] BlockLines( string body, string field )
+	{
+		var lines = body.Replace( "\r\n", "\n" ).Split( '\n' );
+		var start = -1;
+		var indent = 0;
+		for ( var i = 0; i < lines.Length; i++ )
+		{
+			var trimmed = lines[i].TrimStart( ' ', '\t' );
+			if ( !trimmed.StartsWith( field + ":", StringComparison.Ordinal ) ) continue;
+			start = i + 1;
+			indent = lines[i].Length - trimmed.Length;
+			break;
+		}
+		if ( start < 0 ) return Array.Empty<string>();
+		var captured = new List<string>();
+		for ( var i = start; i < lines.Length; i++ )
+		{
+			var trimmed = lines[i].TrimStart( ' ', '	' );
+			// Unity writes sequence items ("- ...") at the SAME indent as their key; they belong
+			// to the block even though a plain same-indent field would end it.
+			if ( trimmed.Length == 0 ) continue;
+			var depth = lines[i].Length - trimmed.Length;
+			if ( depth < indent || ( depth == indent && !trimmed.StartsWith( "-", StringComparison.Ordinal ) ) ) break;
+			captured.Add( trimmed );
+		}
+		return captured.ToArray();
+	}
+
 	/// <summary>
 	/// Identifies which FBX mesh a prefab's mesh reference points at. Modern Unity hashes the
 	/// mesh's hierarchy path; pre-2018 Unity uses recycle IDs listed in the model's own metadata.
@@ -153,11 +199,76 @@ internal static class UnityPrefabBindings
 				return true;
 			}
 			var filters = new Dictionary<long, List<string>>();
+			var rendererBlocks = blocks.Where( b => b.Type == "23" ).ToDictionary( b => b.Id, b => b );
+			// Task 36, SOURCE-RECOVERED: Unity's !u!205 LODGroup says which material the furthest LOD
+			// actually uses. This is separate from Assign(): that path deliberately discards every
+			// renderer that is not on an LOD0 mesh, so its slot tables cannot describe a card slot.
+			void ReadLodGroups()
+			{
+				foreach ( var group in blocks.Where( b => b.Type == "205" ) )
+				{
+					var entries = new List<List<long>>();
+					List<long> current = null;
+					var lodLines = BlockLines( group.Body, "m_LODs" );
+					for ( var i = 0; i < lodLines.Length; i++ )
+					{
+						var line = lodLines[i];
+						if ( line.StartsWith( "- screenRelativeHeight:", StringComparison.Ordinal ) )
+						{
+							current = new List<long>();
+							entries.Add( current );
+							continue;
+						}
+						if ( current == null || !line.StartsWith( "- renderer:", StringComparison.Ordinal ) ) continue;
+						// Unity folds long YAML references across two lines; join before reading the fileID.
+						if ( IdOf( line ) == 0 && i + 1 < lodLines.Length && lodLines[i + 1].StartsWith( "fileID:", StringComparison.Ordinal ) ) line += " " + lodLines[++i];
+						var id = IdOf( line["- renderer:".Length..] );
+						if ( id != 0 ) current.Add( id );
+					}
+					// Entry order is Unity's own LOD order: last = furthest (smallest screenRelativeHeight).
+					if ( entries.Count < 2 ) continue;
+					(string Model, string Mesh, string Material, long Renderer) Resolve( List<long> renderers )
+					{
+						string model = null, mesh = null, material = null;
+						long renderer = 0;
+						foreach ( var id in renderers )
+						{
+							if ( !rendererBlocks.TryGetValue( id, out var rendererBlock ) ) return (null, null, null, id);
+							var gameObject = IdOf( Reference( rendererBlock.Body, "m_GameObject" ) );
+							if ( !filters.TryGetValue( gameObject, out var meshRefs ) || meshRefs.Count != 1 ) return (null, null, null, id);
+							if ( !models.TryGetValue( GuidOf( meshRefs[0] ), out var asset ) ) return (null, null, null, id);
+							if ( Binding( asset, IdOf( meshRefs[0] ) ) is not { } binding ) return (null, null, null, id);
+							var assigned = GuidOf( string.Join( " ", BlockLines( rendererBlock.Body, "m_Materials" ) ) );
+							if ( assigned.Length == 0 || !materialIds.Contains( assigned ) ) return (null, null, assigned, id);
+							if ( material != null && ( !material.Equals( assigned, StringComparison.OrdinalIgnoreCase ) ||
+								!mesh.Equals( binding.Mesh, StringComparison.OrdinalIgnoreCase ) ) ) return (assigned, null, assigned, id);
+							model = asset.Guid; mesh = binding.Mesh; material = assigned; renderer = id;
+						}
+						return (model, mesh, material, renderer);
+					}
+					var first = Resolve( entries[0] );
+					var last = Resolve( entries[^1] );
+					if ( first.Model == null || first.Mesh == null || first.Material == null ||
+						last.Model == null || last.Mesh == null || last.Material == null )
+					{
+						var owner = first.Model ?? last.Model;
+						if ( owner == null ) continue; // no model to attach the report to; no guess is made
+						var mesh = first.Mesh ?? last.Mesh ?? "";
+						var guid = last.Material ?? first.Material ?? "";
+						var issue = new UnityModel.LodCardIssue( prefab.Path, mesh, guid,
+							"LODGroup renderer/mesh/material could not be resolved unambiguously; no card slot was guessed." );
+						if ( !models[owner].ModelInfo.LodMaterialIssues.Contains( issue ) ) models[owner].ModelInfo.LodMaterialIssues.Add( issue );
+						continue;
+					}
+					if ( first.Material.Equals( last.Material, StringComparison.OrdinalIgnoreCase ) ) continue;
+					models[last.Model].ModelInfo.LodMaterialGuids[last.Mesh] = last.Material;
+				}
+			}
 			var colliderObjects = new HashSet<long>();
 			var convexObjects = new HashSet<long>();
 			foreach ( var block in blocks )
 			{
-				var mesh = Field( block.Body, "m_Mesh" );
+				var mesh = Reference( block.Body, "m_Mesh" );
 				var guid = GuidOf( mesh );
 				if ( block.Type == "64" )
 				{
@@ -204,6 +315,8 @@ internal static class UnityPrefabBindings
 					if ( models.ContainsKey( source ) ) visible.Add( source );
 				}
 			}
+			// Needs the MeshFilter table built above; the LODGroup block can precede its renderers.
+			ReadLodGroups();
 			foreach ( Match modification in Regex.Matches( text, @"(?ms)^\s*- target:\s*\{(?<target>[^}]+)\}\s*\r?\n(?<body>.*?)(?=^\s*- target:|^--- !u!|\z)" ) )
 			{
 				var target = modification.Groups["target"].Value;
```


## Honesty caveat (critic review, 2026-11-27)

The compile gate proves COMPILATION ONLY. It does NOT prove that the binary FBX rewrite produces a valid
FBX, nor that any generated output is correct. Under the Director's 05:54 no-importer-CLI order
("We have less than 2 hours to finish this project. So you nor agents should bother w testing via importer
cli, all testing will come from me."), only the Director's re-import proves that. There was no harness
import, no verify_output.py, no byte-identity diff, no Assets/imported regeneration and no editor launch.

For task 36 specifically: the four now-passing assertions are SEAM-PRESENCE checks (source-text presence,
self-referential), not output-correctness proofs; the three generated-output assertions still fail because
`Assets/imported/` is stale by design. No deliverable claims the Director's editor view shows the fix.

## Narrowed oracle claim (critic review, 2026-11-27)

`CModelMesh.AddFaceGroup(string pMaterialName)` at `engine/Definitions/modeldoc/ModelDocApp.def:179-182`
is a PROCEDURAL-mesh API, not a material selector on an imported `RenderMeshFile` or `LODGroup` node.
The "no per-mesh material remap" conclusion is therefore about the generated `.vmdl` schema only: the
only exposed remap surface is the model-global `DefaultMaterialGroup`, and imported mesh/LOD nodes carry
no material selector key. No claim is made that procedural meshes cannot assign face groups.

## Post-review link-direction correction (critic finding 1)

Re-read of the whole `RewriteLodMaterials` function after editing confirms the FBX OO convention
`Properties[1] = Material (child)`, `Properties[2] = Model (parent)`, matching `Rename()`. The single
existing OO link for the furthest LOD is retargeted in place from the original material ID to the cloned
material ID. LOD0 and LOD1 links still point at the ORIGINAL material ID; only the furthest LOD's link
points at the clone. Duplicated links are restricted to material-as-PARENT texture/document links.
