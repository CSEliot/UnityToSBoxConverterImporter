# 2026-11-27 — Task 37 implementation

## Exact diff

`git diff -- Editor/Core/UnityImport.cs Editor/Core/UnityLod.cs` is appended verbatim below (it contains both task 37 and task 38 hunks; the task 37 hunks are `OutputSubfolder` plus the `textureVmats` block).

## What changed (task 37 only)

- The ccc1113 fallback block still has the same `options.Materials && options.Vmat` gate, still runs before `InheritLowerLodSlots()`, and its comments/gating lines are unchanged.
- `.Where( g => g.Count() == 1 )` (which silently dropped BOTH duplicate `polygonnaturebiomes_meadow_texture_01.vmat` files) is replaced with a grouped candidate array resolved at lookup time.
- Deterministic, source-grounded ranking: (1) vmat whose subfolder below `materials/` matches the albedo texture's subfolder below `textures/` (both derived from generated Unity-source paths via `OutputSubfolder`), (2) shortest path, (3) ordinal path. Equal-rank ties still skip and now emit an `information` line naming slot, albedo and candidates.
- No NEW MAPPING, no `Pipeline == Urp` gate, no developer knob.

## Compile output (actual)

```
Editor/Core/UnityImport.cs BOM False CR 0 LF 1257
Editor/Core/UnityLod.cs BOM False CR 82 LF 82
$ dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental
  Determining projects to restore...
  All projects are up-to-date for restore.
  harness -> ...\harness\bin\Release\net10.0\harness.dll
Build succeeded.
    0 Warning(s)
    0 Error(s)
Time Elapsed 00:00:03.46
```

UnityImport.cs kept its original LF endings and BOM-less bytes; UnityLod.cs kept its original CRLF endings and BOM-less bytes (task 38 edits). This gate proves compilation only.

## Static verification and honesty notes

- Post-fix source reads: disambiguation and report line present; the remaining `g.Count() == 1` at UnityImport.cs:410 is the PRE-EXISTING, unrelated material-basename remap loop, not the ccc1113 vmat block.
- Wildflowers coverage trace (static): `Models/SM_Env_Wildflowers_Patch_03.fbx` embeds both `WildFlowers_03.tga` and `PolygonAncientWorlds_Texture_01.png`; generated `materials/plants/wildflowers_03.vmat` is the only `wildflowers_03.vmat` and its `TextureColor` references `textures/plants/wildflowers_03.tga`. With the fixed lookup, that lower-only slot's diffuse basename resolves to the unique card vmat, so ccc1113 would fire after re-import. The atlas basename now resolves deterministically to `materials/polygonnaturebiomes_meadow_texture_01.vmat` (empty subfolder match) rather than being dropped.
- The generated `Assets/imported` tree is stale and Director-owned. NO re-import, harness run, verify_output.py, byte-identity diff, editor launch or git write was performed; nothing here claims the Director's view shows the fix. Static evidence only, per the 05:54 standing order.

## Verbatim diff evidence appended at critic review (2026-11-27)

`git diff --numstat -- Editor/Core/UnityImport.cs Editor/Core/UnityLod.cs` (current tree; includes later task 36 hunks interleaved in UnityImport.cs):

```
161	17	Editor/Core/UnityImport.cs
37	0	Editor/Core/UnityLod.cs
```

`git diff -- Editor/Core/UnityImport.cs Editor/Core/UnityLod.cs` (verbatim current text):

```
diff --git a/Editor/Core/UnityImport.cs b/Editor/Core/UnityImport.cs
index a17fbad..57ff460 100644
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
@@ -174,6 +182,52 @@ public static class UnityImport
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
+		var lodBindings = new Dictionary<string, List<(double Size, double[] Heights, string Prefab, bool Named)>>( StringComparer.OrdinalIgnoreCase );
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
+				var exact = refs.FirstOrDefault( g => Path.GetFileNameWithoutExtension( lodModelPaths[g] )
+					.Equals( Path.GetFileNameWithoutExtension( prefab.Path ), StringComparison.OrdinalIgnoreCase ) );
+				var guid = exact ?? (refs.Length == 1 ? refs[0] : null);
+				if ( guid == null ) continue;
+				if ( !lodBindings.TryGetValue( guid, out var bindings ) ) lodBindings[guid] = bindings = new();
+				bindings.Add( (size, heights, prefab.Path, exact != null) );
+			}
+		}
+		// DETERMINISTIC rule: an exact-name prefab/model match outranks an arbitrary single-ref
+		// binding; with no exact match, exactly one candidate is required. Several candidates at
+		// the winning rank, or disagreeing source data, are reported and skipped - no first-write-wins.
+		foreach ( var (guid, bindings) in lodBindings )
+		{
+			var named = bindings.Where( b => b.Named ).ToArray();
+			var winners = named.Length > 0 ? named : bindings.ToArray();
+			if ( winners.Length != 1 || bindings.Any( b => b.Size != winners[0].Size || !b.Heights.SequenceEqual( winners[0].Heights ) ) )
+			{
+				foreach ( var binding in bindings )
+					Issue( binding.Prefab, "lod-group-ambiguous", $"{binding.Prefab}: ambiguous LODGroup binding for model guid '{guid}'; no switch distances were derived." );
+				continue;
+			}
+			prefabLodGroups[guid] = (winners[0].Size, winners[0].Heights, winners[0].Prefab);
+		}
 		var generatedModels = new Dictionary<(string Guid, string Mesh), string>();
 		// Each generated model's output path and ModelDoc text, for the mirrored variants instances with a negative scale need.
 		var modelOutputs = new Dictionary<string, (string Relative, string Text)>( StringComparer.OrdinalIgnoreCase );
@@ -340,14 +394,61 @@ public static class UnityImport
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
@@ -359,6 +460,7 @@ public static class UnityImport
 								var skinnedCopy = generatedFiles.Add( asset.Path, "skinned", ".fbx" );
 								File.WriteAllBytes( skinnedCopy.File, rewritten );
 								meshPath = skinnedCopy.Reference;
+							meshSourcePath = skinnedCopy.File;
 								information.Add( $"{asset.Path}: the model imports a copy of the FBX with {string.Join( " and ", renamed )}; original source preserved." );
 							}
 						}
@@ -481,18 +583,41 @@ public static class UnityImport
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
@@ -510,6 +635,13 @@ public static class UnityImport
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
@@ -556,8 +688,14 @@ public static class UnityImport
 					if ( meshGroups.Count > 1 )
 						information.Add( $"{asset.Path}: meshes use different materials through the same FBX material slot; one model was written per mesh, keeping that mesh's LOD levels together." );
 					var lodLevelCount = info.RenderedMeshes.Select( UnityLod.Level ).Where( l => l is not null ).Distinct().Count();
+					prefabLodGroups.TryGetValue( asset.Guid, out var lodSource );
 					if ( lodLevelCount > 1 )
-						information.Add( $"{asset.Path}: {lodLevelCount} LOD levels were packed into one LOD-aware model; the switch distances are a NEW mapping from mesh names (the source has no Unity LODGroup thresholds), tunable via UnityLod." );
+					{
+						var derived = lodSource.Heights != null;
+						information.Add( derived
+							? $"{asset.Path}: {lodLevelCount} LOD levels were packed into one LOD-aware model; switch distances are a NEW MAPPING from {lodSource.Prefab} LODGroup screenRelativeHeight [{string.Join( ", ", lodSource.Heights )}] and m_Size {lodSource.Size} (FOV {UnityLod.FieldOfViewDegrees} deg vertical, x{UnityLod.ScreenCoverageMultiplier} global); tunable via UnityLod."
+							: $"{asset.Path}: {lodLevelCount} LOD levels were packed into one LOD-aware model; the switch distances are a NEW mapping from mesh names (the source has no Unity LODGroup thresholds), tunable via UnityLod." );
+					}
 					if ( options.Materials && options.Vmat && !defaultMaterialWasResolved && meshGroups.Count <= 1 )
 						foreach ( var slot in unassignedSlots )
 							Issue( asset.Path, "unassigned-material", $"No converted material was resolved for slot '{slot}'; using a neutral material." );
@@ -572,7 +710,8 @@ public static class UnityImport
 						var modelPath = GeneratedPath( (string.IsNullOrEmpty( modelDirectory ) ? "" : modelDirectory + "/") + name + ".vmdl" );
 						var collision = meshes.Where( m => info.CollisionMeshes.Contains( m ) && (UnityLod.Level( m ) ?? 0) == 0 ).ToArray();
 						var modelText = ModelDocument( meshPath, group.Remaps ?? remaps, group.Remaps != null ? null : defaultMaterial,
-							meshes, collision, scale, collision.Length > 0 && collision.All( info.ConvexCollisionMeshes.Contains ), bodyGroups );
+							meshes, collision, scale, collision.Length > 0 && collision.All( info.ConvexCollisionMeshes.Contains ), bodyGroups,
+							lodSource.Heights, lodSource.Size );
 						documents.Add( (Output( modelPath ), modelText) );
 						modelOutputs[DocumentPath( prefix + modelPath )] = (modelPath, modelText);
 						foreach ( var mesh in meshes ) generatedModels[(asset.Guid, mesh)] = DocumentPath( prefix + modelPath );
@@ -1071,18 +1210,23 @@ public static class UnityImport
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
@@ -1090,14 +1234,14 @@ public static class UnityImport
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
diff --git a/Editor/Core/UnityLod.cs b/Editor/Core/UnityLod.cs
index c385ce2..22f8b57 100644
--- a/Editor/Core/UnityLod.cs
+++ b/Editor/Core/UnityLod.cs
@@ -1,4 +1,5 @@
 using System;
+using System.Collections.Generic;
 using System.Globalization;
 using System.Text.RegularExpressions;
 
@@ -23,6 +24,19 @@ public static class UnityLod
 	/// </summary>
 	public static double SwitchDistanceStep { get; set; } = 50.0;
 
+	/// <summary>
+	/// NEW MAPPING: vertical camera field of view in degrees used to turn Unity's
+	/// screenRelativeHeight into a distance. Unity's Camera.fieldOfView is vertical; 60 is a
+	/// common authoring default, NOT recovered from the prefab.
+	/// </summary>
+	public static double FieldOfViewDegrees { get; set; } = 60.0;
+
+	/// <summary>
+	/// NEW MAPPING: global multiplier applied to every derived switch distance.
+	/// 1.0 leaves the documented convention unchanged; tune it for scene scale.
+	/// </summary>
+	public static double ScreenCoverageMultiplier { get; set; } = 1.0;
+
 	/// <summary>The numeric LOD level in a mesh name, or null when the name has no LOD suffix.</summary>
 	public static int? Level( string mesh )
 	{
@@ -36,4 +50,27 @@ public static class UnityLod
 
 	/// <summary>The switch_threshold serialized into the LODGroup for a level.</summary>
 	public static double SwitchDistance( int level ) => FirstSwitchDistance + level * SwitchDistanceStep;
+
+	/// <summary>
+	/// NEW MAPPING: switch distance from Unity's LODGroup screenRelativeHeight and m_Size.
+	/// Convention: coverage c = h / H = S / (2 d tan(fov/2)), so d = S / (2 c tan(fov/2)).
+	/// H (viewport pixel height) cancels out of h/H, so no viewport knob is needed; multiplying by it
+	/// inflated every distance by the pixel height. The global multiplier is applied afterwards.
+	/// Coverage and size ARE recovered Unity data; FOV and multiplier are developer defaults, so the
+	/// distance is a labelled NEW MAPPING, not a faithful recovery of Unity's switching behaviour.
+	/// Level 0 always switches at 0.
+	/// Returns null when no LODGroup data exists, so callers keep the 0/50-step behaviour.
+	/// </summary>
+	public static double? SwitchDistance( int level, IReadOnlyList<double> heights, double size )
+	{
+		if ( heights == null || heights.Count == 0 || level <= 0 || level > heights.Count ||
+			 !double.IsFinite( size ) || size <= 0 ) return null;
+		var coverage = heights[level - 1];
+		if ( !double.IsFinite( coverage ) || coverage <= 0 || !double.IsFinite( FieldOfViewDegrees ) ||
+			 FieldOfViewDegrees <= 0 || FieldOfViewDegrees >= 180 ||
+			 !double.IsFinite( ScreenCoverageMultiplier ) || ScreenCoverageMultiplier <= 0 ) return null;
+		var radians = FieldOfViewDegrees * Math.PI / 180.0;
+		var distance = size / (2.0 * coverage * Math.Tan( radians / 2.0 )) * ScreenCoverageMultiplier;
+		return double.IsFinite( distance ) && distance > 0 ? distance : null;
+	}
 }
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
