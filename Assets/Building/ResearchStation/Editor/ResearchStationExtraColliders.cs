// Adds box colliders to PF_ResearchStation for the parts the Blender COL mesh leaves out:
// the steel cabinets/benches inside, barrels, debris, stair handrails (outside + inside),
// the walkway end rail, front steel columns, roof ducts and the loading-dock step.
// Coordinates are the ones used in Blender/ResearchBuilding/scripts/build_station.py (Blender space, Z up);
// the Blender->Unity axis mapping and scale are read from the COL mesh bounds, so no guesswork.
// Edits the prefab in place (keeps fileIDs, so the PF_ResearchStation Variant and scene overrides stay intact).
// Menu: Tools > The Last Expedition > Research Station > Add Extra Colliders  (log: Temp/ResearchStationColliders.txt)
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class ResearchStationExtraColliders
{
    const string PrefabPath = "Assets/Building/ResearchStation/Prefabs/PF_ResearchStation.prefab";
    const string RootName = "ExtraColliders";
    const string LogPath = "Temp/ResearchStationColliders.txt";

    // Blender-space COL bounds (from build_col): x -11.23..10.6, y -6.6..5.1, z 0..9.55
    const float ColTopZ = 9.55f;

    struct D { public float x, y, sz, s1, s2, yaw; public D(float x, float y, float sz, float s1, float s2, float yaw) { this.x = x; this.y = y; this.sz = sz; this.s1 = s1; this.s2 = s2; this.yaw = yaw; } }

    // debris rubble, reproduced from random.Random(42) in build_station.py: x, y, sz, size y, size z, yaw
    static readonly D[] Debris =
    {
        new D(2.649f, -7.970f, 0.310f, 0.214f, 0.215f, 0.273f),
        new D(-1.483f, -7.964f, 0.287f, 0.231f, 0.118f, 1.711f),
        new D(-5.312f, -7.293f, 0.524f, 0.316f, 0.378f, 0.488f),
        new D(8.687f, -7.596f, 0.237f, 0.151f, 0.175f, 2.291f),
        new D(0.688f, -7.632f, 0.351f, 0.288f, 0.257f, 1.813f),
        new D(3.887f, -7.945f, 0.291f, 0.208f, 0.126f, 0.873f),
        new D(2.578f, -7.562f, 0.348f, 0.238f, 0.176f, 1.913f),
        new D(-6.248f, -7.125f, 0.265f, 0.199f, 0.211f, 2.150f),
        new D(6.514f, -7.069f, 0.292f, 0.179f, 0.153f, 2.961f),
        new D(7.151f, -7.622f, 0.462f, 0.350f, 0.354f, 0.774f),
        new D(1.166f, -7.685f, 0.434f, 0.416f, 0.243f, 1.600f),
        new D(-7.773f, -7.943f, 0.244f, 0.208f, 0.175f, 1.198f),
    };

    // Blender -> Unity mapping, filled from the COL mesh
    static float sx = -1f, sz = -1f, scale = 1f;
    static Transform parent;
    static string log;
    static int count;

    [MenuItem("Tools/The Last Expedition/Research Station/Add Extra Colliders")]
    public static void Run()
    {
        log = "";
        try { Apply(); }
        catch (System.Exception e) { log += "ERROR " + e + "\n"; }
        File.WriteAllText(LogPath, log);
        Debug.Log("[ResearchStation] " + log);
    }

    public static void Apply()
    {
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Transform col = null, model = null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "SM_ResearchStation_COL") col = t;
                if (t.name == "Model") model = t;
            }
            if (col == null || model == null) throw new System.Exception("SM_ResearchStation_COL / Model not found in prefab");
            var mesh = col.GetComponent<MeshCollider>() ? col.GetComponent<MeshCollider>().sharedMesh : null;
            if (mesh == null) throw new System.Exception("COL MeshCollider has no mesh");

            var b = mesh.bounds;
            scale = b.max.y / ColTopZ;
            sx = b.max.x > 11f * scale ? -1f : 1f;   // Blender x min is -11.23 (stair ramp), max 10.6
            sz = b.max.z > 6f * scale ? -1f : 1f;    // Blender y min is -6.6 (loading dock), max 5.1
            log += $"COL bounds {b.min} .. {b.max}; mapping x*{sx}, y->z*{sz}, scale {scale:0.###}\n";

            var old = model.Find(RootName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(RootName);
            parent = go.transform;
            parent.SetParent(col.parent, false);
            parent.localPosition = col.localPosition;
            parent.localRotation = col.localRotation;
            parent.localScale = col.localScale;
            count = 0;

            Build();

            var flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                        StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
                t.gameObject.layer = col.gameObject.layer;
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            log += $"added {count} box colliders under Model/{RootName}; prefab saved\n";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ---------------- geometry, Blender coordinates (see build_station.py) ----------------
    static void Build()
    {
        const float X = 10f, Y = 4.5f, HT = 7f, RT = HT + 0.4f, WZ = 3.6f;

        // steel cabinets / benches inside the ground floor
        foreach (var bx in new[] { -6.5f, -3.4f, 7.3f })
            Box("Cabinet", new Vector3(bx - 1.1f, -0.8f, 0.6f), new Vector3(bx + 1.1f, 0.0f, 1.52f));

        // standing barrels + one lying barrel
        foreach (var p in new[] { new Vector2(-7.4f, -6.6f), new Vector2(-6.7f, -7.1f), new Vector2(5.6f, -6.2f), new Vector2(-12.2f, -5.5f) })
            Box("Barrel", new Vector3(p.x - 0.29f, p.y - 0.29f, 0f), new Vector3(p.x + 0.29f, p.y + 0.29f, 0.88f));
        OBox("BarrelLying", new Vector3(5.65f, -7.2f, 0.29f), new Vector3(0.9f, -0.4f, 0f), Vector3.forward, 0.985f, 0.58f, 0.58f);

        // rubble
        foreach (var d in Debris)
            OBox("Debris", new Vector3(d.x, d.y, d.sz * 0.25f), new Vector3(Mathf.Cos(d.yaw), Mathf.Sin(d.yaw), 0f), Vector3.forward, d.sz, d.s2, d.s1);

        // outside stairs (x -11.2 -> -6.0, z 0 -> 3.6): a 1 m high handrail wall on both sides
        {
            float xs = -11.2f, xe = -6.0f;
            float ang = Mathf.Atan2(WZ, xe - xs), L = Mathf.Sqrt((xe - xs) * (xe - xs) + WZ * WZ);
            var along = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            var up = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang));
            var mid = new Vector3((xs + xe) / 2f, 0f, WZ / 2f) + up * 0.5f;
            foreach (var y in new[] { -5.87f, -4.85f })
                OBox("StairRail", new Vector3(mid.x, y, mid.z), along, up, L, 1.0f, 0.06f);
        }

        // inside stairs (x 1.25 -> 5.65, z 0.6 -> 3.6): rail on the open (room) side
        {
            float x0 = 1.25f, x1 = 5.65f, z0 = 0.6f, z1 = 3.6f;
            float ang = Mathf.Atan2(z1 - z0, x1 - x0), L = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
            var along = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            var up = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang));
            var mid = new Vector3((x0 + x1) / 2f, 0f, (z0 + z1) / 2f) + up * 0.5f;
            OBox("InnerStairRail", new Vector3(mid.x, 2.92f, mid.z), along, up, L, 1.0f, 0.06f);
        }

        // walkway end rail (x 10.1)
        Box("WalkwayEndRail", new Vector3(10.05f, -5.9f, WZ), new Vector3(10.15f, -Y - 0.3f, WZ + 1.05f));

        // steel columns sticking out of the front wall, and the two back corner columns
        foreach (var cx in new[] { -10f, -6f, -2f, 2f, 6f, 10f })
            Box("Column", new Vector3(cx - 0.15f, -Y - 0.28f, 0f), new Vector3(cx + 0.15f, -Y, HT));
        foreach (var cx in new[] { -10f, 10f })
            Box("Column", new Vector3(cx - 0.15f, Y, 0f), new Vector3(cx + 0.15f, Y + 0.28f, HT));

        // roof ducts
        foreach (var dx in new[] { 7.2f, 8.4f })
        {
            Box("Duct", new Vector3(dx - 0.22f, -0.45f, RT), new Vector3(dx + 0.22f, 0f, RT + 1f));
            Box("Duct", new Vector3(dx - 0.22f, -5.6f, RT + 0.55f), new Vector3(dx + 0.22f, -0.45f, RT + 1f));
            Box("Duct", new Vector3(dx - 0.22f, -5.6f, HT - 0.3f), new Vector3(dx + 0.22f, -5.15f, RT + 0.55f));
        }

        // loading-dock side step
        Box("DockStep", new Vector3(-3.3f, -6.0f, 0f), new Vector3(-2.6f, -Y, 0.3f));
    }

    // ---------------- helpers ----------------
    static Vector3 P(Vector3 b) => new Vector3(sx * b.x, b.z, sz * b.y) * scale;
    static Vector3 Dir(Vector3 b) => new Vector3(sx * b.x, b.z, sz * b.y).normalized;

    static void Box(string name, Vector3 min, Vector3 max)
    {
        var c = (min + max) * 0.5f;
        var s = max - min;
        Make(name, P(c), Quaternion.identity, new Vector3(s.x, s.z, s.y) * scale);
    }

    // oriented box: 'along' and 'up' are Blender-space axes; sizes along them and across (third axis)
    static void OBox(string name, Vector3 c, Vector3 along, Vector3 up, float sAlong, float sUp, float sAcross)
    {
        var a = Dir(along);
        var u = Dir(up);
        u = (u - Vector3.Dot(u, a) * a).normalized;
        var rot = Quaternion.LookRotation(Vector3.Cross(a, u), u);   // local x = a, y = u
        Make(name, P(c), rot, new Vector3(sAlong, sUp, sAcross) * scale);
    }

    static void Make(string name, Vector3 pos, Quaternion rot, Vector3 size)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = rot;
        var bc = g.AddComponent<BoxCollider>();
        bc.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        count++;
    }
}
