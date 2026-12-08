using System.Globalization;
using System.IO;
using System.Text;

namespace ArcanaDuel.Render;

/// <summary>
/// Wavefront OBJ dump of a <see cref="Mesh"/> (positions + normals) plus a sidecar
/// .col file of per-vertex RGBA, so the GL layer can render it and verify colour.
/// </summary>
public static class ObjWriter
{
    public static void Write(Mesh mesh, string objPath)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("# ArcanaDuel sculpt dump: ").Append(mesh.Name).Append('\n');
        sb.Append("# vertices ").Append(mesh.Vertices.Length)
          .Append(" triangles ").Append(mesh.Indices.Length / 3).Append('\n');

        foreach (MeshVertex v in mesh.Vertices)
        {
            sb.Append("v ")
              .Append(v.Position.X.ToString("R", ci)).Append(' ')
              .Append(v.Position.Y.ToString("R", ci)).Append(' ')
              .Append(v.Position.Z.ToString("R", ci)).Append('\n');
        }

        foreach (MeshVertex v in mesh.Vertices)
        {
            sb.Append("vn ")
              .Append(v.Normal.X.ToString("R", ci)).Append(' ')
              .Append(v.Normal.Y.ToString("R", ci)).Append(' ')
              .Append(v.Normal.Z.ToString("R", ci)).Append('\n');
        }

        uint[] idx = mesh.Indices;
        for (int i = 0; i + 2 < idx.Length; i += 3)
        {
            uint a = idx[i] + 1;
            uint b = idx[i + 1] + 1;
            uint c = idx[i + 2] + 1;
            sb.Append("f ")
              .Append(a).Append("//").Append(a).Append(' ')
              .Append(b).Append("//").Append(b).Append(' ')
              .Append(c).Append("//").Append(c).Append('\n');
        }

        File.WriteAllText(objPath, sb.ToString());

        var col = new StringBuilder();
        col.Append("# per-vertex RGBA + occlusion for ").Append(mesh.Name).Append('\n');
        foreach (MeshVertex v in mesh.Vertices)
        {
            col.Append(v.Color.X.ToString("R", ci)).Append(' ')
               .Append(v.Color.Y.ToString("R", ci)).Append(' ')
               .Append(v.Color.Z.ToString("R", ci)).Append(' ')
               .Append(v.Color.W.ToString("R", ci)).Append(' ')
               .Append(v.Occlusion.ToString("R", ci)).Append('\n');
        }

        File.WriteAllText(Path.ChangeExtension(objPath, ".col"), col.ToString());
    }
}
