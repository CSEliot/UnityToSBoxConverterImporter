using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ImportUnityPackage;

/// <summary>
/// The material-level evidence a shader-replacement heuristic is allowed to inspect.
///
/// WHY material level: a .vmat is written from <see cref="UnityMaterial"/>, which has read the .mat
/// YAML and nothing else. The graph TEXT is reachable one level up in <see cref="UnityImport"/>'s
/// conversion loop, but 48.1 deliberately keeps the routing seam free of it: a node-type fingerprint
/// belongs with the rule that consumes it (48.2/48.3), and a signature that carries only evidence a
/// caller actually reads is easier to audit than one with unused fields.
///
/// A graph's FILE NAME appears as <see cref="GraphStem"/> and is one CORROBORATING signal, never the
/// test: task 48 exists because the importer used the name as the test.
/// </summary>
public sealed class UnityShaderSignature
{
	readonly HashSet<string> properties;

	UnityShaderSignature( HashSet<string> materialProperties ) => properties = materialProperties;

	/// <summary>Graph file name without its extension (e.g. <c>Foliage</c>); null when not a graph.</summary>
	public string GraphStem { get; private set; }

	public bool IsTranslucent { get; private set; }

	/// <summary>True when any colour property resolves to a texture - the glass route's discriminator.</summary>
	public bool HasBoundColorTexture { get; private set; }

	/// <summary>Union of the property names the .mat serialized (numbers, colours and texture slots).</summary>
	public IReadOnlyCollection<string> Properties => properties;

	public bool Has( string property ) => !string.IsNullOrEmpty( property ) && properties.Contains( property );

	public int CountPresent( IEnumerable<string> names ) => names?.Count( Has ) ?? 0;

	public static UnityShaderSignature Of( UnityMaterial material )
	{
		if ( material == null ) throw new ArgumentNullException( nameof( material ) );

		var names = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		names.UnionWith( material.Numbers.Keys );
		names.UnionWith( material.Colors.Keys );
		names.UnionWith( material.Textures.Keys );

		return new UnityShaderSignature( names )
		{
			GraphStem = string.IsNullOrEmpty( material.ShaderGraphPath ) ? null : Path.GetFileNameWithoutExtension( material.ShaderGraphPath ),
			IsTranslucent = material.IsTranslucent,
			HasBoundColorTexture = material.ColorTextureGuids.Any()
		};
	}
}
