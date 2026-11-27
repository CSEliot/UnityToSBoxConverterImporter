// Copyright (c) KiteLion Games, LLC. All rights reserved.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ImportUnityPackage;

/// <summary>
/// Reads Unity Force-Binary TerrainData assets (SerializedFile with embedded type tree) and
/// writes s&amp;box TerrainStorage resources (.terrain JSON + .terrain_d BlobData sidecar).
/// </summary>
public static class UnityTerrain
{
	const int ClassIdTexture2D = 28;
	const int ClassIdTerrainData = 156;
	const int ClassIdMonoBehaviour = 114;
	const int TextureFormatRgba32 = 4;
	const int AlignFlag = 0x4000;

	/// <summary>NEW MAPPING: offset subtracted from Unity signed height samples before scaling.</summary>
	public static double HeightSampleOffset { get; set; } = 0.0;

	/// <summary>
	/// NEW MAPPING: multiplier converting Unity SInt16 heights (0..32766) into s&amp;box ushort R16 (0..65534).
	/// Losslessly invertible for all non-negative Unity terrain height samples.
	/// </summary>
	public static double HeightSampleScale { get; set; } = 2.0;

	/// <summary>NEW MAPPING: target s&amp;box terrain resolution (0 = largest power of two &lt;= Unity m_Resolution, e.g. 1025 -&gt; 1024).</summary>
	public static int TargetResolution { get; set; } = 0;

	/// <summary>NEW MAPPING: default TerrainStorage.MaterialSettings.HeightBlendSharpness.</summary>
	public static float DefaultHeightBlendSharpness { get; set; } = 0.87f;

	/// <summary>NEW MAPPING: default Sandbox.Terrain.ClipMapLodLevels.</summary>
	public static int DefaultClipMapLodLevels { get; set; } = 6;

	/// <summary>NEW MAPPING: default Sandbox.Terrain.ClipMapLodExtentTexels.</summary>
	public static int DefaultClipMapLodExtentTexels { get; set; } = 256;

	public sealed record AlphaTexture( long PathId, string Name, int Width, int Height, int TextureFormat, byte[] RgbaMip0 );

	public sealed record TerrainData(
		string Name,
		int Resolution,
		double ScaleX,
		double ScaleY,
		double ScaleZ,
		short[] Heights,
		byte[] Holes,
		int AlphamapResolution,
		AlphaTexture[] AlphaTextures,
		string[] LayerGuids,
		IReadOnlyDictionary<string, long> FieldOffsets )
	{
		public double UnitySizeX => ScaleX * Math.Max( 1, Resolution - 1 );
		public double UnitySizeZ => ScaleZ * Math.Max( 1, Resolution - 1 );
		public double UnitySizeY => ScaleY;
		public float TerrainSizeInches => (float)(Math.Max( UnitySizeX, UnitySizeZ ) * UnityPrefabExport.UnitsPerMetre);
		public float TerrainHeightInches => (float)(UnitySizeY * UnityPrefabExport.UnitsPerMetre);
	}

	public sealed record BuiltStorage(
		int Resolution,
		float TerrainSize,
		float TerrainHeight,
		ushort[] HeightMap,
		uint[] ControlMap,
		Guid BlobId,
		string Json,
		byte[] BlobBytes );

	internal sealed record ConvertedTerrain(
		string StoragePath,
		float TerrainSize,
		float TerrainHeight,
		double UnitySizeX,
		double UnitySizeZ );

	static readonly byte[] CommonStringBuffer = BuildCommonStringBuffer();

	static byte[] BuildCommonStringBuffer()
	{
		string[] common =
		{
			"AABB", "AnimationClip", "AnimationCurve", "AnimationState", "Array", "Base", "BitField", "bitset",
			"bool", "char", "ColorRGBA", "Component", "data", "deque", "double", "dynamic_array", "FastPropertyName",
			"first", "float", "Font", "GameObject", "Generic Mono", "GradientNEW", "GUID", "GUIStyle", "int",
			"list", "long long", "map", "Matrix4x4f", "MdFour", "MonoBehaviour", "MonoScript", "m_ByteSize",
			"m_Curve", "m_EditorClassIdentifier", "m_EditorHideFlags", "m_Enabled", "m_ExtensionPtr", "m_GameObject",
			"m_Index", "m_IsArray", "m_IsStatic", "m_MetaFlag", "m_Name", "m_ObjectHideFlags", "m_PrefabInternal",
			"m_PrefabParentObject", "m_Script", "m_StaticEditorFlags", "m_Type", "m_Version", "Object", "pair",
			"PPtr<Component>", "PPtr<GameObject>", "PPtr<Material>", "PPtr<MonoBehaviour>", "PPtr<MonoScript>",
			"PPtr<Object>", "PPtr<Prefab>", "PPtr<Sprite>", "PPtr<TextAsset>", "PPtr<Texture>", "PPtr<Texture2D>",
			"PPtr<Transform>", "Prefab", "Quaternionf", "Rectf", "RectInt", "RectOffset", "second", "set", "short",
			"size", "SInt16", "SInt32", "SInt64", "SInt8", "staticvector", "string", "TextAsset", "TextMesh",
			"Texture", "Texture2D", "Transform", "TypelessData", "UInt16", "UInt32", "UInt64", "UInt8",
			"unsigned int", "unsigned long long", "unsigned short", "vector", "Vector2f", "Vector3f", "Vector4f",
			"m_ScriptingClassIdentifier", "Gradient", "Type*", "int2_storage", "int3_storage", "BoundsInt",
			"m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "FileSize", "Hash128"
		};
		return Encoding.ASCII.GetBytes( string.Join( '\0', common ) + '\0' );
	}

	static string ReadTypeTreeString( byte[] localBuffer, uint offset, int fileOffset )
	{
		var buf = (offset & 0x80000000u) != 0 ? CommonStringBuffer : localBuffer;
		var idx = (int)(offset & 0x7FFFFFFFu);
		if ( idx < 0 || idx >= buf.Length )
			throw new InvalidDataException( $"Invalid type-tree string offset {idx} at file offset {fileOffset}." );
		var end = Array.IndexOf( buf, (byte)0, idx );
		if ( end < 0 )
			throw new InvalidDataException( $"Unterminated type-tree string at file offset {fileOffset}." );
		return Encoding.UTF8.GetString( buf, idx, end - idx );
	}

	sealed class TypeNode
	{
		public int Level;
		public string Type = "";
		public string Name = "";
		public int ByteSize;
		public int MetaFlag;
		public List<TypeNode> Children { get; } = new();
	}

	sealed record SerializedType( int ClassId, TypeNode Root );
	sealed record ObjectEntry( long PathId, long AbsStart, int ByteSize, int TypeIndex );
	sealed record ParsedFile( string UnityVersion, SerializedType[] Types, ObjectEntry[] Objects, string[] ExternalGuids );

	static void Require( byte[] data, int pos, int count, string field )
	{
		if ( pos < 0 || count < 0 || pos + (long)count > data.Length )
			throw new InvalidDataException( $"Unexpected end of binary TerrainData at byte offset {pos} reading {field} (need {count} byte(s), length {data.Length})." );
	}

	static int Align4( int pos ) => (pos + 3) & ~3;

	static string ReadNullTerminated( byte[] data, ref int pos, string field )
	{
		var start = pos;
		if ( pos < 0 || pos >= data.Length )
			throw new InvalidDataException( $"Unexpected end of binary TerrainData at byte offset {pos} reading {field}." );
		var end = Array.IndexOf( data, (byte)0, pos );
		if ( end < 0 )
			throw new InvalidDataException( $"Unterminated string for {field} starting at byte offset {start}." );
		pos = end + 1;
		return Encoding.UTF8.GetString( data, start, end - start );
	}

	static ParsedFile ParseHeaderAndMetadata( byte[] data, bool requireTypeTree )
	{
		if ( data.Length < 24 )
			throw new InvalidDataException( $"File too small ({data.Length} bytes) for a Unity binary asset." );
		var metaSize = BinaryPrimitives.ReadUInt32BigEndian( data.AsSpan( 0, 4 ) );
		var fileSize = BinaryPrimitives.ReadUInt32BigEndian( data.AsSpan( 4, 4 ) );
		var version = BinaryPrimitives.ReadUInt32BigEndian( data.AsSpan( 8, 4 ) );
		var dataOffset = BinaryPrimitives.ReadUInt32BigEndian( data.AsSpan( 12, 4 ) );
		var endian = data[16];
		if ( version is < 15 or > 21 )
			throw new InvalidDataException( $"Unsupported Unity SerializedFile version {version} at byte offset 8." );
		if ( fileSize != (uint)data.Length )
			throw new InvalidDataException( $"Corrupted SerializedFile header at byte offset 4: header fileSize {fileSize} != actual {data.Length}." );
		if ( dataOffset > (uint)data.Length || metaSize > (uint)data.Length )
			throw new InvalidDataException( $"Corrupted SerializedFile offsets at byte offset 0..16: metaSize={metaSize}, dataOffset={dataOffset}." );
		if ( endian != 0 )
			throw new InvalidDataException( $"Unsupported big-endian SerializedFile payload (endian={endian}) at byte offset 16." );

		var pos = 20;
		var unityVersion = ReadNullTerminated( data, ref pos, "unityVersion" );
		Require( data, pos, 5, "targetPlatform/enableTypeTree" );
		pos += 4; // targetPlatform
		var enableTypeTree = data[pos++] != 0;
		if ( requireTypeTree && !enableTypeTree )
			throw new InvalidDataException( $"TerrainData has no embedded type tree (enableTypeTree=0) at byte offset {pos - 1}." );

		Require( data, pos, 4, "typeCount" );
		var typeCount = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
		pos += 4;
		if ( typeCount is < 0 or > 4096 )
			throw new InvalidDataException( $"Invalid typeCount {typeCount} at byte offset {pos - 4}." );

		var types = new SerializedType[typeCount];
		for ( var ti = 0; ti < typeCount; ti++ )
		{
			Require( data, pos, 5, $"type[{ti}].classId" );
			var classId = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
			pos += 4;
			pos += 1; // isStrippedType
			int scriptTypeIndex = -1;
			if ( version >= 17 )
			{
				Require( data, pos, 2, $"type[{ti}].scriptTypeIndex" );
				scriptTypeIndex = BinaryPrimitives.ReadInt16LittleEndian( data.AsSpan( pos, 2 ) );
				pos += 2;
			}
			if ( classId == ClassIdMonoBehaviour || (version >= 17 && scriptTypeIndex >= 0) )
			{
				Require( data, pos, 16, $"type[{ti}].scriptId" );
				pos += 16;
			}
			Require( data, pos, 16, $"type[{ti}].oldTypeHash" );
			pos += 16;

			TypeNode root = null;
			if ( enableTypeTree )
			{
				Require( data, pos, 8, $"type[{ti}].typeTreeCounts" );
				var nodeCount = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
				var stringLen = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos + 4, 4 ) );
				pos += 8;
				if ( nodeCount is <= 0 or > 100000 || stringLen is < 0 or > 10_000_000 )
					throw new InvalidDataException( $"Corrupted type tree counts (nodes={nodeCount}, strLen={stringLen}) at byte offset {pos - 8}." );

				var nodeBytes = version >= 19 ? 32 : 24;
				Require( data, pos, nodeCount * nodeBytes, $"type[{ti}].nodes" );
				var nodesOffset = pos;
				pos += nodeCount * nodeBytes;
				Require( data, pos, stringLen, $"type[{ti}].stringBuffer" );
				var localStrings = data.AsSpan( pos, stringLen ).ToArray();
				pos += stringLen;
				if ( version >= 21 )
				{
					Require( data, pos, 4, $"type[{ti}].depCount" );
					var depCount = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
					pos += 4;
					if ( depCount is < 0 or > 100000 )
						throw new InvalidDataException( $"Invalid typeDependencies count {depCount} at byte offset {pos - 4}." );
					Require( data, pos, depCount * 4, $"type[{ti}].deps" );
					pos += depCount * 4;
				}

				var stack = new Stack<TypeNode>();
				for ( var ni = 0; ni < nodeCount; ni++ )
				{
					var noff = nodesOffset + ni * nodeBytes;
					var level = data[noff + 2];
					var typeStrOff = BinaryPrimitives.ReadUInt32LittleEndian( data.AsSpan( noff + 4, 4 ) );
					var nameStrOff = BinaryPrimitives.ReadUInt32LittleEndian( data.AsSpan( noff + 8, 4 ) );
					var byteSize = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( noff + 12, 4 ) );
					var metaFlag = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( noff + 20, 4 ) );
					var node = new TypeNode
					{
						Level = level,
						Type = ReadTypeTreeString( localStrings, typeStrOff, noff + 4 ),
						Name = ReadTypeTreeString( localStrings, nameStrOff, noff + 8 ),
						ByteSize = byteSize,
						MetaFlag = metaFlag
					};
					while ( stack.Count > 0 && stack.Peek().Level >= level ) stack.Pop();
					if ( stack.Count > 0 ) stack.Peek().Children.Add( node );
					else root = node;
					stack.Push( node );
				}
			}
			types[ti] = new SerializedType( classId, root );
		}

		Require( data, pos, 4, "objectCount" );
		var objCount = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
		pos += 4;
		if ( objCount is < 0 or > 100000 )
			throw new InvalidDataException( $"Invalid objectCount {objCount} at byte offset {pos - 4}." );
		var objects = new ObjectEntry[objCount];
		for ( var oi = 0; oi < objCount; oi++ )
		{
			pos = Align4( pos );
			Require( data, pos, 20, $"object[{oi}]" );
			var pathId = BinaryPrimitives.ReadInt64LittleEndian( data.AsSpan( pos, 8 ) );
			var byteStart = BinaryPrimitives.ReadUInt32LittleEndian( data.AsSpan( pos + 8, 4 ) );
			var byteSize = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos + 12, 4 ) );
			var typeIdx = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos + 16, 4 ) );
			pos += 20;
			var absStart = (long)dataOffset + byteStart;
			if ( byteSize < 0 || absStart + byteSize > data.Length )
				throw new InvalidDataException( $"Object {pathId} range [{absStart}..{absStart + byteSize}] exceeds file size {data.Length}." );
			if ( typeIdx < 0 || typeIdx >= types.Length )
				throw new InvalidDataException( $"Object {pathId} has invalid typeIndex {typeIdx} at byte offset {pos - 4}." );
			objects[oi] = new ObjectEntry( pathId, absStart, byteSize, typeIdx );
		}

		Require( data, pos, 4, "scriptCount" );
		var scriptCount = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
		pos += 4;
		if ( scriptCount is < 0 or > 100000 )
			throw new InvalidDataException( $"Invalid scriptCount {scriptCount} at byte offset {pos - 4}." );
		Require( data, pos, scriptCount * 12, "scriptTypes" );
		pos += scriptCount * 12;

		Require( data, pos, 4, "externalCount" );
		var extCount = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
		pos += 4;
		if ( extCount is < 0 or > 100000 )
			throw new InvalidDataException( $"Invalid externalCount {extCount} at byte offset {pos - 4}." );
		var externals = new string[extCount];
		for ( var ei = 0; ei < extCount; ei++ )
		{
			ReadNullTerminated( data, ref pos, $"external[{ei}].tempEmpty" );
			Require( data, pos, 20, $"external[{ei}].guid" );
			var sb = new StringBuilder( 32 );
			for ( var g = 0; g < 16; g++ )
			{
				var b = data[pos + g];
				sb.Append( (b & 0xF).ToString( "x" ) ).Append( (b >> 4).ToString( "x" ) );
			}
			pos += 16;
			pos += 4; // type
			ReadNullTerminated( data, ref pos, $"external[{ei}].pathName" );
			externals[ei] = sb.ToString();
		}

		return new ParsedFile( unityVersion, types, objects, externals );
	}

	/// <summary>True when <paramref name="path"/> is a Unity Force-Binary SerializedFile containing a TerrainData object.</summary>
	public static bool IsTerrainDataAsset( string path )
	{
		try
		{
			if ( !File.Exists( path ) ) return false;
			var info = new FileInfo( path );
			if ( info.Length < 24 || info.Length > 512L * 1024 * 1024 ) return false;
			using var fs = File.OpenRead( path );
			var header = new byte[20];
			if ( fs.Read( header, 0, 20 ) != 20 ) return false;
			var metaSize = BinaryPrimitives.ReadUInt32BigEndian( header.AsSpan( 0, 4 ) );
			var fileSize = BinaryPrimitives.ReadUInt32BigEndian( header.AsSpan( 4, 4 ) );
			var version = BinaryPrimitives.ReadUInt32BigEndian( header.AsSpan( 8, 4 ) );
			var dataOffset = BinaryPrimitives.ReadUInt32BigEndian( header.AsSpan( 12, 4 ) );
			if ( version is < 15 or > 21 || fileSize != (uint)info.Length || dataOffset > fileSize || metaSize > fileSize || header[16] != 0 )
				return false;
			var metaLen = (int)Math.Min( dataOffset, fileSize );
			var meta = new byte[metaLen];
			fs.Position = 0;
			var read = 0;
			while ( read < metaLen )
			{
				var n = fs.Read( meta, read, metaLen - read );
				if ( n == 0 ) break;
				read += n;
			}
			if ( read < 24 ) return false;
			var pos = 20;
			var verEnd = Array.IndexOf( meta, (byte)0, pos );
			if ( verEnd < 0 || verEnd + 10 > metaLen ) return false;
			pos = verEnd + 1 + 4;
			var enableTt = meta[pos++] != 0;
			var typeCount = BinaryPrimitives.ReadInt32LittleEndian( meta.AsSpan( pos, 4 ) );
			pos += 4;
			if ( typeCount is <= 0 or > 4096 ) return false;
			for ( var ti = 0; ti < typeCount; ti++ )
			{
				if ( pos + 5 > metaLen ) return false;
				var classId = BinaryPrimitives.ReadInt32LittleEndian( meta.AsSpan( pos, 4 ) );
				if ( classId == ClassIdTerrainData ) return true;
				pos += 5;
				int scriptIdx = -1;
				if ( version >= 17 ) { if ( pos + 2 > metaLen ) return false; scriptIdx = BinaryPrimitives.ReadInt16LittleEndian( meta.AsSpan( pos, 2 ) ); pos += 2; }
				if ( classId == ClassIdMonoBehaviour || (version >= 17 && scriptIdx >= 0) ) pos += 16;
				pos += 16;
				if ( enableTt )
				{
					if ( pos + 8 > metaLen ) return false;
					var nc = BinaryPrimitives.ReadInt32LittleEndian( meta.AsSpan( pos, 4 ) );
					var sl = BinaryPrimitives.ReadInt32LittleEndian( meta.AsSpan( pos + 4, 4 ) );
					pos += 8 + nc * (version >= 19 ? 32 : 24) + sl;
					if ( version >= 21 )
					{
						if ( pos + 4 > metaLen ) return false;
						var dc = BinaryPrimitives.ReadInt32LittleEndian( meta.AsSpan( pos, 4 ) );
						pos += 4 + dc * 4;
					}
				}
			}
			return false;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>External .terrainlayer GUIDs referenced by a binary TerrainData asset.</summary>
	public static string[] ReadLayerGuids( string path )
	{
		if ( !IsTerrainDataAsset( path ) ) return Array.Empty<string>();
		try { return ReadInternal( path, readTextures: false ).LayerGuids; }
		catch { return Array.Empty<string>(); }
	}

	static object ReadNode( TypeNode node, byte[] data, ref int pos, int limit, string path, Dictionary<string, long> offsets )
	{
		var curPath = string.IsNullOrEmpty( path ) ? node.Name : $"{path}.{node.Name}";
		var align = (node.MetaFlag & AlignFlag) != 0;
		var start = pos;
		if ( node.Name is "m_Resolution" or "m_Scale" or "m_AlphamapResolution" or "m_BaseMapResolution" or "m_Name" )
			offsets?.TryAdd( curPath, start );

		object result;
		switch ( node.Type )
		{
			case "SInt8": CheckNeed( pos, 1, limit, curPath, node.Type ); result = (sbyte)data[pos++]; break;
			case "UInt8":
			case "char": CheckNeed( pos, 1, limit, curPath, node.Type ); result = data[pos++]; break;
			case "bool": CheckNeed( pos, 1, limit, curPath, node.Type ); result = data[pos++] != 0; break;
			case "SInt16":
			case "short": CheckNeed( pos, 2, limit, curPath, node.Type ); result = BinaryPrimitives.ReadInt16LittleEndian( data.AsSpan( pos, 2 ) ); pos += 2; break;
			case "UInt16":
			case "unsigned short": CheckNeed( pos, 2, limit, curPath, node.Type ); result = BinaryPrimitives.ReadUInt16LittleEndian( data.AsSpan( pos, 2 ) ); pos += 2; break;
			case "SInt32":
			case "int": CheckNeed( pos, 4, limit, curPath, node.Type ); result = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) ); pos += 4; break;
			case "UInt32":
			case "unsigned int": CheckNeed( pos, 4, limit, curPath, node.Type ); result = BinaryPrimitives.ReadUInt32LittleEndian( data.AsSpan( pos, 4 ) ); pos += 4; break;
			case "SInt64":
			case "long long": CheckNeed( pos, 8, limit, curPath, node.Type ); result = BinaryPrimitives.ReadInt64LittleEndian( data.AsSpan( pos, 8 ) ); pos += 8; break;
			case "UInt64":
			case "unsigned long long":
			case "FileSize": CheckNeed( pos, 8, limit, curPath, node.Type ); result = BinaryPrimitives.ReadUInt64LittleEndian( data.AsSpan( pos, 8 ) ); pos += 8; break;
			case "float": CheckNeed( pos, 4, limit, curPath, node.Type ); result = BinaryPrimitives.ReadSingleLittleEndian( data.AsSpan( pos, 4 ) ); pos += 4; break;
			case "double": CheckNeed( pos, 8, limit, curPath, node.Type ); result = BinaryPrimitives.ReadDoubleLittleEndian( data.AsSpan( pos, 8 ) ); pos += 8; break;
			case "string":
			{
				CheckNeed( pos, 4, limit, curPath, node.Type );
				var len = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
				pos += 4;
				CheckNeed( pos, len, limit, curPath, node.Type );
				result = Encoding.UTF8.GetString( data, pos, len );
				pos = Align4( pos + len );
				break;
			}
			case "TypelessData":
			{
				CheckNeed( pos, 4, limit, curPath, node.Type );
				var len = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
				pos += 4;
				CheckNeed( pos, len, limit, curPath, node.Type );
				var bytes = new byte[len];
				Buffer.BlockCopy( data, pos, bytes, 0, len );
				pos = Align4( pos + len );
				result = bytes;
				break;
			}
			default:
			{
				if ( node.Children.Count > 0 && node.Children[0].Type == "Array" )
				{
					var arr = node.Children[0];
					if ( arr.Children.Count < 2 )
						throw new InvalidDataException( $"Malformed Array type tree on '{curPath}' at byte offset {pos}." );
					offsets?.TryAdd( curPath, start );
					CheckNeed( pos, 4, limit, curPath, node.Type );
					var count = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( pos, 4 ) );
					pos += 4;
					if ( count < 0 )
						throw new InvalidDataException( $"Negative array count {count} in '{curPath}' at byte offset {pos - 4}." );
					var elem = arr.Children[1];
					if ( elem.Type is "UInt8" or "char" or "SInt8" or "bool" && (elem.MetaFlag & AlignFlag) == 0 && elem.ByteSize == 1 )
					{
						CheckNeed( pos, count, limit, curPath, node.Type );
						var bytes = new byte[count];
						Buffer.BlockCopy( data, pos, bytes, 0, count );
						pos += count;
						result = bytes;
					}
					else if ( elem.Type is "SInt16" or "short" && (elem.MetaFlag & AlignFlag) == 0 )
					{
						if ( count > int.MaxValue / 2 )
							throw new InvalidDataException( $"Overflow SInt16 array count {count} in '{curPath}' at byte offset {pos - 4}." );
						CheckNeed( pos, count * 2, limit, curPath, node.Type );
						var shorts = new short[count];
						for ( var i = 0; i < count; i++ )
							shorts[i] = BinaryPrimitives.ReadInt16LittleEndian( data.AsSpan( pos + i * 2, 2 ) );
						pos += count * 2;
						result = shorts;
					}
					else
					{
						if ( count > 1_000_000 )
							throw new InvalidDataException( $"Implausible object array count {count} in '{curPath}' at byte offset {pos - 4}." );
						var list = new object[count];
						for ( var i = 0; i < count; i++ )
						{
							var elemStart = pos;
							list[i] = ReadNode( elem, data, ref pos, limit, curPath, null );
							if ( count > 1 && pos <= elemStart )
								throw new InvalidDataException( $"Zero-length element in '{curPath}' array (count={count}) at byte offset {pos}." );
						}
						result = list;
					}
					if ( (arr.MetaFlag & AlignFlag) != 0 ) pos = Align4( pos );
				}
				else
				{
					var map = new Dictionary<string, object>( StringComparer.Ordinal );
					foreach ( var ch in node.Children )
						map[ch.Name] = ReadNode( ch, data, ref pos, limit, curPath, offsets );
					result = map;
				}
				break;
			}
		}

		if ( align ) pos = Align4( pos );
		return result;
	}

	static void CheckNeed( int pos, int n, int limit, string path, string type )
	{
		if ( pos < 0 || n < 0 || pos + (long)n > limit )
			throw new InvalidDataException( $"Truncated field '{path}' ({type}) at byte offset {pos} (need {n} byte(s), limit {limit})." );
	}

	static T Field<T>( Dictionary<string, object> dict, string name )
	{
		if ( !dict.TryGetValue( name, out var v ) || v is not T typed )
			throw new InvalidDataException( $"Missing or mismatched TerrainData field '{name}' (expected {typeof( T ).Name})." );
		return typed;
	}

	static Dictionary<string, object> AsDict( object value, string context ) =>
		value as Dictionary<string, object> ?? throw new InvalidDataException( $"Malformed {context} structure in TerrainData." );

	/// <summary>Parses a Unity Force-Binary TerrainData asset using its embedded type tree.</summary>
	public static TerrainData Read( string path ) => ReadInternal( path, readTextures: true );

	static TerrainData ReadInternal( string path, bool readTextures )
	{
		var info = new FileInfo( path );
		if ( info.Length > 512L * 1024 * 1024 )
			throw new InvalidDataException( $"TerrainData '{path}' ({info.Length} bytes) exceeds the 512 MiB binary limit." );
		var data = File.ReadAllBytes( path );
		var parsed = ParseHeaderAndMetadata( data, requireTypeTree: true );
		var textures = new Dictionary<long, AlphaTexture>();
		Dictionary<string, object> terrainObj = null;
		var fieldOffsets = new Dictionary<string, long>( StringComparer.Ordinal );
		long terrainAbsStart = 0;

		foreach ( var obj in parsed.Objects )
		{
			var type = parsed.Types[obj.TypeIndex];
			var pos = (int)obj.AbsStart;
			var limit = pos + obj.ByteSize;
			if ( readTextures && type.ClassId == ClassIdTexture2D )
			{
				var tex = AsDict( ReadNode( type.Root, data, ref pos, limit, "", null ), $"Texture2D ({obj.PathId})" );
				if ( pos != limit )
					throw new InvalidDataException( $"Texture2D {obj.PathId} parse ended at {pos} instead of {limit}." );
				var w = Field<int>( tex, "m_Width" );
				var h = Field<int>( tex, "m_Height" );
				var fmt = Field<int>( tex, "m_TextureFormat" );
				var name = Field<string>( tex, "m_Name" );
				var img = Field<byte[]>( tex, "image data" );
				byte[] mip0 = Array.Empty<byte>();
				if ( fmt == TextureFormatRgba32 && w > 0 && h > 0 )
				{
					long needLong = (long)w * h * 4;
					if ( needLong > int.MaxValue || img.Length < needLong )
						throw new InvalidDataException( $"Texture2D '{name}' (pathID={obj.PathId}) RGBA32 data invalid/truncated: img={img.Length}, need={needLong}." );
					var need = (int)needLong;
					mip0 = new byte[need];
					Buffer.BlockCopy( img, 0, mip0, 0, need );
				}
				textures[obj.PathId] = new AlphaTexture( obj.PathId, name, w, h, fmt, mip0 );
			}
			else if ( type.ClassId == ClassIdTerrainData )
			{
				terrainAbsStart = obj.AbsStart;
				terrainObj = AsDict( ReadNode( type.Root, data, ref pos, limit, "", fieldOffsets ), $"TerrainData ({obj.PathId})" );
				if ( pos != limit )
					throw new InvalidDataException( $"TerrainData {obj.PathId} parse ended at {pos} instead of {limit}." );
			}
		}

		if ( terrainObj == null )
			throw new InvalidDataException( $"No TerrainData (classID {ClassIdTerrainData}) object found in '{path}'." );

		var tdName = Field<string>( terrainObj, "m_Name" );
		var hm = Field<Dictionary<string, object>>( terrainObj, "m_Heightmap" );
		var resolution = Field<int>( hm, "m_Resolution" );
		if ( resolution < 2 || resolution > 8193 )
			throw new InvalidDataException( $"Invalid TerrainData m_Resolution {resolution} at offset {fieldOffsets.GetValueOrDefault( "Base.m_Heightmap.m_Resolution" )}." );
		var heights = Field<short[]>( hm, "m_Heights" );
		if ( heights.Length != resolution * resolution )
			throw new InvalidDataException( $"TerrainData m_Heights length {heights.Length} != {resolution}*{resolution} at offset {fieldOffsets.GetValueOrDefault( "Base.m_Heightmap.m_Heights" )}." );
		var holes = Field<byte[]>( hm, "m_Holes" );
		var scaleDict = Field<Dictionary<string, object>>( hm, "m_Scale" );
		var scaleX = Field<float>( scaleDict, "x" );
		var scaleY = Field<float>( scaleDict, "y" );
		var scaleZ = Field<float>( scaleDict, "z" );

		var splat = Field<Dictionary<string, object>>( terrainObj, "m_SplatDatabase" );
		var alphaRes = Field<int>( splat, "m_AlphamapResolution" );
		if ( alphaRes < 0 || alphaRes > 8192 )
			throw new InvalidDataException( $"Invalid TerrainData m_AlphamapResolution {alphaRes} at offset {fieldOffsets.GetValueOrDefault( "Base.m_SplatDatabase.m_AlphamapResolution" )}." );
		var alphaPtrs = Field<object[]>( splat, "m_AlphaTextures" );
		var alphaList = new List<AlphaTexture>( alphaPtrs.Length );
		if ( readTextures )
		{
			foreach ( var ptrObj in alphaPtrs )
			{
				var ptr = AsDict( ptrObj, "m_AlphaTextures PPtr" );
				var fileId = Field<int>( ptr, "m_FileID" );
				var pathId = Field<long>( ptr, "m_PathID" );
				if ( fileId == 0 && pathId == 0 ) { alphaList.Add( null ); continue; }
				if ( fileId != 0 || !textures.TryGetValue( pathId, out var tex ) )
					throw new InvalidDataException( $"TerrainData m_AlphaTextures ref (fileID={fileId}, pathID={pathId}) missing embedded Texture2D." );
				if ( tex.TextureFormat != TextureFormatRgba32 )
					throw new InvalidDataException( $"Alpha texture '{tex.Name}' has unsupported TextureFormat {tex.TextureFormat} (expected {TextureFormatRgba32} RGBA32)." );
				if ( tex.Width != alphaRes || tex.Height != alphaRes )
					throw new InvalidDataException( $"Alpha texture '{tex.Name}' size {tex.Width}x{tex.Height} != m_AlphamapResolution {alphaRes}." );
				alphaList.Add( tex );
			}
		}

		var layerPtrs = Field<object[]>( splat, "m_TerrainLayers" );
		var layerGuids = new List<string>( layerPtrs.Length );
		foreach ( var ptrObj in layerPtrs )
		{
			var ptr = AsDict( ptrObj, "m_TerrainLayers PPtr" );
			var fileId = Field<int>( ptr, "m_FileID" );
			if ( fileId == 0 ) { layerGuids.Add( "" ); continue; }
			if ( fileId < 0 || fileId > parsed.ExternalGuids.Length )
				throw new InvalidDataException( $"TerrainData m_TerrainLayers invalid external fileID {fileId}." );
			layerGuids.Add( parsed.ExternalGuids[fileId - 1] );
		}

		return new TerrainData( tdName, resolution, scaleX, scaleY, scaleZ, heights, holes, alphaRes,
			alphaList.ToArray(), layerGuids.ToArray(), fieldOffsets );
	}

	/// <summary>Converts one Unity SInt16 height sample to s&amp;box ushort R16 via HeightSampleOffset/Scale.</summary>
	public static ushort EncodeHeightSample( short sample )
	{
		var scaled = Math.Round( (sample - HeightSampleOffset) * HeightSampleScale );
		return (ushort)Math.Clamp( scaled, 0.0, ushort.MaxValue );
	}

	/// <summary>Inverse height sample transform for lossless re-encode verification.</summary>
	public static short DecodeHeightSample( ushort encoded )
	{
		var raw = Math.Round( encoded / HeightSampleScale + HeightSampleOffset );
		return (short)Math.Clamp( raw, short.MinValue, short.MaxValue );
	}

	static int PickTargetResolution( int sourceResolution )
	{
		if ( TargetResolution > 0 ) return TargetResolution;
		var pow2 = 1;
		while ( pow2 * 2 <= sourceResolution ) pow2 *= 2;
		return Math.Max( 2, pow2 );
	}

	/// <summary>
	/// Builds s&amp;box TerrainStorage JSON + BlobData sidecar (.terrain_d) from decoded Unity TerrainData.
	/// Axis remap matches UnityPrefabExport.Position (sbox +X = Unity +Z, sbox +Y = Unity -X).
	/// </summary>
	public static BuiltStorage BuildStorage( TerrainData data, IReadOnlyList<string> tmatPaths )
	{
		var res = PickTargetResolution( data.Resolution );
		var count = res * res;
		var heightMap = new ushort[count];
		var controlMap = new uint[count];

		// Heightmap: bilinear resample from Unity [iz * srcRes + ix] into s&box [sy * res + sx].
		var srcRes = data.Resolution;
		var scaleRatio = (srcRes - 1.0) / Math.Max( 1, res - 1 );
		for ( var sy = 0; sy < res; sy++ )
		{
			var ux = (res - 1 - sy) * scaleRatio;
			var ix0 = Math.Clamp( (int)Math.Floor( ux ), 0, srcRes - 1 );
			var ix1 = Math.Min( ix0 + 1, srcRes - 1 );
			var fx = ux - ix0;
			for ( var sx = 0; sx < res; sx++ )
			{
				var uz = sx * scaleRatio;
				var iz0 = Math.Clamp( (int)Math.Floor( uz ), 0, srcRes - 1 );
				var iz1 = Math.Min( iz0 + 1, srcRes - 1 );
				var fz = uz - iz0;

				var h00 = data.Heights[iz0 * srcRes + ix0];
				var h10 = data.Heights[iz0 * srcRes + ix1];
				var h01 = data.Heights[iz1 * srcRes + ix0];
				var h11 = data.Heights[iz1 * srcRes + ix1];
				var h0 = h00 + (h10 - h00) * fx;
				var h1 = h01 + (h11 - h01) * fx;
				var sample = (short)Math.Clamp( Math.Round( h0 + (h1 - h0) * fz ), short.MinValue, short.MaxValue );
				heightMap[sy * res + sx] = EncodeHeightSample( sample );
			}
		}

		// ControlMap: pack top-2 splat weights into CompactTerrainMaterial (5b base, 5b overlay, 8b blend, 1b hole).
		var layerCount = Math.Min( 32, Math.Min( tmatPaths.Count, data.AlphaTextures.Length * 4 ) );
		var alphaRes = data.AlphamapResolution;
		var alphaSq = (long)alphaRes * alphaRes;
		var holeRes = alphaRes > 0 && data.Holes.Length == alphaSq ? alphaRes
			: data.Holes.Length == (long)(srcRes - 1) * (srcRes - 1) ? srcRes - 1 : 0;

		for ( var sy = 0; sy < res; sy++ )
		{
			var ay = alphaRes > 0 ? Math.Clamp( (res - 1 - sy) * alphaRes / res, 0, alphaRes - 1 ) : 0;
			var hy = holeRes > 0 ? Math.Clamp( (res - 1 - sy) * holeRes / res, 0, holeRes - 1 ) : 0;
			for ( var sx = 0; sx < res; sx++ )
			{
				var ax = alphaRes > 0 ? Math.Clamp( sx * alphaRes / res, 0, alphaRes - 1 ) : 0;
				var hx = holeRes > 0 ? Math.Clamp( sx * holeRes / res, 0, holeRes - 1 ) : 0;

				var bestId = 0;
				var secondId = 0;
				byte bestW = 0;
				byte secondW = 0;

				if ( alphaRes > 0 )
				{
					var pxOffset = (ax * alphaRes + ay) * 4;
					for ( var layer = 0; layer < layerCount; layer++ )
					{
						var alphaTex = data.AlphaTextures[layer / 4];
						if ( alphaTex == null || pxOffset + (layer & 3) >= alphaTex.RgbaMip0.Length ) continue;
						var w = alphaTex.RgbaMip0[pxOffset + (layer & 3)];
						if ( w > bestW )
						{
							secondW = bestW;
							secondId = bestId;
							bestW = w;
							bestId = layer;
						}
						else if ( w > secondW )
						{
							secondW = w;
							secondId = layer;
						}
					}
				}

				byte blend = 0;
				if ( bestW == 0 )
				{
					bestId = 0;
					secondId = 0;
				}
				else if ( secondW == 0 )
				{
					secondId = bestId;
				}
				else
				{
					blend = (byte)Math.Clamp( (int)Math.Round( 255.0 * secondW / (bestW + secondW) ), 0, 255 );
				}

				var isHole = holeRes > 0 && data.Holes[hx * holeRes + hy] == 0;
				var packed = (uint)(bestId & 0x1F)
					| ((uint)(secondId & 0x1F) << 5)
					| ((uint)blend << 10)
					| (isHole ? (1u << 18) : 0u);
				controlMap[sy * res + sx] = packed;
			}
		}

		// Serialize TerrainMapBlob payload + BlobDataSerializer container.
		var payload = BuildMapBlobPayload( heightMap, controlMap, count );
		var blobId = DeriveContentGuid( payload );
		var sidecar = PackBlobContainer( blobId, version: 1, payload );

		var materialsArray = new JsonArray();
		foreach ( var mat in tmatPaths.Take( 32 ) )
			materialsArray.Add( JsonValue.Create( mat ) );

		var doc = new JsonObject
		{
			["Maps"] = new JsonObject { ["$blob"] = blobId.ToString() },
			["Resolution"] = res,
			["TerrainSize"] = data.TerrainSizeInches,
			["TerrainHeight"] = data.TerrainHeightInches,
			["Materials"] = materialsArray,
			["MaterialSettings"] = new JsonObject
			{
				["HeightBlendEnabled"] = true,
				["HeightBlendSharpness"] = DefaultHeightBlendSharpness,
				["Sampler"] = new JsonObject
				{
					["Filter"] = "Anisotropic",
					["AddressModeU"] = "Wrap",
					["AddressModeV"] = "Wrap",
					["AddressModeW"] = "Wrap",
					["MipLodBias"] = 0,
					["MaxAnisotropy"] = 8,
					["BorderColor"] = "0,0,0,0",
					["Index"] = 2
				}
			},
			["ResourceVersion"] = 3,
			["__references"] = new JsonArray(),
			["__version"] = 3
		};

		var json = doc.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );
		return new BuiltStorage( res, data.TerrainSizeInches, data.TerrainHeightInches, heightMap, controlMap, blobId, json, sidecar );
	}

	static byte[] BuildMapBlobPayload( ushort[] heightMap, uint[] controlMap, int length )
	{
		var hCompressed = Compress( MemoryMarshal.AsBytes( heightMap.AsSpan() ) );
		var cCompressed = Compress( MemoryMarshal.AsBytes( controlMap.AsSpan() ) );
		using var ms = new MemoryStream();
		using var bw = new BinaryWriter( ms, Encoding.UTF8, leaveOpen: true );
		bw.Write( 1 ); // TerrainMapBlob.Version
		bw.Write( 2 ); // map_count
		WriteMap( bw, "heightmap", sizeof( ushort ), length, hCompressed );
		WriteMap( bw, "splatmap", sizeof( uint ), length, cCompressed );
		bw.Flush();
		return ms.ToArray();
	}

	static void WriteMap( BinaryWriter bw, string name, byte elementSize, int length, byte[] compressed )
	{
		var nameBytes = Encoding.UTF8.GetBytes( name );
		bw.Write( nameBytes.Length );
		bw.Write( nameBytes );
		bw.Write( elementSize );
		bw.Write( length );
		bw.Write( compressed.Length );
		bw.Write( compressed );
	}

	static byte[] Compress( ReadOnlySpan<byte> raw )
	{
		using var ms = new MemoryStream();
		using ( var ds = new DeflateStream( ms, CompressionMode.Compress, leaveOpen: true ) )
			ds.Write( raw );
		return ms.ToArray();
	}

	static byte[] Decompress( byte[] compressed, int expectedBytes )
	{
		using var src = new MemoryStream( compressed );
		using var ds = new DeflateStream( src, CompressionMode.Decompress );
		using var dst = new MemoryStream( expectedBytes );
		ds.CopyTo( dst );
		return dst.ToArray();
	}

	static Guid DeriveContentGuid( byte[] payload )
	{
		var hash = MD5.HashData( payload );
		hash[7] = (byte)((hash[7] & 0x0F) | 0x80);
		hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
		return new Guid( hash );
	}

	static byte[] PackBlobContainer( Guid blobId, int version, byte[] payload )
	{
		using var ms = new MemoryStream( 40 + payload.Length );
		using var bw = new BinaryWriter( ms, Encoding.UTF8, leaveOpen: true );
		bw.Write( 1 ); // container version
		bw.Write( 1 ); // blob count
		bw.Write( blobId.ToByteArray() );
		bw.Write( version );
		bw.Write( 40L ); // HeaderSize (8) + 1 * TocEntrySize (32)
		bw.Write( payload.Length );
		bw.Write( payload );
		bw.Flush();
		return ms.ToArray();
	}

	/// <summary>Decodes a packed .terrain_d sidecar for headless round-trip verification.</summary>
	public static (ushort[] HeightMap, uint[] ControlMap, Guid BlobId) ReadStorageBlob( byte[] sidecar )
	{
		using var ms = new MemoryStream( sidecar );
		using var br = new BinaryReader( ms, Encoding.UTF8 );
		var containerVersion = br.ReadInt32();
		if ( containerVersion != 1 ) throw new InvalidDataException( $"Unexpected blob container version {containerVersion}." );
		var count = br.ReadInt32();
		if ( count != 1 ) throw new InvalidDataException( $"Expected 1 terrain blob entry, got {count}." );
		var blobId = new Guid( br.ReadBytes( 16 ) );
		br.ReadInt32(); // entry version
		var offset = br.ReadInt64();
		var size = br.ReadInt32();
		ms.Position = offset;
		var payload = br.ReadBytes( size );
		if ( payload.Length != size ) throw new InvalidDataException( "Truncated blob payload." );

		using var pms = new MemoryStream( payload );
		using var pbr = new BinaryReader( pms, Encoding.UTF8 );
		var blobVersion = pbr.ReadInt32();
		if ( blobVersion != 1 ) throw new InvalidDataException( $"Unexpected TerrainMapBlob version {blobVersion}." );
		var mapCount = pbr.ReadInt32();
		ushort[] heights = null;
		uint[] controls = null;
		for ( var i = 0; i < mapCount; i++ )
		{
			var nameLen = pbr.ReadInt32();
			var name = Encoding.UTF8.GetString( pbr.ReadBytes( nameLen ) );
			var elemSize = pbr.ReadByte();
			var elemCount = pbr.ReadInt32();
			var compLen = pbr.ReadInt32();
			var comp = pbr.ReadBytes( compLen );
			var raw = Decompress( comp, elemCount * elemSize );
			if ( name == "heightmap" )
			{
				heights = new ushort[elemCount];
				Buffer.BlockCopy( raw, 0, heights, 0, elemCount * sizeof( ushort ) );
			}
			else if ( name == "splatmap" )
			{
				controls = new uint[elemCount];
				Buffer.BlockCopy( raw, 0, controls, 0, elemCount * sizeof( uint ) );
			}
		}
		return (heights ?? Array.Empty<ushort>(), controls ?? Array.Empty<uint>(), blobId);
	}
}
