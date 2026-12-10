using System.Collections.Generic;
using UnityEngine;

/// <summary>Small mesh-building helpers for the temple traps (arrow wall, arrows, pressure plates).</summary>
public static class TempleTrapMeshes
{
    public class Builder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int>[] tris;
        public float uvScale = 1f;   // texture repeats per metre

        public Builder(int submeshes)
        {
            tris = new List<int>[submeshes];
            for (int i = 0; i < submeshes; i++) tris[i] = new List<int>();
        }

        /// <summary>Flat quad facing 'normal' (winding is fixed automatically), planar UVs.</summary>
        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) { var t = b; b = d; d = t; }
            int i = v.Count;
            foreach (var p in new[] { a, b, c, d }) { v.Add(p); n.Add(normal); uv.Add(Planar(p, normal) * uvScale); }
            tris[sub].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            int i = v.Count;
            foreach (var p in new[] { a, b, c }) { v.Add(p); n.Add(normal); uv.Add(Planar(p, normal) * uvScale); }
            tris[sub].AddRange(new[] { i, i + 1, i + 2 });
        }

        /// <summary>Axis-aligned box.</summary>
        public void Box(int sub, Vector3 min, Vector3 max, bool bottom = true)
        {
            Vector3 a = min, b = max;
            Quad(sub, new Vector3(a.x, b.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z), Vector3.up);
            if (bottom) Quad(sub, new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), new Vector3(a.x, a.y, b.z), Vector3.down);
            Quad(sub, new Vector3(a.x, a.y, b.z), new Vector3(b.x, a.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z), Vector3.forward);
            Quad(sub, new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(a.x, b.y, a.z), Vector3.back);
            Quad(sub, new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, b.y, a.z), Vector3.right);
            Quad(sub, new Vector3(a.x, a.y, a.z), new Vector3(a.x, a.y, b.z), new Vector3(a.x, b.y, b.z), new Vector3(a.x, b.y, a.z), Vector3.left);
        }

        public Mesh ToMesh(string name, Mesh into = null)
        {
            var m = into != null ? into : new Mesh { name = name, hideFlags = HideFlags.DontSave };
            m.Clear();
            m.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        static Vector2 Planar(Vector3 p, Vector3 normal)
        {
            Vector3 a = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            if (a.x >= a.y && a.x >= a.z) return new Vector2(p.z, p.y);
            if (a.y >= a.z) return new Vector2(p.x, p.z);
            return new Vector2(p.x, p.y);
        }
    }

    static Mesh arrow;

    /// <summary>
    /// Shared arrow mesh, about 60 cm long, pointing along +Z with the pivot at the very tip.
    /// Submeshes: 0 = wooden shaft, 1 = iron head, 2 = feathers.
    /// </summary>
    public static Mesh Arrow()
    {
        if (arrow != null) return arrow;
        const float L = 0.6f, headLen = 0.075f, headW = 0.017f, r = 0.0055f;
        var b = new Builder(3) { uvScale = 4f };

        // iron head: four-sided spike with a flat back
        Vector3 tip = Vector3.zero;
        var hb = new[] { new Vector3(headW, 0, -headLen), new Vector3(0, headW, -headLen), new Vector3(-headW, 0, -headLen), new Vector3(0, -headW, -headLen) };
        for (int i = 0; i < 4; i++) b.Tri(1, tip, hb[i], hb[(i + 1) % 4]);   // winds outward
        b.Quad(1, hb[0], hb[1], hb[2], hb[3], Vector3.back);
        // little socket where the head meets the shaft
        Ring(b, 1, -headLen, -headLen - 0.02f, r * 1.5f, 6);

        // wooden shaft
        Ring(b, 0, -headLen - 0.02f, -L, r, 6);
        Hex(b, 0, -L, r, Vector3.back);

        // three feathers near the back
        float f0 = -L + 0.14f, f1 = -L + 0.015f, h = 0.022f;
        for (int k = 0; k < 3; k++)
        {
            float ang = 90f + k * 120f;
            Vector3 dir = new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad), 0f);
            Vector3 side = Vector3.Cross(dir, Vector3.forward);
            Vector3 a = dir * r + new Vector3(0, 0, f0), bb = dir * (r + h) + new Vector3(0, 0, f0 - 0.035f),
                    c = dir * (r + h) + new Vector3(0, 0, f1), d = dir * r + new Vector3(0, 0, f1);
            b.Quad(2, a, bb, c, d, side);
            b.Quad(2, a, bb, c, d, -side);     // both sides visible
        }

        arrow = b.ToMesh("Temple Arrow");
        return arrow;
    }

    static Vector3 P(float r, float deg, float z) => new Vector3(Mathf.Cos(deg * Mathf.Deg2Rad) * r, Mathf.Sin(deg * Mathf.Deg2Rad) * r, z);

    static void Ring(Builder b, int sub, float z0, float z1, float r, int sides)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * 360f / sides, a1 = (i + 1) * 360f / sides, mid = (a0 + a1) * 0.5f;
            Vector3 nrm = new Vector3(Mathf.Cos(mid * Mathf.Deg2Rad), Mathf.Sin(mid * Mathf.Deg2Rad), 0f);
            b.Quad(sub, P(r, a0, z0), P(r, a1, z0), P(r, a1, z1), P(r, a0, z1), nrm);
        }
    }

    static void Hex(Builder b, int sub, float z, float r, Vector3 normal)
    {
        for (int i = 0; i < 6; i++)
        {
            Vector3 c = new Vector3(0, 0, z), p0 = P(r, i * 60f, z), p1 = P(r, (i + 1) * 60f, z);
            if (Vector3.Dot(Vector3.Cross(p0 - c, p1 - c), normal) < 0f) b.Tri(sub, c, p1, p0); else b.Tri(sub, c, p0, p1);
        }
    }
}
