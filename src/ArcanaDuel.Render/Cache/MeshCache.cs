using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ArcanaDuel.Render;

/// <summary>One roster entry to build: a named sculpt with its detail setting.</summary>
public readonly struct SculptPart
{
    public readonly string Name;
    public readonly SculptNode Node;
    public readonly DetailSettings Detail;

    public SculptPart(string name, SculptNode node, DetailSettings detail)
    {
        Name = name;
        Node = node;
        Detail = detail;
    }
}

/// <summary>
/// Disk cache for meshed sculpts. The key is a stable SHA-256 of the sculpt
/// definition plus its detail setting, so an unchanged sculpt warm-loads and a
/// changed one rebuilds. Rosters build in parallel with a progress callback.
/// </summary>
public sealed class MeshCache
{
    private const int Magic = 0x4D534331; // "MSC1"
    private int _builds;

    public MeshCache(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
    }

    public string Folder { get; }

    /// <summary>How many cold builds (actual meshing runs) this cache has done.</summary>
    public int Builds => Volatile.Read(ref _builds);

    public static string ComputeKey(SculptNode node, DetailSettings detail)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            node.WriteDefinition(w);
            w.Write(detail.VoxelSize);
            w.Write(detail.PaddingVoxels);
            w.Write(detail.AoRadius);
            w.Write(detail.AoStrength);
        }

        byte[] hash = SHA256.HashData(ms.ToArray());
        return Convert.ToHexString(hash);
    }

    /// <summary>Warm-load the mesh if its key is cached, else mesh it and store it.</summary>
    public Mesh GetOrBuild(SculptPart part, out bool warm)
    {
        string key = ComputeKey(part.Node, part.Detail);
        string path = Path.Combine(Folder, key + ".mesh");
        if (File.Exists(path))
        {
            warm = true;
            return Load(path, part.Name);
        }

        warm = false;
        Mesh mesh = SurfaceNetsMesher.Mesh(part.Node, part.Detail, part.Name);
        Interlocked.Increment(ref _builds);
        string tmp = path + "." + Environment.CurrentManagedThreadId + ".tmp";
        Save(tmp, mesh);
        File.Move(tmp, path, overwrite: true);
        return mesh;
    }

    /// <summary>
    /// Build a whole roster in parallel. <paramref name="progress"/> reports
    /// (completed, total) as each part lands (cold or warm).
    /// </summary>
    public IReadOnlyDictionary<string, Mesh> BuildRoster(
        IReadOnlyList<SculptPart> parts, Action<int, int>? progress = null)
    {
        var result = new Dictionary<string, Mesh>(parts.Count);
        int done = 0;
        int total = parts.Count;
        var gate = new object();

        Parallel.For(0, parts.Count, i =>
        {
            Mesh mesh = GetOrBuild(parts[i], out _);
            int d = Interlocked.Increment(ref done);
            lock (gate)
            {
                result[parts[i].Name] = mesh;
            }

            progress?.Invoke(d, total);
        });

        return result;
    }

    private static void Save(string path, Mesh mesh)
    {
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write(Magic);
        w.Write(mesh.Name);
        WriteVec3(w, mesh.BoundsMin);
        WriteVec3(w, mesh.BoundsMax);
        w.Write(mesh.Vertices.Length);
        foreach (MeshVertex v in mesh.Vertices)
        {
            WriteVec3(w, v.Position);
            WriteVec3(w, v.Normal);
            WriteVec4(w, v.Color);
            w.Write(v.Occlusion);
            w.Write(v.Uv.X); w.Write(v.Uv.Y);
            w.Write(v.BoneIndices);
            WriteVec4(w, v.BoneWeights);
        }

        w.Write(mesh.Indices.Length);
        foreach (uint idx in mesh.Indices)
        {
            w.Write(idx);
        }
    }

    private static Mesh Load(string path, string name)
    {
        using var fs = File.OpenRead(path);
        using var r = new BinaryReader(fs);
        if (r.ReadInt32() != Magic)
        {
            throw new InvalidDataException($"Not a mesh cache file: {path}");
        }

        _ = r.ReadString(); // stored name (we use the caller's name)
        Vector3 bmin = ReadVec3(r);
        Vector3 bmax = ReadVec3(r);
        int vcount = r.ReadInt32();
        var verts = new MeshVertex[vcount];
        for (int i = 0; i < vcount; i++)
        {
            verts[i] = new MeshVertex
            {
                Position = ReadVec3(r),
                Normal = ReadVec3(r),
                Color = ReadVec4(r),
                Occlusion = r.ReadSingle(),
                Uv = new Vector2(r.ReadSingle(), r.ReadSingle()),
                BoneIndices = r.ReadUInt32(),
                BoneWeights = ReadVec4(r),
            };
        }

        int icount = r.ReadInt32();
        var indices = new uint[icount];
        for (int i = 0; i < icount; i++)
        {
            indices[i] = r.ReadUInt32();
        }

        return new Mesh
        {
            Vertices = verts,
            Indices = indices,
            Name = name,
            BoundsMin = bmin,
            BoundsMax = bmax,
        };
    }

    private static void WriteVec3(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
    private static void WriteVec4(BinaryWriter w, Vector4 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); w.Write(v.W); }
    private static Vector3 ReadVec3(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    private static Vector4 ReadVec4(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
}
