// Turns the selected wire objects into live wires (LiveWire) for the open scene.
//   - each selected object that has a mesh (or, for a whole "wires" model, each child mesh) gets a LiveWire
//   - its two ends are found along the mesh's longest direction; an "End A" / "End B" child is put on each,
//     holding a spark ParticleSystem and a small flickering blue Light. Move the End objects to fine-tune.
//   - also makes Assets/Resources/PlayerVignetteSettings.asset (the shared vignette styles) if it's missing.
// Re-running on a wire rebuilds its ends (any End moved by hand goes back). The scene is marked dirty, not saved.
// Menu: Tools > The Last Expedition > Hazards > Make Selected Wires Live
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class LiveWireSetup
{
    const string Dir = "Assets/Building/Hazards";
    const string SparkTexPath = Dir + "/T_Spark.png";
    const string SparkMatPath = Dir + "/M_ElectricSpark.mat";
    const string VignettePath = "Assets/Resources/PlayerVignetteSettings.asset";
    const string EndsName = "Live Ends";

    [MenuItem("Tools/The Last Expedition/Hazards/Make Selected Wires Live")]
    static void MakeLive()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Live Wires", "Exit Play mode first.", "OK"); return; }
        var targets = new List<MeshFilter>();
        foreach (GameObject go in Selection.gameObjects)
        {
            var own = go.GetComponent<MeshFilter>();
            if (own != null && own.sharedMesh != null) { targets.Add(own); continue; }
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) targets.Add(mf);   // a whole wires model: every wire inside it
        }
        if (targets.Count == 0)
        {
            EditorUtility.DisplayDialog("Live Wires", "Select the wire objects in the Hierarchy first (a whole wires model, or single wires inside it).", "OK");
            return;
        }

        EnsureVignetteSettings();
        var mat = SparkMaterial();
        var log = new System.Text.StringBuilder();
        foreach (MeshFilter mf in targets) log.AppendLine(Setup(mf, mat));
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Live Wires]\n" + log);
        EditorUtility.DisplayDialog("Live Wires", log + "\nThey spark only after the generator is started.\nSave the scene (Ctrl+S).", "OK");
    }

    [MenuItem("Tools/The Last Expedition/Hazards/Create Vignette Settings")]
    static void CreateVignetteMenu()
    {
        var s = EnsureVignetteSettings();
        Selection.activeObject = s;
        EditorGUIUtility.PingObject(s);
    }

    static string Setup(MeshFilter mf, Material mat)
    {
        GameObject go = mf.gameObject;
        Undo.RegisterFullObjectHierarchyUndo(go, "Make wire live");
        var old = go.transform.Find(EndsName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        // the two ends: the vertices furthest apart along the mesh's longest local direction
        Vector3[] v = mf.sharedMesh.vertices;
        Bounds lb = mf.sharedMesh.bounds;
        Vector3 axis = lb.size.x >= lb.size.y && lb.size.x >= lb.size.z ? Vector3.right : lb.size.y >= lb.size.z ? Vector3.up : Vector3.forward;
        int iMin = 0, iMax = 0;
        for (int i = 1; i < v.Length; i++)
        {
            if (Vector3.Dot(v[i], axis) < Vector3.Dot(v[iMin], axis)) iMin = i;
            if (Vector3.Dot(v[i], axis) > Vector3.Dot(v[iMax], axis)) iMax = i;
        }
        Vector3 a = mf.transform.TransformPoint(v[iMin]), b = mf.transform.TransformPoint(v[iMax]);
        Vector3 worldAxis = (b - a).normalized;

        var root = new GameObject(EndsName);
        Undo.RegisterCreatedObjectUndo(root, "Make wire live");
        root.transform.SetParent(go.transform, false);
        var endA = MakeEnd(root.transform, "End A", a, -worldAxis, mat);
        var endB = MakeEnd(root.transform, "End B", b, worldAxis, mat);

        var lw = go.GetComponent<LiveWire>();
        if (lw == null) lw = Undo.AddComponent<LiveWire>(go);
        lw.ends = new[] { endA, endB };
        EditorUtility.SetDirty(lw);
        return $"{go.name}: ends at {a} and {b}";
    }

    static Transform MakeEnd(Transform parent, string name, Vector3 worldPos, Vector3 outward, Material mat)
    {
        var end = new GameObject(name).transform;
        end.SetParent(parent, false);
        end.position = worldPos;
        end.rotation = Quaternion.LookRotation(outward.sqrMagnitude > 0.001f ? outward : Vector3.up);

        // sparks
        var sparkGo = new GameObject("Sparks");
        sparkGo.transform.SetParent(end, false);
        var ps = sparkGo.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 1f;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.04f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.9f, 1f), new Color(1f, 1f, 1f));
        main.gravityModifier = 0.8f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = 300;
        var em = ps.emission;
        em.rateOverTime = 6f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 6, 16, 0, 0.35f) { probability = 0.55f } });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 55f;
        shape.radius = 0.01f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.4f, 0.7f, 1f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        var r = sparkGo.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.06f;
        r.lengthScale = 1.5f;
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // glow
        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(end, false);
        lightGo.transform.localPosition = new Vector3(0f, 0f, 0.05f);
        var lt = lightGo.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.range = 2.5f;
        lt.intensity = 1.5f;
        lt.color = new Color(0.55f, 0.8f, 1f);
        lt.shadows = LightShadows.None;
        lt.enabled = false;
        var f = lightGo.AddComponent<FlickeringLight>();
        f.stutterChance = 0.8f;
        f.steadyTime = new Vector2(0.05f, 0.4f);
        f.dimLevel = 0.1f;
        f.enabled = false;
        return end;
    }

    static Material SparkMaterial()
    {
        Directory.CreateDirectory(Dir);
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(SparkTexPath) == null)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            File.WriteAllBytes(SparkTexPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(SparkTexPath);
            var ti = (TextureImporter)AssetImporter.GetAtPath(SparkTexPath);
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.SaveAndReimport();
        }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(SparkMatPath);
        if (mat == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, SparkMatPath);
        }
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(SparkTexPath));
        mat.SetColor("_BaseColor", new Color(0.8f, 0.92f, 1f, 1f) * 2f);
        // transparent + additive
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 2f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static PlayerVignetteSettings EnsureVignetteSettings()
    {
        var s = AssetDatabase.LoadAssetAtPath<PlayerVignetteSettings>(VignettePath);
        if (s != null) return s;
        Directory.CreateDirectory(Path.GetDirectoryName(VignettePath));
        s = ScriptableObject.CreateInstance<PlayerVignetteSettings>();
        AssetDatabase.CreateAsset(s, VignettePath);
        AssetDatabase.SaveAssets();
        return s;
    }
}
