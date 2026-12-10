using System;
using UnityEditor;
using UnityEngine;

namespace LastExpedition.UI.Crafting.EditorTools
{
    /// <summary>
    /// Draws the raw-material icons as ink-and-wash line art that matches the journal pages.
    /// </summary>
    internal static class CraftingJournalIconArt
    {
        private static readonly Color Ink = new Color(0.17f, 0.115f, 0.075f, 1f);
        private static readonly Color InkSoft = new Color(0.27f, 0.19f, 0.12f, 0.9f);
        private static readonly Color Accent = new Color(0.68f, 0.42f, 0.18f, 1f);

        private static readonly Color ClothFill = new Color(0.80f, 0.70f, 0.54f, 1f);
        private static readonly Color WoodFill = new Color(0.55f, 0.36f, 0.20f, 1f);
        private static readonly Color StoneFill = new Color(0.58f, 0.56f, 0.51f, 1f);
        private static readonly Color HerbFill = new Color(0.38f, 0.47f, 0.22f, 1f);
        private static readonly Color MetalFill = new Color(0.57f, 0.60f, 0.60f, 1f);
        private static readonly Color RopeFill = new Color(0.72f, 0.58f, 0.34f, 1f);
        private static readonly Color ResinFill = new Color(0.80f, 0.48f, 0.16f, 1f);

        internal static void EnsureIcons()
        {
            Create("Icon_Mat_Cloth", PaintCloth);
            Create("Icon_Mat_Wood", PaintWood);
            Create("Icon_Mat_Stone", PaintStone);
            Create("Icon_Mat_Herb", PaintHerb);
            Create("Icon_Mat_Metal", PaintMetal);
            Create("Icon_Mat_Cordage", PaintCordage);
            Create("Icon_Mat_Resin", PaintResin);
            AssetDatabase.SaveAssets();
        }

        internal static Sprite Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>($"{CraftingJournalArt.ArtFolder}/{name}.png");
        }

        private static void Create(string name, Action<Color[], int, int> painter)
        {
            CraftingJournalArt.CreateSpriteAsset(name, 256, 256, painter);
        }

        // ---------------------------------------------------------------- icons

        private static void PaintCloth(Color[] px, int w, int h)
        {
            var center = new Vector2(w * 0.5f, h * 0.5f);
            var half = new Vector2(76, 66);
            FillRoundedBox(px, w, h, center, half, 16f, ClothFill, Ink, 5f);

            // Folded corner.
            var fold = new[]
            {
                new Vector2(center.x + 20, center.y - half.y - 4),
                new Vector2(center.x + half.x + 4, center.y - half.y - 4),
                new Vector2(center.x + half.x + 4, center.y + 8),
            };
            CraftingJournalArt.FillPolygon(px, w, h, fold, new Color(0.70f, 0.59f, 0.43f, 1f), Ink, 4f);

            // Stitch marks.
            for (int i = -2; i <= 2; i++)
            {
                float x = center.x + i * 26f;
                CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(x, center.y + half.y - 22f),
                    new Vector2(x, center.y + half.y - 8f), 2.4f, new Color(0.34f, 0.23f, 0.14f, 0.85f));
                CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(x, center.y - half.y + 8f),
                    new Vector2(x, center.y - half.y + 22f), 2.4f, new Color(0.34f, 0.23f, 0.14f, 0.85f));
            }

            // Crease.
            CraftingJournalArt.DrawCapsule(px, w, h,
                new Vector2(center.x - half.x + 18, center.y - 10),
                new Vector2(center.x + half.x - 22, center.y - 10), 2f, new Color(0.42f, 0.31f, 0.20f, 0.5f));
        }

        private static void PaintWood(Color[] px, int w, int h)
        {
            DrawLog(px, w, h, new Vector2(64, 80), new Vector2(172, 116), 26f);
            DrawLog(px, w, h, new Vector2(84, 182), new Vector2(188, 142), 24f);

            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(80, 72), new Vector2(158, 101), 1.5f,
                new Color(0.34f, 0.21f, 0.11f, 0.6f));
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(100, 176), new Vector2(174, 146), 1.5f,
                new Color(0.34f, 0.21f, 0.11f, 0.6f));
        }

        private static void DrawLog(Color[] px, int w, int h, Vector2 a, Vector2 b, float radius)
        {
            CraftingJournalArt.DrawCapsule(px, w, h, a, b, radius + 4f, Ink);
            CraftingJournalArt.DrawCapsule(px, w, h, a, b, radius, WoodFill);

            var dir = (b - a).normalized;
            var perp = new Vector2(-dir.y, dir.x);
            CraftingJournalArt.DrawCircle(px, w, h, b, radius + 3f, Ink);
            CraftingJournalArt.DrawCircle(px, w, h, b, radius - 1f, new Color(0.64f, 0.45f, 0.26f, 1f));
            CraftingJournalArt.DrawRing(px, w, h, b, radius * 0.55f, 2.4f, new Color(0.36f, 0.22f, 0.11f, 0.85f));
            CraftingJournalArt.DrawRing(px, w, h, b, radius * 0.28f, 2f, new Color(0.36f, 0.22f, 0.11f, 0.7f));

            // Bark line.
            CraftingJournalArt.DrawCapsule(px, w, h, a + perp * radius * 0.45f, b + perp * radius * 0.45f, 1.3f,
                new Color(0.32f, 0.19f, 0.09f, 0.55f));
        }

        private static void PaintStone(Color[] px, int w, int h)
        {
            var pts = new[]
            {
                new Vector2(64, 138),
                new Vector2(84, 178),
                new Vector2(128, 196),
                new Vector2(178, 176),
                new Vector2(196, 130),
                new Vector2(172, 82),
                new Vector2(116, 68),
                new Vector2(74, 94),
            };
            CraftingJournalArt.FillPolygon(px, w, h, pts, StoneFill, Ink, 5f);

            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(112, 182), new Vector2(136, 146), 2f,
                new Color(0.31f, 0.30f, 0.27f, 0.8f));
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(136, 146), new Vector2(118, 110), 2f,
                new Color(0.31f, 0.30f, 0.27f, 0.8f));
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(150, 180), new Vector2(170, 150), 1.6f,
                new Color(0.31f, 0.30f, 0.27f, 0.6f));
            CraftingJournalArt.DrawCircle(px, w, h, new Vector2(96, 112), 3f,
                new Color(0.73f, 0.71f, 0.65f, 0.8f));
        }

        private static void PaintHerb(Color[] px, int w, int h)
        {
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(128, 42), new Vector2(128, 176), 4.5f, Ink);
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(128, 46), new Vector2(128, 172), 2.2f, HerbFill);

            DrawLeaf(px, w, h, new Vector2(94, 128), new Vector2(42, 20), 0.85f);
            DrawLeaf(px, w, h, new Vector2(162, 146), new Vector2(44, 21), -0.95f);
            DrawLeaf(px, w, h, new Vector2(128, 188), new Vector2(34, 18), 0.05f);

            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(128, 96), new Vector2(164, 108), 1.4f,
                new Color(0.19f, 0.26f, 0.10f, 0.75f));
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(128, 118), new Vector2(92, 132), 1.4f,
                new Color(0.19f, 0.26f, 0.10f, 0.75f));
        }

        private static void DrawLeaf(Color[] px, int w, int h, Vector2 center, Vector2 radii, float angle)
        {
            CraftingJournalArt.FillEllipse(px, w, h, center, radii, angle, HerbFill, Ink, 4f);
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            var dir = new Vector2(cos, sin);
            CraftingJournalArt.DrawCapsule(px, w, h, center - dir * radii.x * 0.7f, center + dir * radii.x * 0.7f, 1.2f,
                new Color(0.20f, 0.28f, 0.11f, 0.7f));
        }

        private static void PaintMetal(Color[] px, int w, int h)
        {
            var pts = new[]
            {
                new Vector2(58, 92),
                new Vector2(94, 168),
                new Vector2(148, 184),
                new Vector2(186, 156),
                new Vector2(198, 104),
                new Vector2(166, 72),
                new Vector2(108, 66),
                new Vector2(76, 74),
            };
            CraftingJournalArt.FillPolygon(px, w, h, pts, MetalFill, Ink, 5f);

            CraftingJournalArt.DrawCircle(px, w, h, new Vector2(96, 108), 6f, Ink);
            CraftingJournalArt.DrawCircle(px, w, h, new Vector2(96, 108), 3.2f, new Color(0.72f, 0.74f, 0.73f, 1f));
            CraftingJournalArt.DrawCircle(px, w, h, new Vector2(162, 142), 6f, Ink);
            CraftingJournalArt.DrawCircle(px, w, h, new Vector2(162, 142), 3.2f, new Color(0.72f, 0.74f, 0.73f, 1f));

            // Bent/scratched edge.
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(80, 86), new Vector2(118, 96), 2f,
                new Color(0.36f, 0.38f, 0.38f, 0.8f));
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(118, 96), new Vector2(140, 126), 2f,
                new Color(0.36f, 0.38f, 0.38f, 0.8f));
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(150, 166), new Vector2(180, 146), 1.6f,
                new Color(0.78f, 0.80f, 0.79f, 0.7f));
        }

        private static void PaintCordage(Color[] px, int w, int h)
        {
            var center = new Vector2(120, 122);
            CraftingJournalArt.DrawRing(px, w, h, center, 58f, 12f, Ink);
            CraftingJournalArt.DrawRing(px, w, h, center, 58f, 6f, RopeFill);
            CraftingJournalArt.DrawRing(px, w, h, center, 41f, 10f, Ink);
            CraftingJournalArt.DrawRing(px, w, h, center, 41f, 5f, RopeFill);
            CraftingJournalArt.DrawRing(px, w, h, center, 26f, 9f, Ink);
            CraftingJournalArt.DrawRing(px, w, h, center, 26f, 4f, RopeFill);

            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(164, 146), new Vector2(206, 92), 9f, Ink);
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(164, 146), new Vector2(206, 92), 4.5f, RopeFill);
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(198, 104), new Vector2(214, 110), 3.5f, Ink);

            // Twists.
            for (int i = 0; i < 8; i++)
            {
                float angle = i / 8f * Mathf.PI * 2f;
                var a = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 52f;
                var b = center + new Vector2(Mathf.Cos(angle + 0.25f), Mathf.Sin(angle + 0.25f)) * 64f;
                CraftingJournalArt.DrawCapsule(px, w, h, a, b, 1.3f, new Color(0.38f, 0.27f, 0.13f, 0.7f));
            }
        }

        private static void PaintResin(Color[] px, int w, int h)
        {
            var pts = new[]
            {
                new Vector2(128, 210),
                new Vector2(156, 172),
                new Vector2(176, 126),
                new Vector2(168, 92),
                new Vector2(142, 70),
                new Vector2(110, 66),
                new Vector2(86, 88),
                new Vector2(82, 122),
                new Vector2(104, 166),
            };
            CraftingJournalArt.FillPolygon(px, w, h, pts, ResinFill, Ink, 5f);

            CraftingJournalArt.FillEllipse(px, w, h, new Vector2(112, 138), new Vector2(13, 20), -0.2f,
                new Color(0.96f, 0.79f, 0.47f, 0.85f), new Color(0.96f, 0.79f, 0.47f, 0f), 0.5f);
            CraftingJournalArt.DrawCapsule(px, w, h, new Vector2(146, 168), new Vector2(158, 142), 2f,
                new Color(0.55f, 0.29f, 0.08f, 0.5f));

            // Drip.
            CraftingJournalArt.DrawCircle(px, w, h, new Vector2(168, 104), 6f, Ink);
            CraftingJournalArt.DrawCircle(px, w, h, new Vector2(168, 104), 3f, new Color(0.90f, 0.61f, 0.25f, 1f));
        }

        // ---------------------------------------------------------------- helpers

        private static void FillRoundedBox(Color[] px, int w, int h, Vector2 center, Vector2 halfSize, float radius,
            Color fill, Color outline, float outlineThickness)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - halfSize.x - outlineThickness - 2));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(center.x + halfSize.x + outlineThickness + 2));
            int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - halfSize.y - outlineThickness - 2));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(center.y + halfSize.y + outlineThickness + 2));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = CraftingJournalArt.RoundedBox(new Vector2(x - center.x, y - center.y), halfSize, radius);
                    Color c;
                    if (d < -outlineThickness)
                    {
                        c = fill;
                    }
                    else
                    {
                        float a = Mathf.Clamp01(1f - Mathf.Abs(d + outlineThickness * 0.5f) / (outlineThickness * 0.5f + 1f));
                        if (a <= 0f) continue;
                        c = new Color(outline.r, outline.g, outline.b, outline.a * a);
                    }

                    int index = y * w + x;
                    px[index] = Color.Lerp(px[index], new Color(c.r, c.g, c.b, 1f), c.a);
                }
            }
        }
    }
}
