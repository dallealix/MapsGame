using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MapsGame.EditorTools
{
    /// <summary>
    /// Textures procédurales générées une fois dans Assets/Textures :
    /// façades (2 travées × 2 étages = 8 m × 6 m), sols (4 m × 4 m) et toits (4 m × 4 m).
    /// Chaque texture a sa normal map ; l'alpha de l'albedo porte la brillance (vitres).
    /// </summary>
    public static class TextureFactory
    {
        public const string Folder = "Assets/Textures";
        public const float FacadeTileWidth = 8f, FacadeTileHeight = 6f, GroundTile = 4f, RoofTile = 4f;

        public enum Wall { Brick, Plaster, Stone }

        public class Set
        {
            public Texture2D Albedo, Normal, Emission;
        }

        // ------------------------------------------------------------------ Bruit

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        /// <summary>Bruit de valeur périodique (période en cellules), pour des textures qui se répètent sans couture.</summary>
        static float Noise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int Wrap(int v) => ((v % period) + period) % period;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>fBm périodique ; u,v dans [0,1).</summary>
        static float Fbm(float u, float v, int basePeriod, int octaves, int seed)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            int p = basePeriod;
            for (int o = 0; o < octaves; o++)
            {
                sum += Noise(u * p, v * p, p, seed + o * 31) * amp;
                norm += amp; amp *= 0.5f; p *= 2;
            }
            return sum / norm;
        }

        // ------------------------------------------------------------------ Sortie

        static Texture2D Save(string name, int w, int h, Color[] px, bool normal, bool linear = false)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Textures");
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, linear || normal);
            tex.SetPixels(px);
            tex.Apply();
            string path = $"{Folder}/{name}.png";
            File.WriteAllBytes(Path.Combine(Directory.GetParent(Application.dataPath).FullName, path), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.alphaIsTransparency = false;
            imp.sRGBTexture = !(normal || linear);
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Color[] NormalsFromHeight(float[] hgt, int w, int h, float strength)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float l = hgt[y * w + (x - 1 + w) % w], r = hgt[y * w + (x + 1) % w];
                float d = hgt[((y - 1 + h) % h) * w + x], u = hgt[((y + 1) % h) * w + x];
                var n = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                px[y * w + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            return px;
        }

        static Color Vary(Color c, float t, float amount) =>
            new Color(Mathf.Clamp01(c.r * (1 + (t - 0.5f) * amount)), Mathf.Clamp01(c.g * (1 + (t - 0.5f) * amount)),
                Mathf.Clamp01(c.b * (1 + (t - 0.5f) * amount)), c.a);

        // ------------------------------------------------------------------ Motifs de maçonnerie

        /// <summary>Appareil en panneresse : renvoie (hauteur 0..1, variation de la pièce, est-ce un joint).</summary>
        static (float h, float tone, bool joint) Masonry(float xm, float ym, float unitW, float unitH, float jointW, int seed, float stagger = 0.5f)
        {
            int row = Mathf.FloorToInt(ym / unitH);
            float off = (row % 2) * unitW * stagger;
            int col = Mathf.FloorToInt((xm + off) / unitW);
            float lx = (xm + off) - col * unitW, ly = ym - row * unitH;
            float edge = Mathf.Min(Mathf.Min(lx, unitW - lx), Mathf.Min(ly, unitH - ly));
            bool joint = edge < jointW * 0.5f;
            float bevel = Mathf.Clamp01((edge - jointW * 0.5f) / (jointW * 0.8f));
            return (joint ? 0f : 0.6f + 0.4f * bevel, Hash(col, row, seed), joint);
        }

        // ------------------------------------------------------------------ Façades

        /// <summary>Mur-rideau de tour (verre et meneaux) : 8 m × 6 m, panneaux de 1,6 m, étages de 3 m.</summary>
        public static Set CurtainWall(string name, Color glassColor, int seed)
        {
            const int W = 1024, H = 768;
            float pxPerM = W / FacadeTileWidth;
            var albedo = new Color[W * H];
            var height = new float[W * H];
            var emission = new Color[W * H];
            var warm = new Color(1f, 0.86f, 0.62f);
            for (int py = 0; py < H; py++)
            for (int px = 0; px < W; px++)
            {
                float xm = px / pxPerM, ym = py / pxPerM;
                float u = px / (float)W, v = py / (float)H;
                int col = Mathf.FloorToInt(xm / 1.6f), floor = Mathf.FloorToInt(ym / 3f);
                float lx = xm - col * 1.6f, fy = ym - floor * 3f;
                bool mullion = lx < 0.07f;
                bool spandrel = fy < 0.7f;
                Color c; float h; float smooth;
                if (mullion) { c = new Color(0.62f, 0.64f, 0.66f); h = 1f; smooth = 0.6f; }
                else if (spandrel) { c = Vary(glassColor * 0.55f, Hash(col, floor, seed), 0.15f); h = 0.6f; smooth = 0.8f; }
                else
                {
                    float t = (fy - 0.7f) / 2.3f;
                    float sky = Fbm(u, v * 0.5f, 2, 3, seed + 3);
                    c = Color.Lerp(glassColor * 0.7f, glassColor * 1.25f, t * 0.6f + sky * 0.4f);
                    h = 0.2f; smooth = 0.96f;
                    if (Hash(col, floor, seed + 9) > 0.55f) emission[py * W + px] = warm * (0.7f + 0.3f * Hash(col, floor, seed + 2));
                }
                if (fy < 0.05f) { c = new Color(0.55f, 0.57f, 0.6f); h = 1f; }
                c.a = smooth;
                albedo[py * W + px] = c;
                height[py * W + px] = h;
                if (emission[py * W + px].a == 0f) emission[py * W + px] = Color.black;
            }
            return new Set
            {
                Albedo = Save(name + "_A", W, H, albedo, false),
                Normal = Save(name + "_N", W, H, NormalsFromHeight(height, W, H, 3f), true),
                Emission = Save(name + "_E", W, H, emission, false),
            };
        }

        public static Set Facade(string name, Wall kind, Color baseColor, int seed)
        {
            const int W = 1024, H = 768; // 8 m × 6 m
            float pxPerM = W / FacadeTileWidth;
            var albedo = new Color[W * H];
            var height = new float[W * H];
            var emission = new Color[W * H];

            Color mortar = kind == Wall.Brick ? new Color(0.72f, 0.70f, 0.65f) : Vary(baseColor, 0.3f, 0.3f);
            Color frame = kind == Wall.Brick ? new Color(0.92f, 0.91f, 0.88f) : new Color(0.32f, 0.30f, 0.28f);
            Color stoneTrim = new Color(0.80f, 0.77f, 0.70f);
            Color glassTop = new Color(0.30f, 0.38f, 0.45f), glassBottom = new Color(0.10f, 0.12f, 0.15f);
            Color warm = new Color(1f, 0.78f, 0.48f);

            // Fenêtre : 1,3 m × 1,9 m, allège à 0,9 m, centrée dans chaque travée de 4 m
            const float winW = 1.3f, winH = 1.9f, sill = 0.9f, frameW = 0.07f;
            bool[] lit = { Hash(1, 2, seed) > 0.45f, Hash(3, 4, seed) > 0.55f, Hash(5, 6, seed) > 0.5f, Hash(7, 8, seed) > 0.6f };

            for (int py = 0; py < H; py++)
            for (int px = 0; px < W; px++)
            {
                float xm = px / pxPerM, ym = py / pxPerM;
                float u = px / (float)W, v = py / (float)H;
                int bay = Mathf.FloorToInt(xm / 4f), floor = Mathf.FloorToInt(ym / 3f);
                float bx = xm - bay * 4f - 2f, fy = ym - floor * 3f;
                float grime = Fbm(u, v, 4, 4, seed + 7);
                float fine = Fbm(u, v, 64, 3, seed + 11);

                // Mur
                Color c; float hgt; float smooth = 0.1f;
                switch (kind)
                {
                    case Wall.Brick:
                    {
                        var m = Masonry(xm, ym, 0.23f, 0.065f, 0.012f, seed);
                        c = m.joint ? mortar : Vary(baseColor, m.tone, 0.35f);
                        c = Vary(c, fine, 0.25f);
                        hgt = m.h + fine * 0.1f;
                        break;
                    }
                    case Wall.Stone:
                    {
                        var m = Masonry(xm, ym, 0.6f, 0.32f, 0.01f, seed);
                        c = m.joint ? mortar : Vary(baseColor, m.tone, 0.12f);
                        c = Vary(c, fine, 0.18f);
                        hgt = m.h * 0.7f + fine * 0.3f;
                        break;
                    }
                    default:
                        c = Vary(baseColor, fine, 0.12f);
                        hgt = fine * 0.5f;
                        break;
                }
                c = Color.Lerp(c, c * 0.75f, Mathf.Clamp01((grime - 0.45f) * 2f) * 0.6f);

                // Bandeau de pierre au niveau de chaque plancher
                if (fy < 0.12f) { c = Vary(stoneTrim, fine, 0.15f); hgt = 0.9f; }

                // Fenêtre
                float wx = Mathf.Abs(bx), wy = fy - sill;
                bool inWindowOuter = wx < winW * 0.5f + frameW && wy > -0.06f && wy < winH + frameW;
                if (wy >= -0.06f && wy < 0.0f && wx < winW * 0.5f + 0.12f) { c = Vary(stoneTrim, fine, 0.1f); hgt = 1f; } // appui
                if (wy >= winH + frameW && wy < winH + frameW + 0.18f && wx < winW * 0.5f + 0.15f) // linteau
                { c = Vary(kind == Wall.Brick ? stoneTrim : Vary(baseColor, 0.7f, 0.2f), fine, 0.1f); hgt = 0.95f; }
                if (inWindowOuter && wy >= 0f)
                {
                    bool glass = wx < winW * 0.5f && wy < winH;
                    bool mullion = Mathf.Abs(bx) < 0.025f || Mathf.Abs(wy - winH * 0.62f) < 0.025f;
                    if (!glass || mullion) { c = frame; hgt = 0.35f; smooth = 0.3f; }
                    else
                    {
                        float t = wy / winH;
                        c = Color.Lerp(glassBottom, glassTop, t * t);
                        c = Color.Lerp(c, c * 1.4f, Mathf.Clamp01(Mathf.Sin((bx + wy) * 3f) * 0.5f + 0.2f) * 0.3f);
                        hgt = 0.15f; smooth = 0.95f;
                        int idx = (floor % 2) * 2 + (bay % 2);
                        if (lit[idx])
                        {
                            float curtain = 0.75f + 0.25f * Fbm(u, v, 16, 2, seed + idx);
                            emission[py * W + px] = warm * curtain;
                        }
                    }
                }

                c.a = smooth;
                albedo[py * W + px] = c;
                height[py * W + px] = hgt;
                if (emission[py * W + px].a == 0f) emission[py * W + px] = Color.black;
            }

            return new Set
            {
                Albedo = Save(name + "_A", W, H, albedo, false),
                Normal = Save(name + "_N", W, H, NormalsFromHeight(height, W, H, 4f), true),
                Emission = Save(name + "_E", W, H, emission, false),
            };
        }

        // ------------------------------------------------------------------ Sols et toits

        public enum Surface { Sett, Asphalt, Slabs, SmallSlabs, Grass, Water, Slate, RoofTiles, Zinc }

        public static Set Ground(string name, Surface kind, Color baseColor, int seed)
        {
            const int S = 1024;
            float tile = kind == Surface.Slate || kind == Surface.RoofTiles || kind == Surface.Zinc ? RoofTile : GroundTile;
            float pxPerM = S / tile;
            var albedo = new Color[S * S];
            var height = new float[S * S];
            float strength = 3f;

            for (int py = 0; py < S; py++)
            for (int px = 0; px < S; px++)
            {
                float xm = px / pxPerM, ym = py / pxPerM;
                float u = px / (float)S, v = py / (float)S;
                float fine = Fbm(u, v, 128, 3, seed);
                float mid = Fbm(u, v, 16, 4, seed + 3);
                float large = Fbm(u, v, 4, 3, seed + 5);
                Color c; float h; float smooth;
                switch (kind)
                {
                    case Surface.Sett: // pavés de grès, 14 × 20 cm, joints sombres
                    {
                        var m = Masonry(xm, ym, 0.2f, 0.14f, 0.025f, seed, 0.37f);
                        float dome = m.joint ? 0f : m.h;
                        c = m.joint ? new Color(0.16f, 0.15f, 0.14f) : Vary(Vary(baseColor, m.tone, 0.45f), fine, 0.3f);
                        h = dome + fine * 0.15f; smooth = m.joint ? 0.05f : 0.35f + m.tone * 0.2f;
                        strength = 6f;
                        break;
                    }
                    case Surface.Asphalt:
                    {
                        float grain = Hash(px, py, seed);
                        c = Vary(baseColor, fine * 0.6f + grain * 0.4f, 0.6f);
                        c = Color.Lerp(c, c * 0.8f, Mathf.Clamp01((large - 0.5f) * 3f) * 0.5f);
                        if (grain > 0.985f) c = new Color(0.55f, 0.55f, 0.55f);
                        h = fine * 0.6f + grain * 0.4f; smooth = 0.15f + (1 - large) * 0.15f;
                        strength = 2f;
                        break;
                    }
                    case Surface.Slabs: // dalles 60 × 40 cm
                    case Surface.SmallSlabs: // dalles 30 × 30 cm
                    {
                        bool big = kind == Surface.Slabs;
                        var m = Masonry(xm, ym, big ? 0.6f : 0.3f, big ? 0.4f : 0.3f, 0.008f, seed, big ? 0.5f : 0f);
                        c = m.joint ? baseColor * 0.6f : Vary(Vary(baseColor, m.tone, 0.15f), fine, 0.2f);
                        c = Color.Lerp(c, c * 0.8f, Mathf.Clamp01((large - 0.5f) * 3f) * 0.4f);
                        h = m.h + fine * 0.2f; smooth = 0.2f;
                        break;
                    }
                    case Surface.Grass:
                    {
                        float blade = Hash(px, py, seed);
                        c = Vary(Vary(baseColor, mid, 0.5f), blade, 0.35f);
                        c = Color.Lerp(c, new Color(0.45f, 0.42f, 0.25f), Mathf.Clamp01((large - 0.6f) * 3f) * 0.5f);
                        h = blade * 0.5f + mid * 0.5f; smooth = 0.05f;
                        break;
                    }
                    case Surface.Water:
                    {
                        c = Vary(baseColor, mid, 0.25f);
                        h = Fbm(u, v, 8, 5, seed); smooth = 1f;
                        strength = 1.5f;
                        break;
                    }
                    case Surface.Zinc: // toits parisiens : bandes de zinc de 55 cm à joints debout
                    {
                        float band = 0.55f;
                        float lx = (xm % band) / band;
                        int col = Mathf.FloorToInt(xm / band);
                        float seam = Mathf.Clamp01(1f - Mathf.Abs(lx - 0.02f) * 40f) + Mathf.Clamp01(1f - Mathf.Abs(lx - 0.98f) * 40f);
                        c = Vary(Vary(baseColor, Hash(col, 0, seed), 0.12f), mid, 0.18f);
                        c = Color.Lerp(c, c * 1.25f, seam * 0.6f);
                        c = Color.Lerp(c, new Color(0.35f, 0.36f, 0.36f), Mathf.Clamp01((large - 0.55f) * 3f) * 0.35f);
                        c.a = 1f;
                        h = 0.4f + seam * 0.6f + fine * 0.05f; smooth = 0.55f;
                        strength = 4f;
                        break;
                    }
                    case Surface.Slate: // ardoises 30 cm, pureau 18 cm
                    {
                        var m = Masonry(xm, ym, 0.3f, 0.18f, 0.01f, seed);
                        float ly = ym - Mathf.Floor(ym / 0.18f) * 0.18f;
                        c = m.joint ? baseColor * 0.5f : Vary(Vary(baseColor, m.tone, 0.25f), fine, 0.2f);
                        h = (m.joint ? 0f : 0.4f + 0.6f * (ly / 0.18f)); smooth = 0.45f;
                        break;
                    }
                    default: // tuiles flamandes 22 cm, pureau 25 cm
                    {
                        float cw = 0.22f, ch = 0.25f;
                        int row = Mathf.FloorToInt(ym / ch);
                        float off = (row % 2) * cw * 0.5f;
                        float lx = (xm + off) % cw / cw, ly = (ym % ch) / ch;
                        int col = Mathf.FloorToInt((xm + off) / cw);
                        float wave = Mathf.Sin(lx * Mathf.PI);
                        c = Vary(Vary(baseColor, Hash(col, row, seed), 0.3f), fine, 0.2f);
                        c *= 0.75f + 0.25f * wave;
                        c.a = 1f;
                        h = wave * 0.6f + ly * 0.4f; smooth = 0.25f;
                        strength = 5f;
                        break;
                    }
                }
                c.a = smooth;
                albedo[py * S + px] = c;
                height[py * S + px] = h;
            }

            return new Set
            {
                Albedo = Save(name + "_A", S, S, albedo, false),
                Normal = Save(name + "_N", S, S, NormalsFromHeight(height, S, S, strength), true),
            };
        }
    }
}
