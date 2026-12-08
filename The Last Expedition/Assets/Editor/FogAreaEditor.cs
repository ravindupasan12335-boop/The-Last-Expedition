using System.IO;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

/// <summary>Fog Area: resize handles, mist builder and the Fog menus.</summary>
[CustomEditor(typeof(FogArea)), CanEditMultipleObjects]
public class FogAreaEditor : Editor
{
    const string Folder = "Assets/Environment/Fog";
    const string MistMatPath = Folder + "/Mist.mat";
    const string MistTexPath = Folder + "/Mist Puff.png";

    readonly BoxBoundsHandle box = new BoxBoundsHandle();

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawDefaultInspector();
        bool changed = EditorGUI.EndChangeCheck();

        EditorGUILayout.Space(6);
        EditorGUILayout.HelpBox("Drag the blue dots in the Scene view to resize. The inner box shows where the fog is at full strength.\n" +
                                "Fog changes show in Play mode (the weather sets the normal distance fog). Mist shows in the Scene view too.",
                                MessageType.None);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Snap To Ground"))
            foreach (Object o in targets) SnapToGround((FogArea)o);
        if (GUILayout.Button("Rebuild Mist"))
            foreach (Object o in targets) BuildMist((FogArea)o);
        EditorGUILayout.EndHorizontal();

        if (changed)
            foreach (Object o in targets) BuildMist((FogArea)o);   // keep the mist in step with the settings
    }

    void OnSceneGUI()
    {
        var a = (FogArea)target;
        using (new Handles.DrawingScope(new Color(0.6f, 0.8f, 1f), Matrix4x4.TRS(a.transform.position, a.transform.rotation, Vector3.one)))
        {
            box.center = Vector3.zero;
            box.size = a.size;
            EditorGUI.BeginChangeCheck();
            box.DrawHandle();
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(a, "Resize Fog Area");
                Undo.RecordObject(a.transform, "Resize Fog Area");
                a.transform.position = a.transform.TransformPoint(box.center);
                a.size = box.size;
                BuildMist(a);
            }
        }
    }

    // ---------------------------------------------------------------- menus

    [MenuItem("Tools/The Last Expedition/Fog/Add Fog Area", priority = 0)]
    static void AddArea()
    {
        var sv = SceneView.lastActiveSceneView;
        Vector3 pos = sv != null ? sv.pivot : Vector3.zero;
        var root = GameObject.Find("Fog Areas");
        if (root == null)
        {
            root = new GameObject("Fog Areas");
            Undo.RegisterCreatedObjectUndo(root, "Fog Area");
        }
        var go = new GameObject("Fog Area");
        Undo.RegisterCreatedObjectUndo(go, "Fog Area");
        go.transform.SetParent(root.transform, true);
        go.transform.position = pos;
        var a = go.AddComponent<FogArea>();
        SnapToGround(a);
        BuildMist(a);
        Selection.activeGameObject = go;
        Debug.Log("Fog Area added at " + go.transform.position + ". Resize it with the blue dots; settings in the Inspector.", go);
    }

    [MenuItem("Tools/The Last Expedition/Fog/Distance Fog (Weather Settings)", priority = 1)]
    static void SelectWeather()
    {
        var w = Object.FindAnyObjectByType<WeatherController>(FindObjectsInactive.Include);
        if (w == null) { EditorUtility.DisplayDialog("Distance Fog", "No WeatherController in this scene: use Window > Rendering > Lighting > Environment > Fog.", "OK"); return; }
        Selection.activeObject = w;
        EditorGUIUtility.PingObject(w);
        Debug.Log("Distance fog: each weather (Cloudy, Dark Cloudy, Rainy...) has Fog Density + Fog Day/Night Color. " +
                  "'Fog Density Multiplier' scales all of them. Turn 'Control Fog' off to use the Lighting window fog instead.", w);
    }

    // ---------------------------------------------------------------- helpers

    static void SnapToGround(FogArea a)
    {
        Vector3 p = a.transform.position;
        float ground = p.y;
        Terrain t = Terrain.activeTerrain;
        if (t != null) ground = t.SampleHeight(p) + t.transform.position.y;
        else if (Physics.Raycast(p + Vector3.up * 500f, Vector3.down, out RaycastHit hit, 2000f)) ground = hit.point.y;
        Undo.RecordObject(a.transform, "Snap Fog Area");
        // Bottom of the box a little under the ground.
        a.transform.position = new Vector3(p.x, ground - 2f + a.size.y * 0.5f, p.z);
        BuildMist(a);
    }

    /// <summary>(Re)makes the "Mist" particle child that fills the lower part of the box.</summary>
    public static void BuildMist(FogArea a)
    {
        Transform old = a.transform.Find("Mist");
        if (!a.mist)
        {
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            return;
        }

        GameObject go;
        if (old != null) go = old.gameObject;
        else
        {
            go = new GameObject("Mist");
            Undo.RegisterCreatedObjectUndo(go, "Mist");
            go.transform.SetParent(a.transform, false);
            go.AddComponent<ParticleSystem>();
        }
        float bottom = -a.size.y * 0.5f + 2f;   // the box bottom sits 2 m under the ground
        go.transform.localPosition = new Vector3(0f, bottom + a.mistHeight * 0.5f, 0f);
        go.transform.localRotation = Quaternion.identity;

        var ps = go.GetComponent<ParticleSystem>();
        bool wasPlaying = ps.isPlaying;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float areaXZ = Mathf.Max(1f, (a.size.x - a.edgeFade) * (a.size.z - a.edgeFade));
        float cloudArea = a.mistCloudSize * a.mistCloudSize;
        int count = Mathf.Clamp(Mathf.RoundToInt(areaXZ / cloudArea * 1.6f * a.mistAmount), a.mistAmount > 0 ? 4 : 0, 400);
        float life = 18f;

        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = life;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.8f, life * 1.2f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(a.mistCloudSize * 0.7f, a.mistCloudSize * 1.3f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = a.mistColor;
        main.maxParticles = Mathf.Max(count, 1);
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.playOnAwake = true;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = count / life;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(Mathf.Max(1f, a.size.x - a.edgeFade), a.mistHeight, Mathf.Max(1f, a.size.z - a.edgeFade));
        shape.position = Vector3.zero;
        shape.rotation = Vector3.zero;

        var vel = ps.velocityOverLifetime;
        vel.enabled = a.mistDrift > 0f;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = new ParticleSystem.MinMaxCurve(-a.mistDrift, a.mistDrift);
        vel.y = new ParticleSystem.MinMaxCurve(-0.02f, 0.05f);
        vel.z = new ParticleSystem.MinMaxCurve(-a.mistDrift, a.mistDrift);

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = MistMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingFudge = 10f;
        r.maxParticleSize = 3f;

        if (wasPlaying || !Application.isPlaying) ps.Play(true);
        EditorUtility.SetDirty(go);
        EditorUtility.SetDirty(a);
    }

    static Material MistMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MistMatPath);
        if (mat != null) return mat;
        Directory.CreateDirectory(Folder);
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        mat = new Material(shader) { name = "Mist" };
        mat.SetTexture("_BaseMap", PuffTexture());
        mat.SetColor("_BaseColor", Color.white);
        // Transparent, alpha blended, no depth write.
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.SetOverrideTag("RenderType", "Transparent");
        // Soft where it touches the ground, fades out when the camera walks into it.
        mat.SetFloat("_SoftParticlesEnabled", 1f);
        mat.EnableKeyword("_SOFTPARTICLES_ON");
        mat.SetFloat("_SoftParticlesNearFadeDistance", 0f);
        mat.SetFloat("_SoftParticlesFarFadeDistance", 3f);
        mat.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / 3f, 0f, 0f));
        mat.SetFloat("_CameraFadingEnabled", 1f);
        mat.EnableKeyword("_FADING_ON");
        mat.SetFloat("_CameraNearFadeDistance", 1.5f);
        mat.SetFloat("_CameraFarFadeDistance", 6f);
        mat.SetVector("_CameraFadeParams", new Vector4(1.5f, 1f / 4.5f, 0f, 0f));
        mat.enableInstancing = true;
        AssetDatabase.CreateAsset(mat, MistMatPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static Texture2D PuffTexture()
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(MistTexPath);
        if (tex != null) return tex;
        const int n = 128;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var rnd = new System.Random(7);
        float ox = (float)rnd.NextDouble() * 50f, oy = (float)rnd.NextDouble() * 50f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);
                float noise = Mathf.PerlinNoise(ox + x * 0.045f, oy + y * 0.045f) * 0.6f + Mathf.PerlinNoise(ox + x * 0.11f, oy + y * 0.11f) * 0.4f;
                float edge = Mathf.Clamp01(1f - d);
                float a = Mathf.Pow(edge, 1.6f) * Mathf.Lerp(0.55f, 1.15f, noise);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
            }
        t.Apply();
        File.WriteAllBytes(MistTexPath, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(MistTexPath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(MistTexPath);
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(MistTexPath);
    }
}
