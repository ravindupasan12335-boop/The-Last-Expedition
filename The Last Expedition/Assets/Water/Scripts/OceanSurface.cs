using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

/// <summary>
/// The ocean. Builds a flat grid mesh that the "TheLastExpedition/Ocean" shader bends into waves,
/// and runs the very same wave maths on the CPU so other scripts can ask
/// "how high is the water here?" (see GetWaterHeight). That is what makes things float on the waves you see.
///
/// Also: ripple rings where things hit the water, and slows down anything that sinks.
/// Keep the Ocean object un-rotated and at scale 1; move it up/down to set the sea level.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class OceanSurface : MonoBehaviour
{
    public const int MaxWaves = 12;
    public const int MaxRipples = 16;

    public enum WaveMode { Random, Manual }

    [Serializable]
    public struct Wave
    {
        [Tooltip("Which way the wave travels (x, z).")]
        public Vector2 direction;
        [Tooltip("How sharp the crest is. All waves together must stay below 1.")]
        [Range(0f, 1f)] public float steepness;
        [Tooltip("Distance from one crest to the next, in metres. Longer waves are taller and faster.")]
        [Min(0.5f)] public float wavelength;
    }

    public static OceanSurface Instance { get; private set; }

    [Header("Mesh")]
    [Tooltip("Width of the square ocean, in metres.")]
    [Min(10f)] public float size = 400f;
    [Tooltip("Grid cells per side. More = smoother waves, more triangles.")]
    [Range(16, 250)] public int resolution = 200;

    [Header("Waves")]
    [Tooltip("Multiplies the steepness of every wave. 0 = flat calm.")]
    [Range(0f, 2f)] public float waveStrength = 1f;
    [Tooltip("Speeds up or slows down the whole sea.")]
    [Range(0f, 3f)] public float timeScale = 1f;
    public float gravity = 9.81f;
    [Tooltip("Which way the waves roll, in degrees (like a compass, seen from above): " +
             "0 = forward (+Z, the blue arrow), 90 = right (+X, red arrow), 180 = back, 270 = left. " +
             "All waves turn together; the biggest wave points exactly this way. Select the Ocean to see the arrow.")]
    [Range(0f, 360f)] public float flowDirection = 73f;
    [Tooltip("Random = many waves made from a seed (no visible pattern). Manual = use the Waves list below.")]
    public WaveMode waveMode = WaveMode.Random;

    [Header("Random Waves")]
    [Tooltip("Change this number to get a different random sea.")]
    public int randomSeed = 1234;
    [Tooltip("How many waves are mixed together. More = less pattern.")]
    [Range(2, MaxWaves)] public int randomWaveCount = 10;
    [Tooltip("Longest (biggest) wave, crest to crest, in metres.")]
    [Min(1f)] public float longestWavelength = 40f;
    [Tooltip("Shortest (smallest) wave, crest to crest, in metres.")]
    [Min(0.5f)] public float shortestWavelength = 3f;
    [Tooltip("How sharp / rough the sea is overall.")]
    [Range(0f, 0.95f)] public float choppiness = 0.75f;
    [Tooltip("How far waves may turn away from the Flow Direction, in degrees. 0 = all in one line.")]
    [Range(0f, 90f)] public float directionSpread = 45f;
    [Tooltip("Makes some areas rougher and others calmer, drifting slowly. 0 = the same everywhere.")]
    [Range(0f, 0.9f)] public float patchiness = 0.5f;

    [Header("Manual Waves (Wave Mode = Manual)")]
    public Wave[] waves =
    {
        new Wave { direction = new Vector2(1f, 0.3f),  steepness = 0.18f, wavelength = 30f },
        new Wave { direction = new Vector2(0.7f, 0.9f), steepness = 0.15f, wavelength = 18f },
        new Wave { direction = new Vector2(-0.4f, 1f), steepness = 0.12f, wavelength = 11f },
        new Wave { direction = new Vector2(0.9f, -0.6f), steepness = 0.08f, wavelength = 6f },
    };

    [Header("Shore")]
    [Tooltip("Waves calm down in shallow water, and the water runs up the beach and slides back. " +
             "Needs a shore map: it is made automatically from the ground under the ocean (press Rebake Shore after editing the terrain).")]
    public bool shoreEffects = true;
    [Tooltip("Waves start getting smaller when the water is shallower than this (m).")]
    [Min(0.1f)] public float calmDepth = 4f;
    [Tooltip("How big the waves still are right at the waterline (0 = flat, 1 = full size).")]
    [Range(0f, 1f)] public float waveSizeAtShore = 0.15f;
    [Tooltip("How far the water level rises and falls at the shore (m). Bigger = runs further up the beach.")]
    [Range(0f, 2f)] public float swashHeight = 0.35f;
    [Tooltip("Seconds for one run-up + backwash.")]
    [Min(1f)] public float swashPeriod = 7f;
    [Tooltip("How far out (water depth in m) the run-up and backwash reach.")]
    [Min(0.1f)] public float swashZone = 3f;
    [Tooltip("Foam stripes that ride up the beach and slide back.")]
    [Range(0f, 2f)] public float backwashFoam = 1f;
    [Tooltip("Detail of the shore map. Higher = more exact shoreline, slower to bake.")]
    [Range(32, 512)] public int shoreMapResolution = 256;

    [Header("Interaction")]
    [Tooltip("How fast something must be falling (m/s) to make a ripple when it hits the water.")]
    public float minImpactSpeed = 1.2f;
    [Tooltip("How much the water slows down sinking objects that have no Buoyancy script.")]
    public float sinkingDrag = 3f;

    [Header("Under Water")]
    [Tooltip("How deep the ocean goes below sea level (the bottom of the visible block of water).")]
    [FormerlySerializedAs("triggerDepth")]
    [Min(1f)] public float depth = 60f;
    [SerializeField, HideInInspector] float seabedDepthApplied = -1f;   // the Depth the Seabed child was last moved for
    [Tooltip("Water colour near the surface when you look through the water (under water or from the side).")]
    public Color underwaterColor = new Color(0.07f, 0.34f, 0.42f);
    [Tooltip("Water colour deep down.")]
    public Color underwaterDeepColor = new Color(0.01f, 0.07f, 0.13f);
    [Tooltip("How deep (m) until the water looks fully deep-coloured.")]
    [Min(0.1f)] public float deepColorAt = 25f;
    [Tooltip("How far you can see under water, in metres.")]
    [Min(0.1f)] public float underwaterVisibility = 30f;
    [Tooltip("Material for the body of water (shader TheLastExpedition/WaterVolume). Filled in automatically.")]
    public Material volumeMaterial;

    static readonly int WavesId = Shader.PropertyToID("_OceanWaveData");
    static readonly int WaveExtraId = Shader.PropertyToID("_OceanWaveExtra");
    static readonly int PatchinessId = Shader.PropertyToID("_OceanPatchiness");
    static readonly int ShoreMapId = Shader.PropertyToID("_OceanShoreMap");
    static readonly int ShoreRectId = Shader.PropertyToID("_OceanShoreRect");
    static readonly int ShoreParamsId = Shader.PropertyToID("_OceanShoreParams");
    static readonly int ShoreParams2Id = Shader.PropertyToID("_OceanShoreParams2");
    static readonly int WaveCountId = Shader.PropertyToID("_OceanWaveCount");
    static readonly int FoamTexId = Shader.PropertyToID("_OceanFoamTex");
    static readonly int TotalSteepnessId = Shader.PropertyToID("_OceanTotalSteepness");

    float totalSteepnessPacked;
    static readonly int TimeId = Shader.PropertyToID("_OceanTime");
    static readonly int GravityId = Shader.PropertyToID("_OceanGravity");
    static readonly int HeightScaleId = Shader.PropertyToID("_OceanWaveHeightScale");
    static readonly int RipplesId = Shader.PropertyToID("_OceanRipples");
    static readonly int CamUnderwaterId = Shader.PropertyToID("_OceanCamUnderwater");

    MaterialPropertyBlock block;

    // Waves after strength + safety clamp, packed for the GPU: (dirX, dirZ, steepness, wavelength)
    readonly Vector4[] packedWaves = new Vector4[MaxWaves];
    readonly Vector4[] packedExtra = new Vector4[MaxWaves]; // x = phase, yz = patch noise offset
    int waveCount;
    float maxWaveHeight;
    float activePatchiness;

    // Shore map: water depth below sea level (m) on a grid over the ocean. Negative = land.
    float[] shoreDepths;
    int shoreResX, shoreResZ, bakedMapResolution;
    Vector2 shoreOrigin;
    float shoreSizeX, shoreSizeZ;
    float shoreSeaLevel;
    Texture2D shoreTexture;
    bool shoreDirty = true;
    readonly RaycastHit[] rayHits = new RaycastHit[32];

    readonly Vector4[] ripples = new Vector4[MaxRipples];
    int nextRipple;

    readonly Dictionary<Collider, bool> touchingWater = new Dictionary<Collider, bool>();

    Mesh mesh;
    BoxCollider waterTrigger;
    float oceanTime;
    bool meshDirty = true;

    /// <summary>The wave clock. Ripples and waves use this, not Time.time.</summary>
    public float OceanTime => oceanTime;

    /// <summary>The flat sea level (the Ocean object's height).</summary>
    public float SeaLevel => transform.position.y;

    // The ocean honours its Transform scale: "size" is stretched by scale X / Z, "depth" by scale Y.
    Vector3 AbsScale { get { Vector3 s = transform.lossyScale; return new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)); } }
    /// <summary>Width of the ocean in metres (size x Transform scale X).</summary>
    public float WorldSizeX => size * Mathf.Max(0.001f, AbsScale.x);
    /// <summary>Length of the ocean in metres (size x Transform scale Z).</summary>
    public float WorldSizeZ => size * Mathf.Max(0.001f, AbsScale.z);
    /// <summary>How deep the body of water goes, in metres (depth x Transform scale Y).</summary>
    public float WorldDepth => depth * Mathf.Max(0.001f, AbsScale.y);
    Vector3 builtScale;
    int gridNX, gridNZ;   // squares across the built mesh (for GetDrawnWaterHeight)

    // ------------------------------------------------------------------ Unity

    void OnEnable()
    {
        Instance = this;
        gameObject.layer = 2; // "Ignore Raycast": keeps the water trigger out of the player's raycasts
        meshDirty = true;
        shoreDirty = true; // baked on the first Update, once every collider in the scene is ready
        PackWaves();
        BuildMeshIfNeeded();
        SetupTrigger();
        PushToShader();
        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
#if UNITY_EDITOR
        WaterVolumeUtil.EditorAssignLater(this, () => volumeMaterial, m => { volumeMaterial = m; AssignMaterials(); });
#endif
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        if (Instance == this) Instance = null;
        Shader.SetGlobalFloat(WaveCountId, 0);
        Shader.SetGlobalFloat(CamUnderwaterId, 0);
    }

    // Each camera (game and scene view) gets told whether it is under the waves right now.
    void OnBeginCamera(ScriptableRenderContext context, Camera cam)
    {
        Vector3 p = cam.transform.position;
        Shader.SetGlobalFloat(CamUnderwaterId, IsUnderwater(p) && ContainsXZ(p) && p.y > SeaLevel - WorldDepth ? 1f : 0f);
    }

    void OnDestroy()
    {
        DestroySafe(mesh);
        DestroySafe(shoreTexture);
    }

    static void DestroySafe(UnityEngine.Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    void OnValidate()
    {
        meshDirty = true;
        PackWaves();
        PushToShader();
    }

    void Update()
    {
        if (Application.isPlaying)
            oceanTime += Time.deltaTime * timeScale;

        PackWaves();
        if (meshDirty) SetupTrigger(); // only when settings changed (BuildMeshIfNeeded clears the flag)
        BuildMeshIfNeeded();
        if (shoreEffects && (shoreDirty || ShoreMapOutOfDate())) BakeShore();
        PushToShader();
    }

    // ------------------------------------------------------------------ Public API

    /// <summary>Height of the water surface (world Y) at this world position, waves included.</summary>
    public float GetWaterHeight(Vector3 worldPosition) => GetWaterHeight(worldPosition, 4);

    /// <summary>
    /// GetWaterHeight with fewer search steps (each step is one wave evaluation): 1-2 is plenty where the waves are small,
    /// e.g. along the shore (ShorelineFoam calls this thousands of times a frame).
    /// </summary>
    public float GetWaterHeight(Vector3 worldPosition, int iterations)
    {
        // The waves also slide the water sideways, so find which grid point ends up at this x/z.
        Vector2 target = new Vector2(worldPosition.x, worldPosition.z);
        Vector2 p = target;
        Vector3 d = Vector3.zero;
        for (int i = 0; i < iterations; i++)
        {
            d = Displacement(p);
            p -= new Vector2(p.x + d.x, p.y + d.z) - target;
        }
        d = Displacement(p);
        return SeaLevel + d.y;
    }

    /// <summary>
    /// The water height as it is actually DRAWN here. The mesh has a point only every few metres and the GPU draws
    /// straight lines between them, so the drawn surface can sit a little above or below GetWaterHeight.
    /// Things that lie on the water (foam) use the higher of the two so the water never covers them.
    /// </summary>
    public float GetDrawnWaterHeight(Vector3 worldPosition)
    {
        if (gridNX < 1 || gridNZ < 1) return GetWaterHeight(worldPosition);
        Vector3 local = transform.InverseTransformPoint(worldPosition);
        float half = size * 0.5f, stepX = size / gridNX, stepZ = size / gridNZ;
        float fx = (local.x + half) / stepX, fz = (local.z + half) / stepZ;
        if (fx < 0f || fz < 0f || fx >= gridNX || fz >= gridNZ) return GetWaterHeight(worldPosition);
        int x = (int)fx, z = (int)fz;
        float tx = fx - x, tz = fz - z;
        float h00 = VertexHeight(x, z, half, stepX, stepZ), h10 = VertexHeight(x + 1, z, half, stepX, stepZ);
        float h01 = VertexHeight(x, z + 1, half, stepX, stepZ);
        // Each square is two triangles split from (x+1, z) to (x, z+1), the same as the mesh.
        if (tx + tz <= 1f) return h00 + (h10 - h00) * tx + (h01 - h00) * tz;
        float h11 = VertexHeight(x + 1, z + 1, half, stepX, stepZ);
        return h11 + (h01 - h11) * (1f - tx) + (h10 - h11) * (1f - tz);
    }

    float VertexHeight(int x, int z, float half, float stepX, float stepZ)
    {
        Vector3 w = transform.TransformPoint(new Vector3(-half + x * stepX, 0f, -half + z * stepZ));
        return SeaLevel + Displacement(new Vector2(w.x, w.z)).y;
    }

    /// <summary>How deep the water is here below sea level (from the shore map). Negative on land. Huge if unknown.</summary>
    public float GetSeabedDepth(Vector3 worldPosition) => ShoreDepth(new Vector2(worldPosition.x, worldPosition.z));

    /// <summary>True once the shore map has been baked (GetSeabedDepth gives real depths).</summary>
    public bool HasShoreMap => ShoreActive;

    /// <summary>Goes up by one every time the shore map is baked again (so other scripts know to refresh).</summary>
    public int ShoreBakeCount { get; private set; }

    /// <summary>
    /// Where the beach wash is in its cycle at this spot: -1 = pulled back, +1 = furthest up the beach.
    /// <paramref name="rising"/> is how fast that value is changing per second (positive = water running up the beach).
    /// Same maths as the shader, so it matches the water you see.
    /// </summary>
    public float GetSwashCycle(Vector3 worldPosition, out float rising)
    {
        float w = 2f * Mathf.PI / swashPeriod;
        float phase = oceanTime * w + ValueNoise(worldPosition.x * 0.025f, worldPosition.z * 0.025f) * 6.2832f;
        rising = (Mathf.Cos(phase) + 0.6f * Mathf.Cos(2f * phase)) / 1.15f * w * timeScale;
        return (Mathf.Sin(phase) + 0.3f * Mathf.Sin(2f * phase)) / 1.15f;
    }

    /// <summary>
    /// Scan the ground under the ocean (straight-down raycasts) to find where the water is shallow.
    /// Happens by itself when the scene starts and when the ocean moves or resizes; call it after editing the terrain.
    /// Ignores water, triggers and moving physics objects (only solid ground counts).
    /// </summary>
    /// <summary>
    /// Invisible blockers (the map border walls from the Terrain Sketch Brush, "Generated_Map_Borders") are not
    /// ground: the shore scan skips them, else the sea treats each wall as a strip of beach and draws foam along it.
    /// </summary>
    static bool IsInvisibleWall(Collider c)
    {
        if (c is TerrainCollider) return false;
        if (c.name.StartsWith("Border_Wall_")) return true;
        Transform p = c.transform.parent;
        return p != null && p.name == "Generated_Map_Borders";
    }

    [ContextMenu("Rebake Shore")]
    public void BakeShore()
    {
        shoreDirty = false;
        float sizeX = WorldSizeX, sizeZ = WorldSizeZ;
        // Square map cells; the longer side gets shoreMapResolution cells.
        float texel = Mathf.Max(sizeX, sizeZ) / Mathf.Clamp(shoreMapResolution, 8, 1024);
        int resX = Mathf.Clamp(Mathf.CeilToInt(sizeX / texel), 8, 2048);
        int resZ = Mathf.Clamp(Mathf.CeilToInt(sizeZ / texel), 8, 2048);
        Vector2 origin = new Vector2(transform.position.x - sizeX * 0.5f, transform.position.z - sizeZ * 0.5f);
        float worldDepth = WorldDepth;
        float top = SeaLevel + 500f;
        float maxDist = 500f + worldDepth + 5f;
        var depths = new float[resX * resZ];

        Physics.SyncTransforms();
        for (int z = 0; z < resZ; z++)
        for (int x = 0; x < resX; x++)
        {
            float wx = origin.x + (x + 0.5f) / resX * sizeX;
            float wz = origin.y + (z + 0.5f) / resZ * sizeZ;
            int count = Physics.RaycastNonAlloc(new Vector3(wx, top, wz), Vector3.down, rayHits, maxDist, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int h = 0; h < count; h++)
            {
                Collider c = rayHits[h].collider;
                if (c == null || c.gameObject.layer == 2) continue;                          // water / Ignore Raycast
                Rigidbody body = c.attachedRigidbody;
                if (body != null && !body.isKinematic) continue;                             // crates, the player...
                if (IsInvisibleWall(c)) continue;                                            // map border walls: not land, no foam
                if (rayHits[h].distance < best) best = rayHits[h].distance;
            }
            depths[z * resX + x] = best < float.MaxValue ? SeaLevel - (top - best) : worldDepth;
        }

        shoreDepths = depths;
        ShoreBakeCount++;
        shoreResX = resX;
        shoreResZ = resZ;
        shoreOrigin = origin;
        shoreSizeX = sizeX;
        shoreSizeZ = sizeZ;
        shoreSeaLevel = SeaLevel;
        bakedMapResolution = shoreMapResolution;

        // Second channel: the same depths blurred over ~14 m, for soft colour and foam (no hard lines).
        int radius = Mathf.Clamp(Mathf.RoundToInt(14f / texel), 1, 24);
        float[] smooth = BoxBlur(BoxBlur(depths, resX, resZ, radius), resX, resZ, radius);
        var packed = new float[resX * resZ * 2];
        for (int i = 0; i < depths.Length; i++)
        {
            packed[i * 2] = depths[i];
            packed[i * 2 + 1] = smooth[i];
        }

        if (shoreTexture == null || shoreTexture.width != resX || shoreTexture.height != resZ || shoreTexture.format != TextureFormat.RGFloat)
        {
            DestroySafe(shoreTexture);
            shoreTexture = new Texture2D(resX, resZ, TextureFormat.RGFloat, false, true)
            {
                name = "Ocean Shore Map",
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }
        shoreTexture.SetPixelData(packed, 0);
        shoreTexture.Apply(false);
    }

    // Separable box blur (x then z), clamped at the edges.
    static float[] BoxBlur(float[] src, int resX, int resZ, int r)
    {
        var tmp = new float[src.Length];
        var dst = new float[src.Length];
        float inv = 1f / (2 * r + 1);
        for (int z = 0; z < resZ; z++)
        for (int x = 0; x < resX; x++)
        {
            float sum = 0f;
            for (int k = -r; k <= r; k++) sum += src[z * resX + Mathf.Clamp(x + k, 0, resX - 1)];
            tmp[z * resX + x] = sum * inv;
        }
        for (int z = 0; z < resZ; z++)
        for (int x = 0; x < resX; x++)
        {
            float sum = 0f;
            for (int k = -r; k <= r; k++) sum += tmp[Mathf.Clamp(z + k, 0, resZ - 1) * resX + x];
            dst[z * resX + x] = sum * inv;
        }
        return dst;
    }

    bool ShoreMapOutOfDate()
    {
        if (shoreDepths == null) return true;
        if (Application.isPlaying) return false; // ocean doesn't move during play
        float sizeX = WorldSizeX, sizeZ = WorldSizeZ;
        Vector2 origin = new Vector2(transform.position.x - sizeX * 0.5f, transform.position.z - sizeZ * 0.5f);
        return shoreMapResolution != bakedMapResolution || Mathf.Abs(shoreSizeX - sizeX) > 0.01f || Mathf.Abs(shoreSizeZ - sizeZ) > 0.01f ||
               (origin - shoreOrigin).sqrMagnitude > 0.0001f || Mathf.Abs(shoreSeaLevel - SeaLevel) > 0.001f;
    }

    /// <summary>Rebuild mesh, trigger and materials after changing settings from code.</summary>
    public void Refresh()
    {
        meshDirty = true;
        PackWaves();
        BuildMeshIfNeeded();
        SetupTrigger();
        PushToShader();
    }

    /// <summary>Is this x/z over the ocean (inside its square)? Outside it there is no ocean at all.</summary>
    public bool ContainsXZ(Vector3 worldPosition)
    {
        Vector3 local = transform.InverseTransformPoint(worldPosition);
        float half = size * 0.5f;
        return Mathf.Abs(local.x) <= half && Mathf.Abs(local.z) <= half;
    }

    /// <summary>True if this point is under the water surface.</summary>
    public bool IsUnderwater(Vector3 worldPosition) => worldPosition.y < GetWaterHeight(worldPosition);

    /// <summary>Start a ripple ring at this spot. Strength around 0.3 (small) to 1.5 (big splash).</summary>
    public void AddRipple(Vector3 worldPosition, float strength = 1f)
    {
        // Ignore a second ripple on (almost) the same spot at the same moment.
        for (int i = 0; i < MaxRipples; i++)
        {
            Vector4 r = ripples[i];
            if (r.w > 0f && oceanTime - r.z < 0.15f &&
                (new Vector2(r.x - worldPosition.x, r.y - worldPosition.z)).sqrMagnitude < 0.5f * 0.5f)
                return;
        }

        ripples[nextRipple] = new Vector4(worldPosition.x, worldPosition.z, oceanTime, Mathf.Clamp(strength, 0.1f, 2f));
        nextRipple = (nextRipple + 1) % MaxRipples;
        Shader.SetGlobalVectorArray(RipplesId, ripples);
    }

    // ------------------------------------------------------------------ Waves

    // Compass angle of a direction: 0 = +Z, 90 = +X.
    static float Heading(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

    static Vector2 Rotate(Vector2 d, float degrees)
    {
        Vector3 r = Quaternion.Euler(0f, degrees, 0f) * new Vector3(d.x, 0f, d.y);
        return new Vector2(r.x, r.z);
    }

    // The biggest wave (by height) decides the "main" direction that flowDirection points.
    int MainWaveIndex()
    {
        int best = -1;
        float bestHeight = 0f;
        if (waves == null) return -1;
        for (int i = 0; i < waves.Length; i++)
        {
            float h = waves[i].steepness * waves[i].wavelength;
            if (waves[i].direction.sqrMagnitude > 0.0001f && h > bestHeight) { bestHeight = h; best = i; }
        }
        return best;
    }

    /// <summary>The way the main waves travel right now, in world space (x, z).</summary>
    public Vector2 FlowVector => Rotate(Vector2.up, flowDirection);

    void PackWaves()
    {
        waveCount = 0;
        float totalSteepness = 0f;
        activePatchiness = patchiness;
        // Same seed = same sea every time (and the same on every computer).
        var rng = new System.Random(randomSeed);
        float Rand() => (float)rng.NextDouble();

        if (waveMode == WaveMode.Random)
        {
            int n = Mathf.Clamp(randomWaveCount, 1, MaxWaves);
            float longest = Mathf.Max(longestWavelength, shortestWavelength);
            float shortest = Mathf.Max(0.5f, Mathf.Min(longestWavelength, shortestWavelength));
            var weights = new float[n];
            float weightSum = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = n == 1 ? 0f : i / (n - 1f);
                // Long waves first, getting shorter; each a bit off the neat value so nothing lines up.
                float wavelength = Mathf.Lerp(longest, shortest, Mathf.Pow(t, 0.7f)) * Mathf.Lerp(0.85f, 1.15f, Rand());
                // Big waves stay close to the flow direction, small ones wander more.
                float angle = flowDirection + (Rand() * 2f - 1f) * directionSpread * Mathf.Lerp(0.35f, 1f, t);
                Vector2 dir = Rotate(Vector2.up, angle);
                // Long waves get a bigger share of the roughness, so the sea has real swell.
                weights[i] = Mathf.Lerp(0.6f, 1.4f, Rand()) * Mathf.Lerp(1.6f, 0.5f, t);
                weightSum += weights[i];
                packedWaves[i] = new Vector4(dir.x, dir.y, 0f, Mathf.Max(0.5f, wavelength));
                packedExtra[i] = new Vector4(Rand() * Mathf.PI * 2f, Rand() * 100f, Rand() * 100f, 0f);
            }
            for (int i = 0; i < n; i++)
            {
                packedWaves[i].z = choppiness * waveStrength * weights[i] / weightSum;
                totalSteepness += packedWaves[i].z;
            }
            waveCount = n;
        }
        else if (waves != null)
        {
            int main = MainWaveIndex();
            float turn = main >= 0 ? flowDirection - Heading(waves[main].direction) : 0f;
            for (int i = 0; i < waves.Length && waveCount < MaxWaves; i++)
            {
                Wave w = waves[i];
                float s = Mathf.Max(0f, w.steepness * waveStrength);
                if (s <= 0f || w.direction.sqrMagnitude < 0.0001f) continue;
                Vector2 dir = Rotate(w.direction.normalized, turn);
                packedWaves[waveCount] = new Vector4(dir.x, dir.y, s, Mathf.Max(0.5f, w.wavelength));
                packedExtra[waveCount] = new Vector4(Rand() * Mathf.PI * 2f, Rand() * 100f, Rand() * 100f, 0f);
                waveCount++;
                totalSteepness += s;
            }
        }

        // Too steep and the surface folds over itself. Scale everything down if needed
        // (patchiness can make a spot up to (1 + patchiness) times rougher, so leave room for that).
        float maxTotal = 0.95f / (1f + activePatchiness * 0.5f);
        if (totalSteepness > maxTotal)
        {
            float k = maxTotal / totalSteepness;
            for (int i = 0; i < waveCount; i++) packedWaves[i].z *= k;
        }

        totalSteepnessPacked = 0f;
        for (int i = 0; i < waveCount; i++) totalSteepnessPacked += packedWaves[i].z;

        maxWaveHeight = 0f;
        for (int i = 0; i < waveCount; i++)
            maxWaveHeight += packedWaves[i].z * packedWaves[i].w / (2f * Mathf.PI);
        maxWaveHeight = maxWaveHeight * (1f + activePatchiness) + (shoreEffects ? swashHeight : 0f);

        for (int i = waveCount; i < MaxWaves; i++) { packedWaves[i] = Vector4.zero; packedExtra[i] = Vector4.zero; }
    }

    // ---------- Same maths as OceanWater.shader (keep them in step!) ----------

    static float Frac(float x) => x - Mathf.Floor(x);

    static float Hash21(float px, float py)
    {
        px = Frac(px * 123.34f);
        py = Frac(py * 456.21f);
        float d = px * (px + 45.32f) + py * (py + 45.32f);
        px += d;
        py += d;
        return Frac(px * py);
    }

    static float ValueNoise(float px, float py)
    {
        float ix = Mathf.Floor(px), iy = Mathf.Floor(py);
        float fx = px - ix, fy = py - iy;
        float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
        float a = Hash21(ix, iy);
        float b = Hash21(ix + 1f, iy);
        float c = Hash21(ix, iy + 1f);
        float d = Hash21(ix + 1f, iy + 1f);
        return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
    }

    static float SmoothStep01(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    bool ShoreActive => shoreEffects && shoreDepths != null && shoreTexture != null;

    float ShoreDepth(Vector2 p)
    {
        if (!ShoreActive) return 10000f;
        float u = (p.x - shoreOrigin.x) / shoreSizeX;
        float v = (p.y - shoreOrigin.y) / shoreSizeZ;
        if (u < 0f || v < 0f || u > 1f || v > 1f) return 10000f;
        // Bilinear, like the GPU (texel centres at +0.5, clamped at the edges)
        float x = u * shoreResX - 0.5f, y = v * shoreResZ - 0.5f;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float tx = x - x0, ty = y - y0;
        int maxX = shoreResX - 1, maxZ = shoreResZ - 1;
        int xa = Mathf.Clamp(x0, 0, maxX), xb = Mathf.Clamp(x0 + 1, 0, maxX);
        int ya = Mathf.Clamp(y0, 0, maxZ), yb = Mathf.Clamp(y0 + 1, 0, maxZ);
        float d00 = shoreDepths[ya * shoreResX + xa], d10 = shoreDepths[ya * shoreResX + xb];
        float d01 = shoreDepths[yb * shoreResX + xa], d11 = shoreDepths[yb * shoreResX + xb];
        return Mathf.Lerp(Mathf.Lerp(d00, d10, tx), Mathf.Lerp(d01, d11, tx), ty);
    }

    float ShoalFactor(float seabedDepth) => Mathf.Lerp(waveSizeAtShore, 1f, SmoothStep01(0f, calmDepth, seabedDepth));

    float SwashOffset(Vector2 p, float seabedDepth)
    {
        if (!ShoreActive || swashHeight <= 0f) return 0f;
        float zone = 1f - SmoothStep01(0f, swashZone, seabedDepth);
        if (zone <= 0f) return 0f;
        float phase = oceanTime * (2f * Mathf.PI / swashPeriod) + ValueNoise(p.x * 0.025f, p.y * 0.025f) * 6.2832f;
        float cycle = (Mathf.Sin(phase) + 0.3f * Mathf.Sin(2f * phase)) / 1.15f;
        return swashHeight * zone * cycle;
    }

    Vector3 Displacement(Vector2 p)
    {
        Vector3 offset = Vector3.zero;
        float seabed = ShoreDepth(p);
        float shoal = ShoalFactor(seabed);
        for (int i = 0; i < waveCount; i++)
        {
            Vector4 w = packedWaves[i];
            Vector4 e = packedExtra[i];
            float amp = shoal;
            if (activePatchiness > 0f)
            {
                float scale = 1f / (Mathf.Max(w.w, 0.5f) * 4f);
                float n = ValueNoise(p.x * scale + e.y + oceanTime * 0.02f, p.y * scale + e.z + oceanTime * 0.02f);
                amp *= 1f + activePatchiness * (n * 2f - 1f);
            }
            float k = 2f * Mathf.PI / w.w;
            float c = Mathf.Sqrt(gravity / k);
            float f = k * (w.x * p.x + w.y * p.y - c * oceanTime) + e.x;
            float a = w.z * amp / k;
            float cos = Mathf.Cos(f);
            offset.x += w.x * a * cos;
            offset.y += a * Mathf.Sin(f);
            offset.z += w.y * a * cos;
        }
        offset.y += SwashOffset(p, seabed);
        return offset;
    }

    void PushToShader()
    {
        Shader.SetGlobalVectorArray(WavesId, packedWaves);
        Shader.SetGlobalVectorArray(WaveExtraId, packedExtra);
        Shader.SetGlobalFloat(PatchinessId, activePatchiness);
        Shader.SetGlobalFloat(WaveCountId, waveCount);

        bool shore = ShoreActive;
        Shader.SetGlobalTexture(ShoreMapId, shore ? shoreTexture : (Texture)Texture2D.blackTexture);
        Shader.SetGlobalVector(ShoreRectId, shore
            ? new Vector4(shoreOrigin.x, shoreOrigin.y, 1f / shoreSizeX, 1f / shoreSizeZ)
            : Vector4.zero);
        Shader.SetGlobalVector(ShoreParamsId, new Vector4(calmDepth, shore ? swashHeight : 0f, 2f * Mathf.PI / swashPeriod, swashZone));
        Shader.SetGlobalVector(ShoreParams2Id, new Vector4(waveSizeAtShore, backwashFoam, shore ? 1f : 0f, 0f));
        Shader.SetGlobalFloat(TotalSteepnessId, totalSteepnessPacked);
        Shader.SetGlobalTexture(FoamTexId, OceanFoamTexture.Get());
        Shader.SetGlobalFloat(TimeId, oceanTime);
        Shader.SetGlobalFloat(GravityId, gravity);
        Shader.SetGlobalFloat(HeightScaleId, Mathf.Max(0.01f, maxWaveHeight));
        Shader.SetGlobalVectorArray(RipplesId, ripples);

        // Body of water (the box under the surface)
        var r = GetComponent<MeshRenderer>();
        if (r == null) return;
        if (block == null) block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetColor(WaterVolumeUtil.ColorId, underwaterColor);
        block.SetColor(WaterVolumeUtil.DeepColorId, underwaterDeepColor);
        block.SetFloat(WaterVolumeUtil.DeepAtId, deepColorAt);
        block.SetFloat(WaterVolumeUtil.VisibilityId, underwaterVisibility);
        block.SetVector(WaterVolumeUtil.SizeId, new Vector4(size * 0.5f, depth, size * 0.5f, 0f));
        block.SetFloat(WaterVolumeUtil.UseOceanFlagId, 1f);
        r.SetPropertyBlock(block);
    }

    // ------------------------------------------------------------------ Mesh

    void BuildMeshIfNeeded()
    {
        var filter = GetComponent<MeshFilter>();
        if (!meshDirty && mesh != null && filter.sharedMesh == mesh && transform.lossyScale == builtScale) return;
        meshDirty = false;
        builtScale = transform.lossyScale;

        if (mesh == null)
        {
            mesh = new Mesh { name = "Ocean Grid", hideFlags = HideFlags.DontSave };
        }
        mesh.Clear();

        // When the Transform stretches the ocean, add more squares that way so the waves stay smooth.
        int n = Mathf.Clamp(resolution, 2, 250);
        Vector3 sc = AbsScale;
        int nx = Mathf.Max(2, Mathf.RoundToInt(n * Mathf.Max(1f, sc.x)));
        int nz = Mathf.Max(2, Mathf.RoundToInt(n * Mathf.Max(1f, sc.z)));
        const int MaxCells = 250 * 250 * 4; // keep the mesh a sensible size (~250k vertices)
        if (nx * nz > MaxCells)
        {
            float shrink = Mathf.Sqrt((float)MaxCells / (nx * nz));
            nx = Mathf.Max(2, Mathf.FloorToInt(nx * shrink));
            nz = Mathf.Max(2, Mathf.FloorToInt(nz * shrink));
        }
        gridNX = nx; gridNZ = nz;
        int vertsX = nx + 1, vertsZ = nz + 1;
        var vertices = new Vector3[vertsX * vertsZ];
        var normals = new Vector3[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        float half = size * 0.5f;
        float stepX = size / nx, stepZ = size / nz;

        for (int z = 0; z < vertsZ; z++)
        for (int x = 0; x < vertsX; x++)
        {
            int i = z * vertsX + x;
            vertices[i] = new Vector3(-half + x * stepX, 0f, -half + z * stepZ);
            normals[i] = Vector3.up;
            uvs[i] = new Vector2((float)x / nx, (float)z / nz);
        }

        int vertsPerSide = vertsX;
        var triangles = new int[nx * nz * 6];
        int t = 0;
        for (int z = 0; z < nz; z++)
        for (int x = 0; x < nx; x++)
        {
            int i = z * vertsPerSide + x;
            triangles[t++] = i;
            triangles[t++] = i + vertsPerSide;
            triangles[t++] = i + 1;
            triangles[t++] = i + 1;
            triangles[t++] = i + vertsPerSide;
            triangles[t++] = i + vertsPerSide + 1;
        }

        // Submesh 1: the block of water under the surface (drawn by the WaterVolume shader)
        var allVerts = new List<Vector3>(vertices);
        var volumeTris = new List<int>();
        WaterVolumeUtil.AppendBox(allVerts, volumeTris, half, depth, half);
        var allNormals = new List<Vector3>(normals);
        var allUvs = new List<Vector2>(uvs);
        for (int i = vertices.Length; i < allVerts.Count; i++) { allNormals.Add(Vector3.up); allUvs.Add(Vector2.zero); }

        mesh.indexFormat = allVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(allVerts);
        mesh.SetNormals(allNormals);
        mesh.SetUVs(0, allUvs);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(triangles, 0);
        mesh.SetTriangles(volumeTris, 1);

        // The shader moves vertices up/down and sideways, so make the bounds bigger or it gets culled.
        float pad = Mathf.Max(5f, maxWaveHeight * 3f);
        float reach = size + pad * 2f;
        mesh.bounds = new Bounds(new Vector3(0f, -depth * 0.5f, 0f), new Vector3(reach, depth + pad * 2f, reach));

        filter.sharedMesh = mesh;
        AssignMaterials();
    }

    void AssignMaterials()
    {
        var r = GetComponent<MeshRenderer>();
        Material surface = r.sharedMaterial;
        if (volumeMaterial == null || surface == null) return;
        var mats = r.sharedMaterials;
        if (mats.Length == 2 && mats[1] == volumeMaterial) return;
        r.sharedMaterials = new[] { surface, volumeMaterial };
    }

    // ------------------------------------------------------------------ Interaction

    void SetupTrigger()
    {
        if (waterTrigger == null)
        {
            waterTrigger = GetComponent<BoxCollider>();
            if (waterTrigger == null) waterTrigger = gameObject.AddComponent<BoxCollider>();
        }
        waterTrigger.isTrigger = true;
        float top = maxWaveHeight + 0.5f;
        waterTrigger.size = new Vector3(size, depth + top, size);
        waterTrigger.center = new Vector3(0f, (top - depth) * 0.5f, 0f);

        // A child called "Seabed" (made by Tools > Water > Create Ocean) follows the ocean's size.
        // Its height is yours: it only moves (to Depth + 0.5 m down) when the ocean's Depth itself is changed,
        // so a seabed you placed by hand keeps its Y at Play.
        Transform seabed = transform.Find("Seabed");
        if (seabed != null)
        {
            if (seabedDepthApplied < 0f) seabedDepthApplied = depth;   // first time: keep where it is now
            else if (!Mathf.Approximately(seabedDepthApplied, depth))
            {
                seabed.localPosition = new Vector3(0f, -depth - 0.5f, 0f);
                seabedDepthApplied = depth;
            }
            seabed.localScale = new Vector3(size, 1f, size);
        }
    }

    /// <summary>Almost still: let it fall asleep instead of pushing it every physics step.</summary>
    /// <summary>
    /// A living animal (kinematic body moved by its AI: snakes, alligators, frogs, fish, birds...). Its water pairs do
    /// nothing (no physics velocity: no splash, no wake, no drag) but cost a script call every physics step for every
    /// collider (2026-12-10: ~300 pairs in MAP_Udula), so water ignores them for good (Physics.IgnoreCollision).
    /// A ragdoll's bones get new colliders, so dead animals still splash.
    /// </summary>
    internal static bool IsLivingAnimal(Collider other)
    {
        Rigidbody rb = other.attachedRigidbody;
        if (rb == null || !rb.isKinematic) return false;
        return other.GetComponentInParent<CreatureRagdoll>() != null || other.GetComponentInParent<SnakeAI>() != null
            || other.GetComponentInParent<FishAI>() != null;
    }

    internal static void IgnorePair(Collider[] triggers, Collider other)
    {
        foreach (Collider t in triggers) if (t != null && t.isTrigger) Physics.IgnoreCollision(t, other, true);
    }

    Collider[] ownTriggers;

    internal static bool IsResting(Rigidbody rb) =>
        rb.linearVelocity.sqrMagnitude < 0.0225f && rb.angularVelocity.sqrMagnitude < 0.0225f;

    void OnTriggerStay(Collider other)
    {
        if (!Application.isPlaying) return;
        // A resting (sleeping) body already in the water needs nothing: skip the wave maths (hundreds of stones and sticks).
        Rigidbody sleeper = other.attachedRigidbody;
        if (sleeper != null && sleeper.IsSleeping() && touchingWater.ContainsKey(other)) return;
        if (!touchingWater.ContainsKey(other) && IsLivingAnimal(other))
        {
            if (ownTriggers == null) ownTriggers = GetComponents<Collider>();
            IgnorePair(ownTriggers, other);
            return;
        }

        Bounds b = other.bounds;
        float waterHeight = GetWaterHeight(b.center);
        bool touching = b.min.y < waterHeight;
        touchingWater.TryGetValue(other, out bool wasTouching);
        touchingWater[other] = touching;

        Rigidbody rb = other.attachedRigidbody;
        Vector3 velocity = Vector3.zero;
        if (rb != null) velocity = rb.linearVelocity;
        else if (other is CharacterController cc) velocity = cc.velocity;

        // Just hit the water: ripple, bigger for faster hits.
        if (touching && !wasTouching)
        {
            float impact = Mathf.Max(-velocity.y, velocity.magnitude * 0.5f);
            if (impact >= minImpactSpeed)
            {
                float strength = Mathf.Clamp(impact * 0.15f * Mathf.Sqrt(Mathf.Max(0.2f, b.size.x * b.size.z)), 0.3f, 1.6f);
                AddRipple(new Vector3(b.center.x, waterHeight, b.center.z), strength);
            }
        }

        // Things with no Buoyancy script still feel the water: they sink slowly instead of dropping like in air.
        // (Not on a body that has come to rest: a force every step would keep it awake, and PhysX simulating forever.)
        if (touching && rb != null && !rb.isKinematic && !IsResting(rb) && !rb.TryGetComponent<Buoyancy>(out _))
        {
            float submerged = Mathf.Clamp01((waterHeight - b.min.y) / Mathf.Max(0.05f, b.size.y));
            rb.AddForce(-rb.linearVelocity * (sinkingDrag * submerged), ForceMode.Acceleration);
            rb.AddForce(-Physics.gravity * (0.35f * submerged), ForceMode.Acceleration);
            rb.AddTorque(-rb.angularVelocity * (sinkingDrag * 0.5f * submerged), ForceMode.Acceleration);
        }
    }

    void OnTriggerExit(Collider other)
    {
        touchingWater.Remove(other);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.5f);
        Gizmos.DrawWireCube(transform.position, new Vector3(WorldSizeX, maxWaveHeight * 2f, WorldSizeZ));

        // Big arrow showing which way the waves roll
        Vector2 f = FlowVector;
        Vector3 dir = new Vector3(f.x, 0f, f.y);
        Vector3 side = new Vector3(-dir.z, 0f, dir.x);
        float len = Mathf.Max(10f, Mathf.Min(WorldSizeX, WorldSizeZ) * 0.15f);
        Vector3 start = transform.position + Vector3.up * (maxWaveHeight + 1f) - dir * len * 0.5f;
        Vector3 tip = start + dir * len;
        Gizmos.color = Color.yellow;
        for (int i = -2; i <= 2; i++)
        {
            Vector3 o = side * (i * 0.15f);
            Gizmos.DrawLine(start + o, tip + o);
        }
        Gizmos.DrawLine(tip, tip - dir * len * 0.25f + side * len * 0.15f);
        Gizmos.DrawLine(tip, tip - dir * len * 0.25f - side * len * 0.15f);
    }
}
