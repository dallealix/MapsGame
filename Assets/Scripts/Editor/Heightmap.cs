using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MapsGame.EditorTools
{
    /// <summary>
    /// Modèle numérique de terrain IGN RGE ALTI (sol nu, sans bâtiments), grille float32 « BIL »
    /// téléchargée par le service WMS de la Géoplateforme. Hauteurs relatives à l'origine de la ville.
    /// </summary>
    public class Heightmap
    {
        public const string File = "relief_rgealti.bil";
        // Emprise et taille de la grille de la ville en cours (voir Configure)
        public static double South = 50.6315, West = 3.0500, North = 50.6510, East = 3.0770;
        public static int Width = 960, Height = 1100;

        public static void Configure(CityDefinition city)
        {
            South = city.DemSouth; West = city.DemWest; North = city.DemNorth; East = city.DemEast;
            Width = city.DemWidth; Height = city.DemHeight;
        }

        float[] data;
        public float BaseElevation { get; private set; }
        public bool IsFlat => data == null;

        public static string WmsUrl =>
            "https://data.geopf.fr/wms-r/wms?SERVICE=WMS&VERSION=1.3.0&REQUEST=GetMap" +
            "&LAYERS=ELEVATION.ELEVATIONGRIDCOVERAGE.HIGHRES&STYLES=&CRS=EPSG:4326" +
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "&BBOX={0},{1},{2},{3}", South, West, North, East) +
            $"&WIDTH={Width}&HEIGHT={Height}&FORMAT=image/x-bil;bits=32";

        public static Heightmap Load(string path)
        {
            var hm = new Heightmap();
            if (!System.IO.File.Exists(path)) return hm;
            var bytes = System.IO.File.ReadAllBytes(path);
            if (bytes.Length != Width * Height * 4) return hm;
            hm.data = new float[Width * Height];
            Buffer.BlockCopy(bytes, 0, hm.data, 0, bytes.Length);

            // Valeurs absentes (eau, bords) : remplacées par la moyenne
            double sum = 0; int n = 0;
            foreach (var v in hm.data) if (v > -100f && v < 1000f) { sum += v; n++; }
            float mean = n > 0 ? (float)(sum / n) : 0f;
            for (int i = 0; i < hm.data.Length; i++) if (!(hm.data[i] > -100f && hm.data[i] < 1000f)) hm.data[i] = mean;

            // Lissage (deux flous de 7 px ≈ 14 m) : enlève les micro-reliefs du MNT pour que rues et sol se superposent ;
            // les rues qui passent sous les ponts sont ensuite recreusées (voir Carve)
            for (int pass = 0; pass < 2; pass++) hm.data = BoxBlur(hm.data, 3);

            hm.BaseElevation = hm.Raw(GeoProjection.OriginLat, GeoProjection.OriginLon);
            return hm;
        }

        static float[] BoxBlur(float[] src, int r)
        {
            var tmp = new float[src.Length];
            var dst = new float[src.Length];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                float s = 0f; int n = 0;
                for (int k = -r; k <= r; k++) { int xx = x + k; if (xx < 0 || xx >= Width) continue; s += src[y * Width + xx]; n++; }
                tmp[y * Width + x] = s / n;
            }
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                float s = 0f; int n = 0;
                for (int k = -r; k <= r; k++) { int yy = y + k; if (yy < 0 || yy >= Height) continue; s += tmp[yy * Width + x]; n++; }
                dst[y * Width + x] = s / n;
            }
            return dst;
        }

        float Raw(double lat, double lon)
        {
            if (data == null) return 0f;
            float fx = (float)((lon - West) / (East - West) * Width - 0.5);
            float fy = (float)((North - lat) / (North - South) * Height - 0.5);
            fx = Mathf.Clamp(fx, 0f, Width - 1.001f);
            fy = Mathf.Clamp(fy, 0f, Height - 1.001f);
            int x0 = (int)fx, y0 = (int)fy;
            float tx = fx - x0, ty = fy - y0;
            float a = data[y0 * Width + x0], b = data[y0 * Width + x0 + 1];
            float c = data[(y0 + 1) * Width + x0], d = data[(y0 + 1) * Width + x0 + 1];
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        /// <summary>Hauteur du terrain naturel, sans les creusements ajoutés sous les ponts.</summary>
        public float AtBase(Vector2 p)
        {
            if (data == null) return 0f;
            GeoProjection.ToLatLon(p, out double lat, out double lon);
            return Raw(lat, lon) - BaseElevation;
        }

        /// <summary>Hauteur du sol (m) au point local (x, z), relative à l'origine, creusements et remblais compris.</summary>
        public float At(Vector2 p)
        {
            float h = AtBase(p);
            foreach (var f in fills)
                if (f.Bounds.Contains(p)) h = Mathf.Max(h, f.Eval(p, h));
            foreach (var c in carves)
                if (c.Bounds.Contains(p)) h = Mathf.Min(h, c.Eval(p, h));
            return h;
        }

        /// <summary>
        /// Remblai à l'entrée d'un pont : la rue monte doucement jusqu'au niveau du tablier
        /// au lieu de buter contre lui (ravin sous le pont dans le relief).
        /// </summary>
        public class Fill
        {
            public Vector2 A, Dir;     // culée, direction vers l'extérieur du pont
            public float Length, HalfWidth, Fade, Top;
            public Rect Bounds;

            public float Eval(Vector2 p, float h)
            {
                var rel = p - A;
                float s = Vector2.Dot(rel, Dir);
                if (s < -0.5f || s > Length) return h;
                float lateral = Mathf.Abs(Geo2D.Cross(Dir, rel));
                if (lateral > HalfWidth + Fade) return h;
                float along = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s / Length));
                float side = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HalfWidth, HalfWidth + Fade, lateral));
                return Mathf.Lerp(h, Top, along * side);
            }
        }

        readonly List<Fill> fills = new List<Fill>();
        public void AddFill(Fill f) => fills.Add(f);

        /// <summary>
        /// Creusement le long d'une rue qui passe sous un pont : la chaussée descend jusqu'à
        /// « bottom » au droit du pont, avec des rampes de pente « slope » et des talus latéraux.
        /// </summary>
        public class Carve
        {
            public Vector2[] Pts;      // ligne de la rue, densifiée
            public float[] S;          // abscisse le long de la rue, 0 au droit du pont
            public float Bottom, Span, Slope, HalfWidth, Fade;
            public Rect Bounds;

            public float Eval(Vector2 p, float h)
            {
                float best = float.MaxValue; int k = -1;
                for (int i = 0; i < Pts.Length; i++)
                {
                    float d = (Pts[i] - p).sqrMagnitude;
                    if (d < best) { best = d; k = i; }
                }
                float lateral = Mathf.Sqrt(best);
                if (lateral > HalfWidth + Fade) return h;
                float target = Bottom + Mathf.Max(0f, Mathf.Abs(S[k]) - Span) * Slope;
                if (target >= h) return h;
                float f = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HalfWidth, HalfWidth + Fade, lateral));
                return Mathf.Lerp(target, h, f);
            }
        }

        readonly List<Carve> carves = new List<Carve>();
        public void AddCarve(Carve c) => carves.Add(c);
        public int CarveCount => carves.Count;

        /// <summary>Le point est-il dans (ou près de) une zone creusée ?</summary>
        public bool NearCarve(Vector2 p, float pad)
        {
            foreach (var c in carves)
            {
                var b = c.Bounds;
                if (p.x >= b.xMin - pad && p.x <= b.xMax + pad && p.y >= b.yMin - pad && p.y <= b.yMax + pad) return true;
            }
            foreach (var f in fills)
            {
                var b = f.Bounds;
                if (p.x >= b.xMin - pad && p.x <= b.xMax + pad && p.y >= b.yMin - pad && p.y <= b.yMax + pad) return true;
            }
            return false;
        }
    }
}
