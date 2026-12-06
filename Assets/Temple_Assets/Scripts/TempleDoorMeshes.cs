using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns a flat, one-sided carved door panel into solid door leaves (used by the gate door fix and the round-wall
/// double door). Works in "flat door space": x = across the door, y = up, z = out of the carved face.
/// </summary>
public static class TempleDoorMeshes
{
    public struct V { public Vector3 p, n; public Vector2 uv; }

    public class Panel
    {
        public List<V> v = new List<V>();
        public List<int> tris = new List<int>();
        public List<int> sub = new List<int>();   // submesh of each triangle
        public int subCount = 1;
    }

    /// <summary>
    /// Reads a mesh into flat door space. across / up / front are the mesh's own directions for "across the door",
    /// "up" and "out of the carved face". If they'd mirror the door, 'across' is turned round so it never reads mirrored
    /// (so the result may run the other way across; returned in acrossUsed). The mesh must be readable.
    /// </summary>
    public static Panel FromMesh(Mesh m, Vector3 across, Vector3 up, Vector3 front, out Vector3 acrossUsed)
    {
        if (Vector3.Dot(Vector3.Cross(across, up), front) < 0f) across = -across;
        acrossUsed = across;
        var p = new Panel { subCount = Mathf.Max(1, m.subMeshCount) };
        var pos = m.vertices; var nrm = m.normals; var uv = m.uv;
        for (int i = 0; i < pos.Length; i++)
        {
            Vector3 q = pos[i], n = nrm.Length == pos.Length ? nrm[i] : Vector3.zero;
            p.v.Add(new V
            {
                p = new Vector3(Vector3.Dot(q, across), Vector3.Dot(q, up), Vector3.Dot(q, front)),
                n = new Vector3(Vector3.Dot(n, across), Vector3.Dot(n, up), Vector3.Dot(n, front)),
                uv = uv.Length == pos.Length ? uv[i] : Vector2.zero,
            });
        }
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var t = m.GetTriangles(s);
            for (int i = 0; i + 2 < t.Length; i += 3) { p.tris.Add(t[i]); p.tris.Add(t[i + 1]); p.tris.Add(t[i + 2]); p.sub.Add(s); }
        }
        return p;
    }

    /// <summary>A mesh that is already in flat door space (like the saved carved panel).</summary>
    public static Panel FromFlatMesh(Mesh m) => FromMesh(m, Vector3.right, Vector3.up, Vector3.forward, out _);

    /// <summary>Saves a panel as a (readable) mesh, still in flat door space.</summary>
    public static Mesh ToFlatMesh(Panel p, Mesh into, string name)
    {
        var m = into != null ? into : new Mesh();
        m.Clear();
        m.name = name;
        m.indexFormat = p.v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        var P = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>();
        foreach (var v in p.v) { P.Add(v.p); N.Add(v.n); U.Add(v.uv); }
        m.SetVertices(P); m.SetNormals(N); m.SetUVs(0, U);
        m.subMeshCount = p.subCount;
        for (int s = 0; s < p.subCount; s++)
        {
            var t = new List<int>();
            for (int i = 0, ti = 0; i < p.tris.Count; i += 3, ti++)
                if (p.sub[ti] == s) { t.Add(p.tris[i]); t.Add(p.tris[i + 1]); t.Add(p.tris[i + 2]); }
            m.SetTriangles(t, s);
        }
        m.RecalculateBounds();
        return m;
    }

    /// <summary>Where the carving is: its left / right / bottom / top, its depth, and the seam between the two leaves.</summary>
    public struct Layout
    {
        public float xMin, xMax;          // whole panel
        public float carvedMin, carvedMax;// carved part only (without flat bits sticking out at the sides)
        public float seam;                // middle line between the two leaves
        public float bottom, top;
        public float back, front;         // carved surface depth range (z)
    }

    public static Layout Analyse(Panel p)
    {
        var L = new Layout { xMin = float.MaxValue, xMax = float.MinValue, carvedMin = float.MaxValue, carvedMax = float.MinValue,
                             bottom = float.MaxValue, top = float.MinValue, back = float.MaxValue, front = float.MinValue };
        if (p.v.Count == 0) return default;
        var zs = new List<float>(p.v.Count);
        foreach (var v in p.v)
        {
            zs.Add(v.p.z);
            L.xMin = Mathf.Min(L.xMin, v.p.x); L.xMax = Mathf.Max(L.xMax, v.p.x);
        }
        zs.Sort();
        float median = zs[zs.Count / 2];
        float band = (L.xMax - L.xMin) * 0.03f;   // the carving's relief stays within this of its middle depth
        foreach (var v in p.v)
        {
            if (Mathf.Abs(v.p.z - median) > band) continue;
            L.carvedMin = Mathf.Min(L.carvedMin, v.p.x); L.carvedMax = Mathf.Max(L.carvedMax, v.p.x);
            L.bottom = Mathf.Min(L.bottom, v.p.y); L.top = Mathf.Max(L.top, v.p.y);
            L.back = Mathf.Min(L.back, v.p.z); L.front = Mathf.Max(L.front, v.p.z);
        }
        if (L.carvedMin > L.carvedMax) { L.carvedMin = L.xMin; L.carvedMax = L.xMax; }

        // seam: the deepest groove / strongest ridge near the middle of the carving
        float mid = (L.carvedMin + L.carvedMax) * 0.5f, reach = (L.carvedMax - L.carvedMin) * 0.15f;
        float best = -1f; L.seam = mid;
        foreach (var v in p.v)
        {
            if (Mathf.Abs(v.p.x - mid) > reach || Mathf.Abs(v.p.z - median) > band) continue;
            float d = Mathf.Abs(v.p.z - median);
            if (d > best) { best = d; L.seam = v.p.x; }
        }
        return L;
    }

    static V Lerp(V a, V b, float t) => new V { p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t).normalized, uv = Vector2.Lerp(a.uv, b.uv, t) };

    /// <summary>The part of the panel with x0 &lt;= x &lt;= x1 and y0 &lt;= y &lt;= y1 (triangles on the edge are cut).</summary>
    public static Panel Clip(Panel src, float x0, float x1, float y0, float y1)
    {
        var res = new Panel { subCount = src.subCount };
        var poly = new List<V>(8); var next = new List<V>(8);
        // planes: keep  sign * (coord - value) >= 0
        var planes = new (int axis, float value, float sign)[] { (0, x0, 1f), (0, x1, -1f), (1, y0, 1f), (1, y1, -1f) };
        for (int i = 0, ti = 0; i < src.tris.Count; i += 3, ti++)
        {
            poly.Clear();
            poly.Add(src.v[src.tris[i]]); poly.Add(src.v[src.tris[i + 1]]); poly.Add(src.v[src.tris[i + 2]]);
            foreach (var (axis, value, sign) in planes)
            {
                if (float.IsInfinity(value) || poly.Count < 3) continue;
                next.Clear();
                for (int k = 0; k < poly.Count; k++)
                {
                    V a = poly[k], c = poly[(k + 1) % poly.Count];
                    float da = sign * (a.p[axis] - value), dc = sign * (c.p[axis] - value);
                    if (da >= 0f) next.Add(a);
                    if ((da >= 0f) != (dc >= 0f)) next.Add(Lerp(a, c, da / (da - dc)));
                }
                var t = poly; poly = next; next = t;
            }
            if (poly.Count < 3) continue;
            int start = res.v.Count;
            res.v.AddRange(poly);
            for (int k = 1; k + 1 < poly.Count; k++) { res.tris.Add(start); res.tris.Add(start + k); res.tris.Add(start + k + 1); res.sub.Add(src.sub[ti]); }
        }
        return res;
    }

    /// <summary>Moves then scales every point: p = (p + offset) * scale (normals follow).</summary>
    public static void Map(Panel p, Vector3 offset, Vector3 scale)
    {
        for (int i = 0; i < p.v.Count; i++)
        {
            V v = p.v[i];
            v.p = Vector3.Scale(v.p + offset, scale);
            v.n = new Vector3(v.n.x / scale.x, v.n.y / scale.y, v.n.z / scale.z).normalized;
            p.v[i] = v;
        }
    }

    public class Solid
    {
        public List<Vector3> P = new List<Vector3>(), N = new List<Vector3>();
        public List<Vector2> UV = new List<Vector2>();
        public List<int>[] subTris;
    }

    /// <summary>
    /// Makes the panel solid: the carved face, a back face 'thickness' behind it (-z) and closed edges all round
    /// (including every cut). carvedBack: the back shows the carving too (else a plain colour from the carving).
    /// </summary>
    public static Solid Solidify(Panel p, float thickness, bool carvedBack)
    {
        var s = new Solid { subTris = new List<int>[p.subCount] };
        for (int i = 0; i < p.subCount; i++) s.subTris[i] = new List<int>();
        int n = p.v.Count;
        if (n == 0) return s;

        // open edges, welded by position (UV seams aren't edges)
        Vector3 size = Vector3.zero, mn = p.v[0].p, mx = p.v[0].p;
        foreach (var v in p.v) { mn = Vector3.Min(mn, v.p); mx = Vector3.Max(mx, v.p); }
        size = mx - mn;
        float q = Mathf.Max(size.x, size.y, size.z) / 20000f + 1e-6f;
        var key = new int[n];
        var ids = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < n; i++)
        {
            Vector3 c = p.v[i].p / q;
            var k = new Vector3Int(Mathf.RoundToInt(c.x), Mathf.RoundToInt(c.y), Mathf.RoundToInt(c.z));
            if (!ids.TryGetValue(k, out int id)) { id = ids.Count; ids[k] = id; }
            key[i] = id;
        }
        long EKey(int a, int b) { int x = Mathf.Min(key[a], key[b]), y = Mathf.Max(key[a], key[b]); return ((long)x << 32) | (uint)y; }
        var use = new Dictionary<long, int>();
        for (int i = 0; i < p.tris.Count; i += 3)
            for (int e = 0; e < 3; e++)
            {
                int a = p.tris[i + e], b = p.tris[i + (e + 1) % 3];
                if (key[a] == key[b]) continue;
                long k = EKey(a, b);
                use[k] = use.TryGetValue(k, out int c) ? c + 1 : 1;
            }

        Vector2 plain = Vector2.zero;
        foreach (var v in p.v) plain += v.uv;
        plain /= n;
        Vector3 back = new Vector3(0f, 0f, -thickness);

        foreach (var v in p.v) { s.P.Add(v.p); s.N.Add(v.n); s.UV.Add(v.uv); }
        foreach (var v in p.v) { s.P.Add(v.p + back); s.N.Add(new Vector3(v.n.x, v.n.y, -v.n.z).normalized); s.UV.Add(carvedBack ? v.uv : plain); }

        for (int i = 0, ti = 0; i < p.tris.Count; i += 3, ti++)
        {
            var st = s.subTris[Mathf.Clamp(p.sub[ti], 0, p.subCount - 1)];
            int a0 = p.tris[i], a1 = p.tris[i + 1], a2 = p.tris[i + 2];
            st.Add(a0); st.Add(a1); st.Add(a2);
            st.Add(n + a0); st.Add(n + a2); st.Add(n + a1);     // back: the other way round

            Vector3 centre = (p.v[a0].p + p.v[a1].p + p.v[a2].p) / 3f;
            for (int e = 0; e < 3; e++)
            {
                int a = p.tris[i + e], b = p.tris[i + (e + 1) % 3];
                if (key[a] == key[b] || use[EKey(a, b)] != 1) continue;
                Vector3 pa = p.v[a].p, pb = p.v[b].p, qa = pa + back, qb = pb + back;
                Vector3 nrm = Vector3.Cross(pb - pa, qb - pa);
                if (nrm.sqrMagnitude < 1e-14f) continue;
                Vector3 outward = (pa + pb) * 0.5f - centre; outward.z = 0f;
                Vector2 ua = p.v[a].uv, ub = p.v[b].uv;   // the edge borrows the colour of the carving's border
                Vector3 c0 = pa, c1 = pb, c2 = qb, c3 = qa; Vector2 u0 = ua, u1 = ub, u2 = ub, u3 = ua;
                if (Vector3.Dot(nrm, outward) < 0f) { c1 = qa; c3 = pb; u1 = ua; u3 = ub; nrm = -nrm; }
                nrm.Normalize();
                int b0 = s.P.Count;
                s.P.Add(c0); s.P.Add(c1); s.P.Add(c2); s.P.Add(c3);
                for (int k = 0; k < 4; k++) s.N.Add(nrm);
                s.UV.Add(u0); s.UV.Add(u1); s.UV.Add(u2); s.UV.Add(u3);
                st.Add(b0); st.Add(b0 + 1); st.Add(b0 + 2);
                st.Add(b0); st.Add(b0 + 2); st.Add(b0 + 3);
            }
        }
        return s;
    }

    /// <summary>
    /// Writes a solid into a mesh, moving every point with 'pos' and turning normals with 'normal(flatPos, flatNormal)'.
    /// The triangles are turned round automatically if 'pos' mirrors (so faces always point outwards).
    /// </summary>
    public static Mesh ToMesh(Solid s, Func<Vector3, Vector3> pos, Func<Vector3, Vector3, Vector3> normal, Mesh into, string name)
    {
        var m = into != null ? into : new Mesh { hideFlags = HideFlags.DontSave };
        m.Clear();
        m.name = name;
        if (s.P.Count == 0) return m;

        Vector3 c = s.P[0];
        const float d = 0.01f;
        Vector3 o = pos(c), jx = pos(c + Vector3.right * d) - o, jy = pos(c + Vector3.up * d) - o, jz = pos(c + Vector3.forward * d) - o;
        bool flip = Vector3.Dot(Vector3.Cross(jx, jy), jz) < 0f;

        var P = new List<Vector3>(s.P.Count); var N = new List<Vector3>(s.P.Count);
        for (int i = 0; i < s.P.Count; i++) { P.Add(pos(s.P[i])); N.Add(normal(s.P[i], s.N[i]).normalized); }
        m.indexFormat = P.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        m.SetVertices(P);
        m.SetNormals(N);
        m.SetUVs(0, s.UV);
        m.subMeshCount = s.subTris.Length;
        for (int i = 0; i < s.subTris.Length; i++)
        {
            var t = s.subTris[i];
            if (flip)
            {
                t = new List<int>(t);
                for (int k = 0; k + 2 < t.Count; k += 3) { int x = t[k + 1]; t[k + 1] = t[k + 2]; t[k + 2] = x; }
            }
            m.SetTriangles(t, i);
        }
        m.RecalculateBounds();
        m.RecalculateTangents();
        return m;
    }
}
