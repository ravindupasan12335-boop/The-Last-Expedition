using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LastExpedition.UI.Crafting.EditorTools
{
    /// <summary>
    /// Generates the journal's parchment, leather, wood and UI sprites procedurally so the
    /// crafting tab has art without depending on external texture files.
    /// </summary>
    internal static class CraftingJournalArt
    {
        internal const string ArtFolder = "Assets/UI/Crafting/Art";

        internal static void EnsureArt()
        {
            EnsureFolder(ArtFolder);

            CreateSprite("Page_Parchment", 512, 640, PaintParchment);
            CreateSprite("Cover_Leather", 512, 512, PaintLeather, new Vector4(64, 64, 64, 64));
            CreateSprite("Book_Shadow", 256, 256, PaintShadow, new Vector4(80, 80, 80, 80));
            CreateSprite("Table_Background", 1024, 576, PaintTable);
            CreateSprite("Gradient_Left", 64, 64, (px, w, h) => PaintGradient(px, w, h, darkAtLeft: true));
            CreateSprite("Gradient_Right", 64, 64, (px, w, h) => PaintGradient(px, w, h, darkAtLeft: false));
            CreateSprite("Button_Leather", 128, 64, (px, w, h) => PaintButton(px, w, h, enabled: true), new Vector4(24, 24, 24, 24));
            CreateSprite("Button_Leather_Disabled", 128, 64, (px, w, h) => PaintButton(px, w, h, enabled: false), new Vector4(24, 24, 24, 24));
            CreateSprite("Button_Circle_Leather", 96, 96, PaintCircleButton);
            CreateSprite("Frame_Icon", 144, 144, PaintIconFrame);
            CreateSprite("Divider_Diamond", 24, 24, PaintDiamond);
            CreateSprite("Page_Stitch", 12, 12, PaintStitchDot);

            AssetDatabase.SaveAssets();
        }

        internal static Sprite Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtFolder}/{name}.png");
        }

        internal static Sprite CreateSpriteAsset(string name, int width, int height, Action<Color[], int, int> painter)
        {
            return CreateSprite(name, width, height, painter);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            var leaf = Path.GetFileName(folder);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static Sprite CreateSprite(string name, int width, int height, Action<Color[], int, int> painter, Vector4 border = default)
        {
            string path = $"{ArtFolder}/{name}.png";
            var pixels = new Color[width * height];
            painter(pixels, width, height);

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.spritePixelsPerUnit = 100f;
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteBorder = border;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // ---------------------------------------------------------------- parchment

        private static void PaintParchment(Color[] px, int w, int h)
        {
            var random = new System.Random(31);
            var stains = new Vector3[9];
            for (int i = 0; i < stains.Length; i++)
            {
                stains[i] = new Vector3(
                    (float)random.NextDouble() * w,
                    (float)random.NextDouble() * h,
                    40f + (float)random.NextDouble() * 110f);
            }

            Color light = new Color(0.925f, 0.855f, 0.717f);
            Color dark = new Color(0.807f, 0.706f, 0.545f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w;
                    float v = y / (float)h;

                    float broad = Fractal(x * 0.008f, y * 0.008f, 11, 4);
                    float grain = Fractal(x * 0.11f, y * 0.045f, 23, 3);
                    float fiber = ValueNoise(x * 0.55f, y * 0.03f, 7);

                    float tone = 0.55f * broad + 0.28f * grain + 0.17f * fiber;
                    Color c = Color.Lerp(dark, light, Mathf.Clamp01(0.25f + tone * 0.9f));

                    // Faint tea stains.
                    for (int i = 0; i < stains.Length; i++)
                    {
                        float dist = Vector2.Distance(new Vector2(x, y), new Vector2(stains[i].x, stains[i].y));
                        float stain = Mathf.Clamp01(1f - dist / stains[i].z);
                        c = Color.Lerp(c, new Color(0.72f, 0.59f, 0.39f), stain * stain * 0.16f);
                    }

                    // Darkened, slightly frayed edges.
                    float edge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                    float edgeT = Mathf.Clamp01(edge / 58f);
                    float edgeShade = Mathf.Lerp(0.68f, 1f, edgeT * edgeT);
                    c *= edgeShade;
                    c = Color.Lerp(c, new Color(0.63f, 0.49f, 0.32f), (1f - edgeT) * 0.16f);

                    // Corner ageing.
                    float corner = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    c *= Mathf.Lerp(0.86f, 1f, Mathf.Clamp01(corner / 0.12f));

                    c.a = 1f;
                    px[y * w + x] = c;
                }
            }

            // Fine paper fibers.
            for (int i = 0; i < 900; i++)
            {
                int x = random.Next(4, w - 4);
                int y = random.Next(4, h - 4);
                int len = random.Next(2, 9);
                bool lightFiber = random.NextDouble() > 0.5;
                Color fiberColor = lightFiber
                    ? new Color(0.98f, 0.94f, 0.84f, 0.22f)
                    : new Color(0.55f, 0.44f, 0.30f, 0.14f);
                for (int k = 0; k < len; k++)
                {
                    int fx = Mathf.Clamp(x + k, 0, w - 1);
                    px[y * w + fx] = Color.Lerp(px[y * w + fx], fiberColor, fiberColor.a);
                }
            }
        }

        // ---------------------------------------------------------------- leather

        private static void PaintLeather(Color[] px, int w, int h)
        {
            var random = new System.Random(77);
            Color baseColor = new Color(0.255f, 0.145f, 0.075f);
            Color highlight = new Color(0.36f, 0.22f, 0.12f);
            Color shadow = new Color(0.15f, 0.08f, 0.04f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float grain = Fractal(x * 0.09f, y * 0.09f, 5, 4);
                    float broad = Fractal(x * 0.012f, y * 0.02f, 19, 3);
                    float tone = grain * 0.65f + broad * 0.35f;

                    Color c = Color.Lerp(shadow, highlight, Mathf.Clamp01(tone * 1.15f - 0.05f));
                    c = Color.Lerp(baseColor, c, 0.65f);

                    float edge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                    float edgeT = Mathf.Clamp01(edge / 36f);
                    c *= Mathf.Lerp(0.62f, 1f, edgeT);

                    float d = RoundedBox(new Vector2(x - w * 0.5f, y - h * 0.5f), new Vector2(w * 0.5f - 2f, h * 0.5f - 2f), 44f);
                    float alpha = Mathf.Clamp01(0.5f - d);

                    c.a = alpha;
                    px[y * w + x] = c;
                }
            }

            // Scuffs and creases.
            for (int i = 0; i < 26; i++)
            {
                float x = (float)random.NextDouble() * w;
                float y = (float)random.NextDouble() * h;
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float length = 18f + (float)random.NextDouble() * 90f;
                var a = new Vector2(x, y);
                var b = a + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * length;
                Color scuff = random.NextDouble() > 0.45
                    ? new Color(0.46f, 0.30f, 0.17f, 0.18f)
                    : new Color(0.09f, 0.05f, 0.025f, 0.25f);
                DrawCapsule(px, w, h, a, b, 0.7f + (float)random.NextDouble() * 1.3f, scuff);
            }

            // Re-apply the rounded-corner mask so scuffs never leak outside the cover.
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = RoundedBox(new Vector2(x - w * 0.5f, y - h * 0.5f), new Vector2(w * 0.5f - 2f, h * 0.5f - 2f), 44f);
                    var c = px[y * w + x];
                    c.a *= Mathf.Clamp01(0.5f - d);
                    px[y * w + x] = c;
                }
            }
        }

        // ---------------------------------------------------------------- shadow

        private static void PaintShadow(Color[] px, int w, int h)
        {
            var half = new Vector2(w * 0.5f - 30f, h * 0.5f - 30f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x - w * 0.5f, y - h * 0.5f);
                    float d = RoundedBox(p, half, 34f);
                    float alpha = d <= 0f
                        ? 0.55f
                        : Mathf.Lerp(0.55f, 0f, Mathf.Clamp01(d / 54f));
                    alpha = Mathf.Pow(alpha, 1.35f);
                    px[y * w + x] = new Color(0f, 0f, 0f, alpha);
                }
            }
        }

        // ---------------------------------------------------------------- table

        private static void PaintTable(Color[] px, int w, int h)
        {
            var random = new System.Random(912);
            Color dark = new Color(0.115f, 0.071f, 0.047f);
            Color mid = new Color(0.235f, 0.150f, 0.097f);
            Color warm = new Color(0.315f, 0.205f, 0.128f);

            for (int y = 0; y < h; y++)
            {
                float plank = (y / 96f);
                int plankIndex = Mathf.FloorToInt(plank);
                float plankLocal = plank - plankIndex;
                float plankShade = 0.82f + Hash(plankIndex, 3, 44) * 0.3f;

                for (int x = 0; x < w; x++)
                {
                    float grain = Mathf.Sin((x * 0.018f) + ValueNoise(x * 0.006f, y * 0.03f, 3) * 6f);
                    grain = grain * 0.5f + 0.5f;
                    float fine = Fractal(x * 0.07f, y * 0.7f, 9, 3);
                    float tone = grain * 0.45f + fine * 0.35f + 0.2f * plankShade;

                    Color c = Color.Lerp(dark, warm, Mathf.Clamp01(tone));
                    c = Color.Lerp(c, mid, 0.35f);

                    // Plank seam.
                    float seam = Mathf.Min(plankLocal, 1f - plankLocal);
                    if (seam < 0.025f) c *= 0.45f;

                    // Candle-lit falloff and vignette.
                    float u = x / (float)w;
                    float v = y / (float)h;
                    float lightDist = Vector2.Distance(new Vector2(u, v), new Vector2(0.26f, 0.22f));
                    float light = Mathf.Clamp01(1f - lightDist * 0.9f);
                    c *= Mathf.Lerp(0.45f, 1.18f, light);

                    float vignette = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 1.35f);
                    c *= Mathf.Lerp(0.35f, 1f, vignette);

                    c.a = 1f;
                    px[y * w + x] = c;
                }
            }

            // Scratches.
            for (int i = 0; i < 90; i++)
            {
                float x = (float)random.NextDouble() * w;
                float y = (float)random.NextDouble() * h;
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float length = 8f + (float)random.NextDouble() * 70f;
                Color scratch = random.NextDouble() > 0.5
                    ? new Color(0.5f, 0.35f, 0.21f, 0.12f)
                    : new Color(0.03f, 0.02f, 0.01f, 0.25f);
                DrawCapsule(px, w, h, new Vector2(x, y),
                    new Vector2(x, y) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * length,
                    0.5f, scratch);
            }
        }

        // ---------------------------------------------------------------- ui pieces

        private static void PaintGradient(Color[] px, int w, int h, bool darkAtLeft)
        {
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float t = x / (float)(w - 1);
                    if (!darkAtLeft) t = 1f - t;
                    float a = Mathf.Pow(1f - t, 1.6f) * 0.45f;
                    px[y * w + x] = new Color(0.06f, 0.035f, 0.02f, a);
                }
            }
        }

        private static void PaintButton(Color[] px, int w, int h, bool enabled)
        {
            Color fill = enabled ? new Color(0.235f, 0.135f, 0.065f) : new Color(0.20f, 0.17f, 0.14f);
            Color border = enabled ? new Color(0.72f, 0.47f, 0.21f) : new Color(0.44f, 0.39f, 0.32f);
            Color topLight = enabled ? new Color(0.40f, 0.25f, 0.13f, 0.55f) : new Color(0.32f, 0.28f, 0.23f, 0.35f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x - w * 0.5f, y - h * 0.5f);
                    float d = RoundedBox(p, new Vector2(w * 0.5f - 2f, h * 0.5f - 2f), 13f);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0f) continue;

                    Color c = fill;
                    if (d > -4f) c = border;

                    // Subtle top highlight.
                    float highlight = Mathf.Clamp01(1f - Mathf.Abs(p.y - h * 0.28f) / 7f);
                    c = Color.Lerp(c, topLight, highlight * 0.35f);

                    c.a = alpha;
                    px[y * w + x] = c;
                }
            }
        }

        private static void PaintCircleButton(Color[] px, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x - w * 0.5f, y - h * 0.5f);
                    float d = p.magnitude - (w * 0.5f - 3f);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0f) continue;

                    Color c = d > -4f
                        ? new Color(0.72f, 0.47f, 0.21f)
                        : new Color(0.235f, 0.135f, 0.065f);
                    c.a = alpha;
                    px[y * w + x] = c;
                }
            }
        }

        private static void PaintIconFrame(Color[] px, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x - w * 0.5f, y - h * 0.5f);
                    float dist = p.magnitude;

                    float outer = Mathf.Abs(dist - (w * 0.5f - 4f)) - 1.6f;
                    float inner = Mathf.Abs(dist - (w * 0.5f - 13f)) - 0.7f;
                    float alpha = Mathf.Max(Mathf.Clamp01(0.5f - outer), Mathf.Clamp01(0.5f - inner) * 0.5f);

                    // Small tick marks at the four compass points.
                    float angle = Mathf.Atan2(p.y, p.x);
                    float tick = Mathf.Max(
                        Mathf.Clamp01(0.5f - (Mathf.Abs(dist - (w * 0.5f - 4f)) - 1.2f)) *
                        Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sin(angle * 4f)) * 2.5f), 0f);

                    alpha = Mathf.Max(alpha, tick * 0.9f);
                    if (alpha <= 0f) continue;

                    px[y * w + x] = new Color(0.22f, 0.15f, 0.10f, alpha * 0.8f);
                }
            }
        }

        private static void PaintDiamond(Color[] px, int w, int h)
        {
            var center = new Vector2(w * 0.5f, h * 0.5f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x, y) - center;
                    float d = Mathf.Abs(p.x) + Mathf.Abs(p.y) - w * 0.36f;
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0f) continue;
                    px[y * w + x] = new Color(0.69f, 0.44f, 0.19f, alpha);
                }
            }
        }

        private static void PaintStitchDot(Color[] px, int w, int h)
        {
            var center = new Vector2(w * 0.5f, h * 0.5f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center) - w * 0.32f;
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0f) continue;
                    px[y * w + x] = new Color(0.78f, 0.62f, 0.36f, alpha * 0.75f);
                }
            }
        }

        // ---------------------------------------------------------------- helpers

        internal static void DrawCapsule(Color[] px, int w, int h, Vector2 a, Vector2 b, float radius, Color color)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 2f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 2f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius + 2f));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = SegmentDistance(new Vector2(x, y), a, b) - radius;
                    float alpha = Mathf.Clamp01(0.5f - d) * color.a;
                    if (alpha <= 0f) continue;
                    int index = y * w + x;
                    px[index] = Color.Lerp(px[index], new Color(color.r, color.g, color.b, 1f), alpha);
                }
            }
        }

        internal static void DrawCircle(Color[] px, int w, int h, Vector2 center, float radius, Color color)
        {
            DrawCapsule(px, w, h, center, center, radius, color);
        }

        internal static void DrawRing(Color[] px, int w, int h, Vector2 center, float radius, float thickness, Color color)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - radius - thickness - 2f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(center.x + radius + thickness + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - radius - thickness - 2f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(center.y + radius + thickness + 2f));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = Mathf.Abs(Vector2.Distance(new Vector2(x, y), center) - radius) - thickness * 0.5f;
                    float alpha = Mathf.Clamp01(0.5f - d) * color.a;
                    if (alpha <= 0f) continue;
                    int index = y * w + x;
                    px[index] = Color.Lerp(px[index], new Color(color.r, color.g, color.b, 1f), alpha);
                }
            }
        }

        internal static void FillEllipse(Color[] px, int w, int h, Vector2 center, Vector2 radii, float angle, Color fill, Color outline, float outlineThickness = 3f)
        {
            float cos = Mathf.Cos(-angle);
            float sin = Mathf.Sin(-angle);
            float maxRadius = Mathf.Max(radii.x, radii.y) + outlineThickness + 3f;

            int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - maxRadius));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(center.x + maxRadius));
            int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - maxRadius));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(center.y + maxRadius));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x - center.x, y - center.y);
                    var r = new Vector2(p.x * cos - p.y * sin, p.x * sin + p.y * cos);
                    float ex = r.x / Mathf.Max(1f, radii.x);
                    float ey = r.y / Mathf.Max(1f, radii.y);
                    float signedEdge = (Mathf.Sqrt(ex * ex + ey * ey) - 1f) * Mathf.Min(radii.x, radii.y);

                    Color c;
                    if (signedEdge < -outlineThickness)
                    {
                        c = fill;
                    }
                    else
                    {
                        float bandCenter = -outlineThickness * 0.5f;
                        float a = Mathf.Clamp01(1f - Mathf.Abs(signedEdge - bandCenter) / (outlineThickness * 0.5f + 1f));
                        if (a <= 0f) continue;
                        c = new Color(outline.r, outline.g, outline.b, outline.a * a);
                    }

                    int index = y * w + x;
                    px[index] = Color.Lerp(px[index], new Color(c.r, c.g, c.b, 1f), c.a);
                }
            }
        }

        internal static void FillPolygon(Color[] px, int w, int h, Vector2[] points, Color fill, Color outline, float outlineThickness = 3f)
        {
            if (points == null || points.Length < 3) return;

            float minXf = float.MaxValue, maxXf = float.MinValue, minYf = float.MaxValue, maxYf = float.MinValue;
            foreach (var p in points)
            {
                minXf = Mathf.Min(minXf, p.x);
                maxXf = Mathf.Max(maxXf, p.x);
                minYf = Mathf.Min(minYf, p.y);
                maxYf = Mathf.Max(maxYf, p.y);
            }

            int minX = Mathf.Max(0, Mathf.FloorToInt(minXf - outlineThickness - 2f));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(maxXf + outlineThickness + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(minYf - outlineThickness - 2f));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(maxYf + outlineThickness + 2f));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x, y);
                    bool inside = PointInPolygon(p, points);
                    float edge = DistanceToPolygon(p, points);

                    Color c;
                    if (inside && edge > outlineThickness * 0.5f)
                    {
                        c = fill;
                    }
                    else
                    {
                        float a = Mathf.Clamp01(0.5f - (edge - outlineThickness * 0.5f)) * outline.a;
                        if (a <= 0f) continue;
                        c = new Color(outline.r, outline.g, outline.b, a);
                    }

                    int index = y * w + x;
                    px[index] = Color.Lerp(px[index], new Color(c.r, c.g, c.b, 1f), c.a);
                }
            }
        }

        internal static float RoundedBox(Vector2 p, Vector2 halfSize, float radius)
        {
            var q = new Vector2(Mathf.Abs(p.x) - halfSize.x + radius, Mathf.Abs(p.y) - halfSize.y + radius);
            return Mathf.Min(Mathf.Max(q.x, q.y), 0f) + new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude - radius;
        }

        internal static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        private static bool PointInPolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static float DistanceToPolygon(Vector2 p, Vector2[] poly)
        {
            float d = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                d = Mathf.Min(d, SegmentDistance(p, poly[j], poly[i]));
            }
            return d;
        }

        private static float Hash(int x, int y, int seed)
        {
            int h = x * 374761393 + y * 668265263 + seed * 144269504;
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0x7fffffff) / (float)0x7fffffff;
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float xf = x - xi;
            float yf = y - yi;
            float u = xf * xf * (3f - 2f * xf);
            float v = yf * yf * (3f - 2f * yf);

            float a = Hash(xi, yi, seed);
            float b = Hash(xi + 1, yi, seed);
            float c = Hash(xi, yi + 1, seed);
            float d = Hash(xi + 1, yi + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        private static float Fractal(float x, float y, int seed, int octaves)
        {
            float sum = 0f;
            float amplitude = 0.55f;
            float frequency = 1f;
            float total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(x * frequency, y * frequency, seed + i * 17) * amplitude;
                total += amplitude;
                amplitude *= 0.5f;
                frequency *= 2.07f;
            }
            return sum / Mathf.Max(0.0001f, total);
        }
    }
}
