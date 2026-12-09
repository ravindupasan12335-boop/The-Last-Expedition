using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What the ground is made of at a spot.</summary>
public enum SurfaceType { Sand, Dirt, Mud, Grass, Stone, Unknown }

/// <summary>
/// Finds out what kind of ground is at a raycast hit, and what colour it is:
///   Terrain   the painted terrain layers at that spot (a mix, e.g. 70% sand + 30% dirt), plus terrain grass details
///   Meshes    the material on what was hit
/// The type comes from the names of the layer / material / texture ("sand", "dirt", "rock"...), using the
/// keyword rules below (first match wins). Colours come from the real textures, so dust matches the ground.
/// </summary>
public static class GroundSurface
{
    [Serializable]
    public struct Rule
    {
        [Tooltip("Text to look for in the terrain layer, material or texture name (not case sensitive).")]
        public string keyword;
        public SurfaceType surface;
        public Rule(string keyword, SurfaceType surface) { this.keyword = keyword; this.surface = surface; }
    }

    /// <summary>Default keyword rules. Order matters: the first rule that matches wins.</summary>
    public static Rule[] DefaultRules => new[]
    {
        new Rule("mud", SurfaceType.Mud),
        new Rule("swamp", SurfaceType.Mud),
        new Rule("grass", SurfaceType.Grass),
        new Rule("moss", SurfaceType.Grass),
        new Rule("lawn", SurfaceType.Grass),
        new Rule("sand", SurfaceType.Sand),
        new Rule("beach", SurfaceType.Sand),
        new Rule("dune", SurfaceType.Sand),
        new Rule("dirt", SurfaceType.Dirt),
        new Rule("soil", SurfaceType.Dirt),
        new Rule("earth", SurfaceType.Dirt),
        new Rule("forest", SurfaceType.Dirt),
        new Rule("ground", SurfaceType.Dirt),
        new Rule("path", SurfaceType.Dirt),
        new Rule("rock", SurfaceType.Stone),
        new Rule("stone", SurfaceType.Stone),
        new Rule("marble", SurfaceType.Stone),
        new Rule("gravel", SurfaceType.Stone),
        new Rule("pebble", SurfaceType.Stone),
        new Rule("cliff", SurfaceType.Stone),
        new Rule("concrete", SurfaceType.Stone),
    };

    /// <summary>One kind of ground under the foot, and how much of the spot it covers.</summary>
    public struct Layer
    {
        public SurfaceType type;
        public Color color;   // average colour of its texture (x its tint)
        public float weight;  // 0..1
    }

    /// <summary>The ground at one spot: up to 4 layers (strongest first) and how grassy it is.</summary>
    public class Sample
    {
        public readonly Layer[] layers = new Layer[4];
        public int count;
        public float grass;   // 0..1 from terrain grass details
        public SurfaceType Main => count > 0 ? layers[0].type : SurfaceType.Unknown;
        public Color MainColor => count > 0 ? layers[0].color : Color.gray;
    }

    static readonly Dictionary<UnityEngine.Object, SurfaceType> typeCache = new Dictionary<UnityEngine.Object, SurfaceType>();
    static Rule[] cachedRulesFor;
    static float[,,] oneAlpha;

    /// <summary>Fill <paramref name="sample"/> with the ground at this hit.</summary>
    /// <param name="overrides">Exact layer → surface picks that beat the keyword rules (may be null).</param>
    public static void Read(RaycastHit hit, Rule[] rules, IList<LayerOverride> overrides, Sample sample)
    {
        sample.count = 0;
        sample.grass = 0f;
        if (rules != cachedRulesFor) { typeCache.Clear(); cachedRulesFor = rules; }

        var terrain = hit.collider != null ? hit.collider.GetComponent<Terrain>() : null;
        if (terrain != null && terrain.terrainData != null) ReadTerrain(terrain, hit.point, rules, overrides, sample);
        else ReadMaterial(hit, rules, sample);
    }

    [Serializable]
    public struct LayerOverride
    {
        public TerrainLayer layer;
        public SurfaceType surface;
    }

    static void ReadTerrain(Terrain terrain, Vector3 point, Rule[] rules, IList<LayerOverride> overrides, Sample sample)
    {
        TerrainData data = terrain.terrainData;
        Vector3 local = point - terrain.transform.position;
        float u = Mathf.Clamp01(local.x / data.size.x), v = Mathf.Clamp01(local.z / data.size.z);

        TerrainLayer[] layers = data.terrainLayers;
        if (layers != null && layers.Length > 0 && data.alphamapLayers > 0)
        {
            int ax = Mathf.Clamp(Mathf.FloorToInt(u * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);
            int ay = Mathf.Clamp(Mathf.FloorToInt(v * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);
            oneAlpha = data.GetAlphamaps(ax, ay, 1, 1);
            int n = Mathf.Min(layers.Length, oneAlpha.GetLength(2));
            for (int i = 0; i < n; i++)
            {
                float w = oneAlpha[0, 0, i];
                if (w < 0.05f || layers[i] == null) continue;
                SurfaceType type = TypeOfLayer(layers[i], rules, overrides);
                Color color = AverageOf(layers[i].diffuseTexture, layers[i].diffuseRemapMax);
                Insert(sample, new Layer { type = type, color = color, weight = w });
            }
        }
        if (sample.count == 0) Insert(sample, new Layer { type = SurfaceType.Dirt, color = new Color(0.4f, 0.32f, 0.22f), weight = 1f });

        // Terrain grass (detail layers painted as grass): how dense at this spot
        DetailPrototype[] details = data.detailPrototypes;
        if (details != null && details.Length > 0 && data.detailWidth > 0)
        {
            int dx = Mathf.Clamp(Mathf.FloorToInt(u * data.detailWidth), 0, data.detailWidth - 1);
            int dy = Mathf.Clamp(Mathf.FloorToInt(v * data.detailHeight), 0, data.detailHeight - 1);
            int total = 0;
            for (int i = 0; i < details.Length; i++)
                total += data.GetDetailLayer(dx, dy, 1, 1, i)[0, 0];
            sample.grass = Mathf.Clamp01(total / 8f);
        }
    }

    static void ReadMaterial(RaycastHit hit, Rule[] rules, Sample sample)
    {
        Renderer r = hit.collider != null ? hit.collider.GetComponent<Renderer>() : null;
        if (r == null && hit.collider != null) r = hit.collider.GetComponentInParent<Renderer>();
        Material m = r != null ? r.sharedMaterial : null;
        if (m == null)
        {
            Insert(sample, new Layer { type = SurfaceType.Stone, color = new Color(0.5f, 0.5f, 0.5f), weight = 1f });
            return;
        }

        if (!typeCache.TryGetValue(m, out SurfaceType type))
        {
            Texture tex = MainTexture(m);
            type = Classify(rules, m.name, tex != null ? tex.name : "", r.gameObject.name);
            if (type == SurfaceType.Unknown) type = SurfaceType.Stone; // walls, floors, props: hard ground
            typeCache[m] = type;
        }
        Color tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        Color color = AverageOf(MainTexture(m), tint);
        Insert(sample, new Layer { type = type, color = color, weight = 1f });
    }

    static Texture MainTexture(Material m)
    {
        if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null) return m.GetTexture("_BaseMap");
        if (m.HasProperty("_MainTex")) return m.GetTexture("_MainTex");
        return null;
    }

    static Color AverageOf(Texture tex, Color tint)
    {
        Color c = tex != null ? ParticleFX.AverageColor(tex) : Color.white;
        return new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, 1f);
    }

    static Rule[] defaultRulesCached;

    /// <summary>What a terrain layer is (sand, dirt...), by the default keyword rules.</summary>
    public static SurfaceType TypeOf(TerrainLayer layer)
    {
        if (layer == null) return SurfaceType.Unknown;
        if (defaultRulesCached == null) defaultRulesCached = DefaultRules;
        if (cachedRulesFor != defaultRulesCached) { typeCache.Clear(); cachedRulesFor = defaultRulesCached; }
        return TypeOfLayer(layer, defaultRulesCached, null);
    }

    /// <summary>Average colour of a terrain layer's texture (x its tint).</summary>
    public static Color ColorOf(TerrainLayer layer) => layer != null ? AverageOf(layer.diffuseTexture, layer.diffuseRemapMax) : Color.gray;

    static SurfaceType TypeOfLayer(TerrainLayer layer, Rule[] rules, IList<LayerOverride> overrides)
    {
        if (overrides != null)
            for (int i = 0; i < overrides.Count; i++)
                if (overrides[i].layer == layer) return overrides[i].surface;
        if (typeCache.TryGetValue(layer, out SurfaceType t)) return t;

        // Layer names are often just "NewLayer", so also look at the texture's name and folder
        string texName = layer.diffuseTexture != null ? layer.diffuseTexture.name : "";
        string folder = "";
#if UNITY_EDITOR
        if (layer.diffuseTexture != null) folder = UnityEditor.AssetDatabase.GetAssetPath(layer.diffuseTexture);
#endif
        t = Classify(rules, layer.name, texName, folder); // folder last: "Sand4/marble_rock" is rock
        if (t == SurfaceType.Unknown) t = SurfaceType.Dirt;
        typeCache[layer] = t;
        return t;
    }

    /// <summary>
    /// Checks the names in order (the first name that matches any rule decides), and for each name the rules in order.
    /// </summary>
    public static SurfaceType Classify(Rule[] rules, params string[] names)
    {
        if (rules == null) return SurfaceType.Unknown;
        foreach (var n in names)
        {
            if (string.IsNullOrEmpty(n)) continue;
            foreach (var rule in rules)
                if (!string.IsNullOrEmpty(rule.keyword) && n.IndexOf(rule.keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                    return rule.surface;
        }
        return SurfaceType.Unknown;
    }

    // Add a layer, merging with one of the same type and keeping the strongest first
    static void Insert(Sample s, Layer layer)
    {
        for (int i = 0; i < s.count; i++)
            if (s.layers[i].type == layer.type)
            {
                float w = s.layers[i].weight + layer.weight;
                s.layers[i].color = Color.Lerp(s.layers[i].color, layer.color, layer.weight / Mathf.Max(w, 0.0001f));
                s.layers[i].weight = w;
                Sort(s);
                return;
            }
        if (s.count < s.layers.Length) s.layers[s.count++] = layer;
        else if (layer.weight > s.layers[s.count - 1].weight) s.layers[s.count - 1] = layer;
        Sort(s);
    }

    static void Sort(Sample s)
    {
        for (int i = 1; i < s.count; i++)
            for (int j = i; j > 0 && s.layers[j].weight > s.layers[j - 1].weight; j--)
                (s.layers[j], s.layers[j - 1]) = (s.layers[j - 1], s.layers[j]);
    }
}
