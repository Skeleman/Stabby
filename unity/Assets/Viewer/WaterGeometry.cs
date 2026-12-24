using System.Collections.Generic;
using Stabby.World;
using Unity.Mathematics;
using UnityEngine;

namespace Stabby.Viewer
{
    public sealed class MeshParts
    {
        public string Name;
        public Vector3[] Verts, Norms;
        public Color[] Cols;
        public Vector2[] Uvs;
        public Vector4[] Uv1, Uv2, Uv3, Uv4;
        public int[] Tris;
    }

    public sealed class WaterSheet
    {
        public readonly List<Vector3> Verts = new List<Vector3>();
        public readonly List<Color> Cols = new List<Color>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<Vector4> Reach = new List<Vector4>(), Fall = new List<Vector4>(), Tint = new List<Vector4>(), Curt = new List<Vector4>();
        public readonly List<int> Tris = new List<int>(), Over = new List<int>();

        public MeshParts Parts(string name)
        {
            if (Verts.Count == 0) return null;
            var up = new Vector3[Verts.Count];
            for (int k = 0; k < up.Length; k++) up[k] = Vector3.up;
            var tris = new List<int>(Tris);
            tris.AddRange(Over);
            return new MeshParts { Name = name, Verts = Verts.ToArray(), Norms = up, Cols = Cols.ToArray(), Uvs = Uvs.ToArray(), Uv1 = Reach.ToArray(), Uv2 = Fall.ToArray(), Uv3 = Tint.ToArray(), Uv4 = Curt.ToArray(), Tris = tris.ToArray() };
        }
    }

    public readonly struct WaterSheetSink : IWaterSink
    {
        readonly WaterSheet to;

        public WaterSheetSink(WaterSheet sheet) { to = sheet; }

        public int Vertices => to.Verts.Count;

        static Vector4 Of(WaterVec v) => new Vector4(v.X, v.Y, v.Z, v.W);

        public void Add(in WaterVertex v)
        {
            to.Verts.Add(new Vector3(v.X, v.Y, v.Z));
            to.Cols.Add(new Color(v.R, v.G, v.B, v.A));
            to.Uvs.Add(new Vector2(v.U, v.V));
            to.Reach.Add(Of(v.Reach));
            to.Fall.Add(Of(v.Fall));
            to.Tint.Add(Of(v.Tint));
            to.Curt.Add(Of(v.Curt));
        }

        public void Triangle(int a, int b, int c, bool over)
        {
            var tris = over ? to.Over : to.Tris;
            tris.Add(a);
            tris.Add(b);
            tris.Add(c);
        }

        public void Foot(in WaterFoot f) { }
    }

    public static class WaterGeometry
    {
        public const float SeaNearHalf = 64f, SeaGrowth = 1.05f;
        static readonly Color SeaKind = new Color(0.5f, 0.5f, 0, LiquidCodes.Sea);

        public static Mesh ToMesh(MeshParts d)
        {
            var mesh = new Mesh { name = d.Name, indexFormat = d.Verts.Length > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(d.Verts);
            mesh.SetNormals(d.Norms);
            mesh.SetColors(d.Cols);
            if (d.Uvs != null) mesh.SetUVs(0, d.Uvs);
            if (d.Uv1 != null) mesh.SetUVs(1, d.Uv1);
            if (d.Uv2 != null) mesh.SetUVs(2, d.Uv2);
            if (d.Uv3 != null) mesh.SetUVs(3, d.Uv3);
            if (d.Uv4 != null) mesh.SetUVs(4, d.Uv4);
            mesh.SetTriangles(d.Tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
        public static WaterArrays Water(GeneratedWorld world, TerrainDetail detail) => new WaterArrays(WaterParts.Of(world, detail.Arrays, System.Array.Empty<CaveBrook>()), detail.Arrays);

        public static MeshParts Rivers(GeneratedWorld world, TerrainDetail detail)
        {
            var sheet = new WaterSheet();
            var sink = new WaterSheetSink(sheet);
            WaterMesh.Rivers(detail.Cells, Water(world, detail), WaterBox.All, WaterScale.Full, ref sink);
            return sheet.Parts("Rivers");
        }

        public static MeshParts Lakes(GeneratedWorld world, int cx, int cy, int cells)
        {
            float cm = world.Config.CellMeters;
            var sheet = new WaterSheet();
            var sink = new WaterSheetSink(sheet);
            LakeSheet.Sheet(new WorldLakes(world), cx * cm, cy * cm, 0.5f * cm, 2 * cells, ref sink);
            return sheet.Parts($"Water {cx},{cy}");
        }

        public static MeshParts Sea(int size, float cm)
        {
            float span = size * cm, reach = span * 2.5f;
            var axis = new List<float>();
            for (float x = 0; x <= SeaNearHalf; x += WaterQuery.SeaStep) axis.Add(x);
            for (float x = SeaNearHalf, d = WaterQuery.SeaStep; x < reach;) { d *= SeaGrowth; x += d; axis.Add(x); }
            var ax = new float[axis.Count * 2 - 1];
            for (int k = 0; k < axis.Count; k++) { ax[axis.Count - 1 + k] = axis[k]; ax[axis.Count - 1 - k] = -axis[k]; }
            int m = ax.Length;
            var verts = new List<Vector3>(m * m);
            var fall = new Vector4[m * m];
            for (int j = 0; j < m; j++)
                for (int i = 0; i < m; i++)
                {
                    float sx = Mathf.Max(ax[Mathf.Min(i + 1, m - 1)] - ax[i], ax[i] - ax[Mathf.Max(i - 1, 0)]);
                    float sz = Mathf.Max(ax[Mathf.Min(j + 1, m - 1)] - ax[j], ax[j] - ax[Mathf.Max(j - 1, 0)]);
                    fall[verts.Count] = new Vector4(1, 1, Mathf.Max(sx, sz), 0);
                    verts.Add(new Vector3(ax[i], 0, ax[j]));
                }
            var tris = new List<int>((m - 1) * (m - 1) * 6);
            for (int j = 0; j < m - 1; j++)
                for (int i = 0; i < m - 1; i++)
                {
                    int a = j * m + i;
                    tris.Add(a); tris.Add(a + m); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(a + m); tris.Add(a + m + 1);
                }
            int n = verts.Count;
            var up = new Vector3[n];
            var kind = new Color[n];
            for (int k = 0; k < n; k++) { up[k] = Vector3.up; kind[k] = SeaKind; }
            return new MeshParts { Name = "Sea", Verts = verts.ToArray(), Norms = up, Cols = kind, Tris = tris.ToArray(), Uvs = new Vector2[n], Uv1 = new Vector4[n], Uv2 = fall, Uv3 = new Vector4[n], Uv4 = new Vector4[n] };
        }
    }
}
