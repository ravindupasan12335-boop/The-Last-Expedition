using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Temple > Keys > Create Key Slots For Selected Door
/// Select the round wall's carved double door (or the wall). For every key in the scene named keys_N:
///   - the key becomes an inventory item "Temple Key N" (press F to pick it up, like nuts and bolts)
///   - a temple-stone key slot is made with that key's exact shape carved into it (a mould taken from the key's own
///     model, so only that key fits), placed beside the door on the outside wall; move them wherever you like
///   - all the slots open the door once every key is in
/// Running it again updates the carvings and keys but keeps the slots where you put them.
/// </summary>
public static class TempleKeySlotSetup
{
    const string SlotDir = "Assets/Temple_Assets/KeySlots";
    const string MatDir = "Assets/Temple_Assets/Materials";
    const string StoneGuid = "5125f07b37c4b6847beef4c265302373";   // Ruins_Block_01
    static readonly Regex KeyName = new Regex(@"^keys_(\d+)$", RegexOptions.IgnoreCase);

    [MenuItem("Tools/Temple/Keys/Create Key Slots For Selected Door")]
    public static void CreateSlots()
    {
        var sel = Selection.activeGameObject;
        TempleRingDoubleDoor door = sel != null ? sel.GetComponentInParent<TempleRingDoubleDoor>() : null;
        if (door == null && sel != null) door = sel.GetComponentInChildren<TempleRingDoubleDoor>();
        if (door == null)
        {
            EditorUtility.DisplayDialog("Key slots", "Select the round wall's double door (or the wall it belongs to) first.", "OK");
            return;
        }

        var keys = new List<(int n, MeshFilter mf)>();
        for (int s = 0; s < EditorSceneManager.sceneCount; s++)
            foreach (var root in EditorSceneManager.GetSceneAt(s).GetRootGameObjects())
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var m = KeyName.Match(mf.name);
                    if (m.Success && mf.sharedMesh != null && mf.gameObject.scene == door.gameObject.scene) keys.Add((int.Parse(m.Groups[1].Value), mf));
                }
        keys = keys.OrderBy(k => k.n).ToList();
        if (keys.Count == 0)
        {
            EditorUtility.DisplayDialog("Key slots", "No keys found: the keys must be called keys_1, keys_2... in the same scene as the door.", "OK");
            return;
        }

        if (!AssetDatabase.IsValidFolder(SlotDir)) AssetDatabase.CreateFolder("Assets/Temple_Assets", "KeySlots");
        Material stone = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(StoneGuid));
        Material recess = RecessMaterial(stone);
        stone = SlotStoneMaterial(stone);
        var existing = Object.FindObjectsByType<TempleKeySlot>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                             .Where(s => s.door == door).ToList();

        // the key meshes come from a model that isn't Read/Write: read them all in one go
        var molds = new Dictionary<int, Mold>();
        string modelPath = AssetDatabase.GetAssetPath(keys[0].mf.sharedMesh);
        WithReadable(modelPath, () =>
        {
            foreach (var (n, mf) in keys)
            {
                Mesh mesh = mf.sharedMesh;
                if (!mesh.isReadable)
                {
                    string meshName = mesh.name;
                    mesh = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(mf.sharedMesh)).OfType<Mesh>().FirstOrDefault(x => x.name == meshName) ?? mesh;
                }
                if (!mesh.isReadable) { Debug.LogWarning($"TempleKeySlotSetup: can't read {mf.name}'s mesh, skipped.", mf); continue; }
                molds[n] = BuildMold(mesh, mf.transform.lossyScale, $"{SlotDir}/Key Slot {n}.asset");
            }
        });

        Undo.SetCurrentGroupName("Create Key Slots");
        int made = 0, updated = 0;
        for (int i = 0; i < keys.Count; i++)
        {
            var (n, mf) = keys[i];
            if (!molds.TryGetValue(n, out Mold mold)) continue;
            string itemName = $"Temple Key {n}";
            MakeKeyGrabbable(mf.gameObject, itemName);

            var slot = existing.FirstOrDefault(s => s.keyItemName == itemName);
            if (slot == null)
            {
                var go = new GameObject($"Key Slot {n}");
                Undo.RegisterCreatedObjectUndo(go, "Create Key Slot");
                go.transform.SetParent(door.transform.parent, false);   // with the wall
                Place(go.transform, door, i, keys.Count);
                slot = go.AddComponent<TempleKeySlot>();
                made++;
            }
            else { Undo.RecordObject(slot, "Update Key Slot"); updated++; }

            var g = slot.gameObject;
            var filter = g.GetComponent<MeshFilter>(); if (filter == null) filter = Undo.AddComponent<MeshFilter>(g);
            var rend = g.GetComponent<MeshRenderer>(); if (rend == null) rend = Undo.AddComponent<MeshRenderer>(g);
            var box = g.GetComponent<BoxCollider>(); if (box == null) box = Undo.AddComponent<BoxCollider>(g);
            filter.sharedMesh = mold.mesh;
            rend.sharedMaterials = new[] { stone, recess };
            box.center = mold.mesh.bounds.center;
            box.size = mold.mesh.bounds.size;

            slot.keyItemName = itemName;
            slot.door = door;
            slot.keyLocalPosition = mold.keyPosition;
            slot.keyLocalRotation = mold.keyRotation;
            slot.keyLocalScale = mold.keyScale;
            slot.keyMesh = mf.sharedMesh;
            var keyRend = mf.GetComponent<MeshRenderer>();
            slot.keyMaterials = keyRend != null ? keyRend.sharedMaterials : new Material[0];
            EditorUtility.SetDirty(slot);
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(door.gameObject.scene);
        Debug.Log($"TempleKeySlotSetup: {made} key slot(s) made, {updated} updated, for {keys.Count} key(s). " +
                  "Pick a key up with F, then press F on its slot. All keys in = the door opens.");
    }

    /// <summary>Just repaints every key slot in the open scenes (dark plaque, pale carving), nothing else changes.</summary>
    [MenuItem("Tools/Temple/Keys/Recolour Key Slots")]
    public static void Recolour()
    {
        Material stone = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(StoneGuid));
        Material recess = RecessMaterial(stone);
        Material plaque = SlotStoneMaterial(stone);
        int n = 0;
        foreach (var slot in Object.FindObjectsByType<TempleKeySlot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var r = slot.GetComponent<MeshRenderer>();
            if (r == null) continue;
            Undo.RecordObject(r, "Recolour Key Slots");
            r.sharedMaterials = new[] { plaque, recess };
            EditorSceneManager.MarkSceneDirty(slot.gameObject.scene);
            n++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"TempleKeySlotSetup: recoloured {n} key slot(s). Fine-tune the colours on Temple_KeySlotStone / Temple_KeyRecess in {MatDir}.");
    }

    // ------------------------------------------------------------------ keys

    static void MakeKeyGrabbable(GameObject key, string itemName)
    {
        var item = key.GetComponent<InventoryItemObject>();
        if (item == null) item = Undo.AddComponent<InventoryItemObject>(key);   // brings its Rigidbody
        Undo.RecordObject(item, "Make Key Grabbable");
        item.displayName = itemName;
        item.itemName = itemName;
        item.description = "An old temple key. It fits one of the carved slots by the round hall's door.";
        item.breakable = false;
        item.hitShakeAngle = 0f;
        WorldObject.EnsureGrabbableColliders(key);
        var body = key.GetComponent<Rigidbody>();
        if (body != null) { Undo.RecordObject(body, "Make Key Grabbable"); body.mass = 0.3f; }
        EditorUtility.SetDirty(item);
    }

    // ------------------------------------------------------------------ placing the slots

    // Beside the opening on the outside of the wall, at chest height, two each side.
    static void Place(Transform t, TempleRingDoubleDoor door, int i, int count)
    {
        var wall = door.Wall; var o = door.Opening;
        if (wall == null || o == null) return;
        int side = i % 2 == 0 ? -1 : 1;
        int step = i / 2;
        float arc = wall.ArcAt(o.angle) + side * (wall.OpeningWidth(o) * 0.5f + 0.8f + step * 0.9f);
        float a = arc / wall.MidRadius;
        Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        Vector3 local = radial * (wall.radius + wall.thickness + 0.02f) + Vector3.up * 1.4f;
        t.position = wall.transform.TransformPoint(local);
        t.rotation = wall.transform.rotation * Quaternion.LookRotation(radial, Vector3.up);
    }

    // ------------------------------------------------------------------ the carving

    class Mold { public Mesh mesh; public Vector3 keyPosition, keyScale; public Quaternion keyRotation; }

    /// <summary>
    /// A stone plaque (front face = +Z at z 0, going back to -depth) with a mould of the key pressed into its front:
    /// at every point the carving goes exactly as deep as the key's back half, so the key sits in it half sunk.
    /// </summary>
    static Mold BuildMold(Mesh key, Vector3 scale, string path)
    {
        Vector3 s = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        var verts = key.vertices;
        var tris = key.triangles;

        // the key's own axes: thinnest = through the key, longest = along the key, the other = across
        Bounds b = key.bounds;
        Vector3 size = Vector3.Scale(b.size, s);
        int thin = 0, lng = 0;
        for (int k = 1; k < 3; k++) { if (size[k] < size[thin]) thin = k; if (size[k] > size[lng]) lng = k; }
        int across = 3 - thin - lng;
        Vector3 W = Axis(across), L = Axis(lng), T = Axis(thin);
        if (Vector3.Dot(Vector3.Cross(W, L), T) < 0f) W = -W;    // never mirror the key
        Quaternion toSlot = Quaternion.Inverse(Quaternion.LookRotation(T, L));   // key axes -> slot X / Y / Z

        var P = new Vector3[verts.Length];
        Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
        for (int i = 0; i < verts.Length; i++)
        {
            P[i] = toSlot * Vector3.Scale(verts[i], s);
            mn = Vector3.Min(mn, P[i]); mx = Vector3.Max(mx, P[i]);
        }
        Vector3 centre = new Vector3((mn.x + mx.x) * 0.5f, (mn.y + mx.y) * 0.5f, (mn.z + mx.z) * 0.5f);
        for (int i = 0; i < P.Length; i++) P[i] -= centre;
        Vector3 ks = mx - mn;                       // key size: x across, y along, z thickness

        float border = ks.x * 0.3f + 0.05f;
        float bw = ks.x + 2f * border, bh = ks.y + 2f * border;
        float depth = Mathf.Max(0.06f, ks.z * 0.8f + 0.04f);
        float cell = Mathf.Max(ks.x, ks.y) / 170f;
        int nx = Mathf.CeilToInt(bw / cell) + 1, ny = Mathf.CeilToInt(bh / cell) + 1;
        float x0 = -bw * 0.5f, y0 = -bh * 0.5f, dx = bw / (nx - 1), dy = bh / (ny - 1);

        // deepest point of the key at every grid point (rasterise its triangles seen from the front)
        var deep = new float[nx * ny];
        for (int i = 0; i < deep.Length; i++) deep[i] = float.PositiveInfinity;
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            Vector3 a = P[tris[t]], c1 = P[tris[t + 1]], c2 = P[tris[t + 2]];
            float area = (c1.x - a.x) * (c2.y - a.y) - (c2.x - a.x) * (c1.y - a.y);
            if (Mathf.Abs(area) < 1e-12f) continue;
            int ix0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, c1.x, c2.x) - x0) / dx));
            int ix1 = Mathf.Min(nx - 1, Mathf.CeilToInt((Mathf.Max(a.x, c1.x, c2.x) - x0) / dx));
            int iy0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, c1.y, c2.y) - y0) / dy));
            int iy1 = Mathf.Min(ny - 1, Mathf.CeilToInt((Mathf.Max(a.y, c1.y, c2.y) - y0) / dy));
            for (int iy = iy0; iy <= iy1; iy++)
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    float px = x0 + ix * dx, py = y0 + iy * dy;
                    float w1 = ((px - a.x) * (c2.y - a.y) - (c2.x - a.x) * (py - a.y)) / area;
                    float w2 = ((c1.x - a.x) * (py - a.y) - (px - a.x) * (c1.y - a.y)) / area;
                    float w0 = 1f - w1 - w2;
                    const float e = -1e-4f;
                    if (w0 < e || w1 < e || w2 < e) continue;
                    float z = w0 * a.z + w1 * c1.z + w2 * c2.z;
                    int k = iy * nx + ix;
                    if (z < deep[k]) deep[k] = z;
                }
        }

        // ---- mesh: carved front (grid), sides and back
        const float clearance = 0.002f;
        float uv = 1f;   // texture repeats once per metre
        var V = new List<Vector3>(); var UV = new List<Vector2>();
        var faceTris = new List<int>(); var holeTris = new List<int>();
        var zAt = new float[nx * ny];
        for (int iy = 0; iy < ny; iy++)
            for (int ix = 0; ix < nx; ix++)
            {
                int k = iy * nx + ix;
                float z = float.IsPositiveInfinity(deep[k]) ? 0f : Mathf.Max(-depth + 0.01f, Mathf.Min(0f, deep[k] - clearance));
                zAt[k] = z;
                V.Add(new Vector3(x0 + ix * dx, y0 + iy * dy, z));
                UV.Add(new Vector2(x0 + ix * dx, y0 + iy * dy) * uv);
            }
        for (int iy = 0; iy < ny - 1; iy++)
            for (int ix = 0; ix < nx - 1; ix++)
            {
                int a = iy * nx + ix, b2 = a + 1, c = a + nx + 1, d = a + nx;
                bool hole = zAt[a] < -1e-4f || zAt[b2] < -1e-4f || zAt[c] < -1e-4f || zAt[d] < -1e-4f;
                var list = hole ? holeTris : faceTris;
                list.Add(a); list.Add(b2); list.Add(c);
                list.Add(a); list.Add(c); list.Add(d);
            }

        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
        {
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), n) < 0f) { var t = p1; p1 = p3; p3 = t; }
            int i = V.Count;
            foreach (var p in new[] { p0, p1, p2, p3 })
            {
                V.Add(p);
                Vector2 pl = Mathf.Abs(n.x) > 0.5f ? new Vector2(p.z, p.y) : Mathf.Abs(n.y) > 0.5f ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
                UV.Add(pl * uv);
            }
            faceTris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        float xa = x0, xb = -x0, ya = y0, yb = -y0, zb = -depth;
        Quad(new Vector3(xa, ya, zb), new Vector3(xb, ya, zb), new Vector3(xb, yb, zb), new Vector3(xa, yb, zb), Vector3.back);
        Quad(new Vector3(xa, yb, 0), new Vector3(xb, yb, 0), new Vector3(xb, yb, zb), new Vector3(xa, yb, zb), Vector3.up);
        Quad(new Vector3(xa, ya, 0), new Vector3(xb, ya, 0), new Vector3(xb, ya, zb), new Vector3(xa, ya, zb), Vector3.down);
        Quad(new Vector3(xb, ya, 0), new Vector3(xb, yb, 0), new Vector3(xb, yb, zb), new Vector3(xb, ya, zb), Vector3.right);
        Quad(new Vector3(xa, ya, 0), new Vector3(xa, yb, 0), new Vector3(xa, yb, zb), new Vector3(xa, ya, zb), Vector3.left);

        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew = mesh == null;
        if (isNew) mesh = new Mesh();
        mesh.Clear();
        mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
        mesh.indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(V);
        mesh.SetUVs(0, UV);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(faceTris, 0);
        mesh.SetTriangles(holeTris, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        if (isNew) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);

        return new Mold
        {
            mesh = mesh,
            keyRotation = toSlot,
            keyPosition = -centre,       // the key's own origin, so its mesh lands centred in the carving
            keyScale = s,
        };
    }

    static Vector3 Axis(int k) => k == 0 ? Vector3.right : k == 1 ? Vector3.up : Vector3.forward;

    // The plaque: the temple stone, but nearly black, so the pale carving stands out.
    static Material SlotStoneMaterial(Material stone)
    {
        var m = GetOrMake("Temple_KeySlotStone", stone);
        Color c = new Color(0.13f, 0.12f, 0.115f);
        m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        m.SetFloat("_Smoothness", 0.25f);
        Save(m);
        return m;
    }

    // Inside the carving: almost white (no stone texture), with a faint glow so it still reads in the dark temple.
    static Material RecessMaterial(Material stone)
    {
        var m = GetOrMake("Temple_KeyRecess", null);
        Color c = new Color(0.93f, 0.91f, 0.86f);
        m.SetTexture("_BaseMap", null);
        m.SetTexture("_MainTex", null);
        m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.15f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        m.SetColor("_EmissionColor", c * 0.18f);
        Save(m);
        return m;
    }

    static Material GetOrMake(string name, Material copyFrom)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Temple_Assets", "Materials");
        m = copyFrom != null ? new Material(copyFrom) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.name = name;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static void Save(Material m) => EditorUtility.SetDirty(m);

    // Switches Read/Write on for a model for a moment.
    static void WithReadable(string path, System.Action use)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null || importer.isReadable) { use(); return; }
        importer.isReadable = true;
        importer.SaveAndReimport();
        try { use(); }
        finally { importer.isReadable = false; importer.SaveAndReimport(); }
    }
}
