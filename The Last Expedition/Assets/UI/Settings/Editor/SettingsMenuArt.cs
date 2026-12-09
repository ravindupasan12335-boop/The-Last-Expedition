using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LastExpedition.UI.Settings.EditorTools
{
    /// <summary>
    /// Generates the neutral control sprites used by the settings panel (fields, toggles,
    /// sliders, key caps). The panel itself uses the painted stone frame from the main menu.
    /// </summary>
    internal static class SettingsMenuArt
    {
        internal const string ArtFolder = "Assets/UI/Settings/Art";

        internal static void EnsureArt()
        {
            EnsureFolder(ArtFolder);

            // Dark inset field with a one pixel border, matching the reference controls.
            CreateSprite("Settings_Field", 64, 64,
                (px, w, h) => PaintRoundedRect(px, w, h, new Color(0.149f, 0.153f, 0.153f, 1f),
                    new Color(0.239f, 0.243f, 0.243f, 1f), 5f, 1.2f),
                new Vector4(14, 14, 14, 14));

            CreateSprite("Settings_FieldHover", 64, 64,
                (px, w, h) => PaintRoundedRect(px, w, h, new Color(0.184f, 0.188f, 0.188f, 1f),
                    new Color(0.43f, 0.385f, 0.29f, 1f), 5f, 1.2f),
                new Vector4(14, 14, 14, 14));

            // White shapes below are tinted by the UI images at runtime.
            CreateSprite("Settings_ToggleTrack", 64, 32,
                (px, w, h) => PaintRoundedRect(px, w, h, Color.white, new Color(1f, 1f, 1f, 0f), 16f, 0f),
                new Vector4(16, 16, 16, 16));

            CreateSprite("Settings_ToggleKnob", 32, 32,
                (px, w, h) => PaintCircle(px, w, h, Color.white, new Color(0f, 0f, 0f, 0.28f), 1.4f));

            CreateSprite("Settings_SliderTrack", 32, 10,
                (px, w, h) => PaintRoundedRect(px, w, h, Color.white, new Color(1f, 1f, 1f, 0f), 5f, 0f),
                new Vector4(5, 5, 5, 5));

            CreateSprite("Settings_SliderFill", 32, 10,
                (px, w, h) => PaintRoundedRect(px, w, h, Color.white, new Color(1f, 1f, 1f, 0f), 5f, 0f),
                new Vector4(5, 5, 5, 5));

            CreateSprite("Settings_SliderKnob", 28, 28,
                (px, w, h) => PaintCircle(px, w, h, Color.white, new Color(0.10f, 0.09f, 0.07f, 0.55f), 1.6f));

            CreateSprite("Settings_Arrow", 24, 14, PaintArrow);
            CreateSprite("Settings_Diamond", 18, 18, PaintDiamond);

            CreateSprite("Settings_KeyCap", 72, 40,
                (px, w, h) => PaintRoundedRect(px, w, h, new Color(0.082f, 0.086f, 0.09f, 1f),
                    new Color(0.274f, 0.278f, 0.278f, 1f), 5f, 1.2f),
                new Vector4(14, 14, 14, 14));

            CreateSprite("Settings_Pill", 64, 32,
                (px, w, h) => PaintRoundedRect(px, w, h, Color.white, new Color(1f, 1f, 1f, 0f), 9f, 0f),
                new Vector4(12, 12, 12, 12));

            AssetDatabase.SaveAssets();
        }

        internal static Sprite Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtFolder}/{name}.png");
        }

        internal static Sprite LoadBuiltinRounded()
        {
            return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        }

        internal static Sprite LoadFrame()
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/MainMenu/Graphics/frame 1.png");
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
                importer.maxTextureSize = 512;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;

                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteBorder = border;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // ------------------------------------------------------------------ painters

        private static void PaintRoundedRect(Color[] px, int w, int h, Color fill, Color border, float radius, float borderWidth)
        {
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float r = Mathf.Min(radius, Mathf.Min(halfW, halfH));

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float pxc = x + 0.5f - halfW;
                    float pyc = y + 0.5f - halfH;
                    float qx = Mathf.Abs(pxc) - (halfW - r);
                    float qy = Mathf.Abs(pyc) - (halfH - r);
                    float outsideX = Mathf.Max(qx, 0f);
                    float outsideY = Mathf.Max(qy, 0f);
                    float distance = Mathf.Sqrt(outsideX * outsideX + outsideY * outsideY)
                                     + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;

                    float coverage = Mathf.Clamp01(0.5f - distance);
                    if (coverage <= 0f)
                    {
                        px[y * w + x] = new Color(0f, 0f, 0f, 0f);
                        continue;
                    }

                    Color c = borderWidth > 0f && distance > -borderWidth ? border : fill;
                    c.a *= coverage;
                    px[y * w + x] = c;
                }
            }
        }

        private static void PaintCircle(Color[] px, int w, int h, Color fill, Color border, float borderWidth)
        {
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float radius = Mathf.Min(w, h) * 0.5f - 1f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - cx;
                    float dy = y + 0.5f - cy;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    float coverage = Mathf.Clamp01(0.5f - distance);
                    if (coverage <= 0f)
                    {
                        px[y * w + x] = new Color(0f, 0f, 0f, 0f);
                        continue;
                    }

                    Color c = distance > -borderWidth ? border : fill;
                    c.a *= coverage;
                    px[y * w + x] = c;
                }
            }
        }

        private static void PaintArrow(Color[] px, int w, int h)
        {
            // Downward triangle with 4x4 supersampling for soft edges.
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < 4; sy++)
                    {
                        for (int sx = 0; sx < 4; sx++)
                        {
                            float fx = (x + (sx + 0.5f) / 4f) / w;
                            float fy = (y + (sy + 0.5f) / 4f) / h;
                            float halfWidth = 0.5f * fy;
                            if (fx >= 0.5f - halfWidth && fx <= 0.5f + halfWidth)
                                hits++;
                        }
                    }

                    float a = hits / 16f;
                    px[y * w + x] = new Color(1f, 1f, 1f, a);
                }
            }
        }

        private static void PaintDiamond(Color[] px, int w, int h)
        {
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float rx = w * 0.5f - 0.5f;
            float ry = h * 0.5f - 0.5f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float nx = Mathf.Abs(x + 0.5f - cx) / rx;
                    float ny = Mathf.Abs(y + 0.5f - cy) / ry;
                    float d = (nx + ny - 1f) * Mathf.Min(rx, ry);
                    float coverage = Mathf.Clamp01(0.5f - d);
                    px[y * w + x] = new Color(1f, 1f, 1f, coverage);
                }
            }
        }
    }
}
