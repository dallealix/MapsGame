using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MapsGame.EditorTools
{
    public abstract class OsmElement
    {
        public long Id;
        public Dictionary<string, string> Tags = new Dictionary<string, string>();

        public string Tag(string key) => Tags.TryGetValue(key, out var v) ? v : null;
        public bool Has(string key) => Tags.ContainsKey(key);
        public bool Is(string key, string value) => Tag(key) == value;
    }

    public class OsmNode : OsmElement { public Vector2 Pos; }

    public class OsmWay : OsmElement
    {
        public List<Vector2> Points = new List<Vector2>();
        public bool IsClosed => Points.Count >= 4 && (Points[0] - Points[Points.Count - 1]).sqrMagnitude < 1e-4f;
    }

    /// <summary>Polygone avec trous (relation multipolygon ou way fermé).</summary>
    public class OsmArea : OsmElement
    {
        public List<List<Vector2>> Outers = new List<List<Vector2>>();
        public List<List<Vector2>> Inners = new List<List<Vector2>>();
    }

    /// <summary>Données OSM chargées depuis le JSON Overpass (format "out geom").</summary>
    public class OsmData
    {
        public List<OsmNode> Nodes = new List<OsmNode>();
        public List<OsmWay> Ways = new List<OsmWay>();
        public List<OsmArea> Relations = new List<OsmArea>();

        public static OsmData Load(string path)
        {
            var data = new OsmData();
            var root = JObject.Parse(File.ReadAllText(path));
            foreach (var el in (JArray)root["elements"])
            {
                string type = (string)el["type"];
                switch (type)
                {
                    case "node":
                    {
                        var n = new OsmNode { Id = (long)el["id"] };
                        ReadTags(el, n);
                        n.Pos = GeoProjection.ToLocal((double)el["lat"], (double)el["lon"]);
                        data.Nodes.Add(n);
                        break;
                    }
                    case "way":
                    {
                        var w = new OsmWay { Id = (long)el["id"] };
                        ReadTags(el, w);
                        w.Points = ReadGeometry(el["geometry"]);
                        if (w.Points.Count >= 2) data.Ways.Add(w);
                        break;
                    }
                    case "relation":
                    {
                        var r = new OsmArea { Id = (long)el["id"] };
                        ReadTags(el, r);
                        var outerParts = new List<List<Vector2>>();
                        var innerParts = new List<List<Vector2>>();
                        if (el["members"] is JArray members)
                        {
                            foreach (var m in members)
                            {
                                if ((string)m["type"] != "way") continue;
                                var pts = ReadGeometry(m["geometry"]);
                                if (pts.Count < 2) continue;
                                if ((string)m["role"] == "inner") innerParts.Add(pts);
                                else outerParts.Add(pts);
                            }
                        }
                        r.Outers = Geo2D.AssembleRings(outerParts);
                        r.Inners = Geo2D.AssembleRings(innerParts);
                        if (r.Outers.Count > 0) data.Relations.Add(r);
                        break;
                    }
                }
            }
            return data;
        }

        static void ReadTags(JToken el, OsmElement e)
        {
            if (el["tags"] is JObject tags)
                foreach (var p in tags.Properties())
                    e.Tags[p.Name] = (string)p.Value;
        }

        static List<Vector2> ReadGeometry(JToken geom)
        {
            var list = new List<Vector2>();
            if (geom is JArray arr)
                foreach (var g in arr)
                    if (g is JObject o && o["lat"] != null)
                        list.Add(GeoProjection.ToLocal((double)o["lat"], (double)o["lon"]));
            return list;
        }

        public static float? ParseMeters(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            s = s.Trim().Replace(",", ".");
            int end = 0;
            while (end < s.Length && (char.IsDigit(s[end]) || s[end] == '.')) end++;
            if (end == 0) return null;
            if (float.TryParse(s.Substring(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                return v;
            return null;
        }
    }

    /// <summary>Bâtiment de la BD TOPO de l'IGN (hauteurs mesurées).</summary>
    public class IgnBuilding
    {
        public List<List<Vector2>> Rings = new List<List<Vector2>>(); // anneaux extérieurs
        public Rect Bounds;
        public float Height;      // sol → gouttière
        public float RoofHeight;  // gouttière → faîtage
        public int Floors;
    }

    public class IgnData
    {
        public List<IgnBuilding> Buildings = new List<IgnBuilding>();
        readonly Dictionary<Vector2Int, List<IgnBuilding>> grid = new Dictionary<Vector2Int, List<IgnBuilding>>();
        const float Cell = 50f;

        public static IgnData Load(string path)
        {
            var data = new IgnData();
            if (!File.Exists(path)) return data;
            var root = JObject.Parse(File.ReadAllText(path));
            foreach (var f in (JArray)root["features"])
            {
                var props = f["properties"];
                var geom = f["geometry"];
                if (geom == null || geom.Type == JTokenType.Null) continue;
                var b = new IgnBuilding
                {
                    Height = Num(props["hauteur"]) ?? 0f,
                    Floors = (int)(Num(props["nombre_d_etages"]) ?? 0f),
                };
                float? tMin = Num(props["altitude_minimale_toit"]);
                float? tMax = Num(props["altitude_maximale_toit"]);
                if (tMin.HasValue && tMax.HasValue) b.RoofHeight = Mathf.Max(0f, tMax.Value - tMin.Value);

                JArray polys;
                if ((string)geom["type"] == "Polygon") { polys = new JArray(); polys.Add(geom["coordinates"]); }
                else polys = (JArray)geom["coordinates"];
                foreach (var poly in polys)
                {
                    var outer = poly[0];
                    var ring = new List<Vector2>();
                    foreach (var c in outer) ring.Add(GeoProjection.ToLocal((double)c[1], (double)c[0]));
                    if (ring.Count >= 3) b.Rings.Add(ring);
                }
                if (b.Rings.Count == 0) continue;
                b.Bounds = Geo2D.BoundsOf(b.Rings);
                data.Add(b);
            }
            return data;
        }

        static float? Num(JToken t) =>
            t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (float)t : (float?)null;

        void Add(IgnBuilding b)
        {
            Buildings.Add(b);
            var min = Vector2Int.FloorToInt(b.Bounds.min / Cell);
            var max = Vector2Int.FloorToInt(b.Bounds.max / Cell);
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            {
                var k = new Vector2Int(x, y);
                if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<IgnBuilding>();
                list.Add(b);
            }
        }

        /// <summary>Bâtiment IGN contenant le point (le plus haut si plusieurs).</summary>
        public IgnBuilding FindAt(Vector2 p)
        {
            if (!grid.TryGetValue(Vector2Int.FloorToInt(p / Cell), out var list)) return null;
            IgnBuilding best = null;
            foreach (var b in list)
            {
                if (!b.Bounds.Contains(p)) continue;
                foreach (var ring in b.Rings)
                {
                    if (!Geo2D.PointInPolygon(p, ring)) continue;
                    if (best == null || b.Height > best.Height) best = b;
                    break;
                }
            }
            return best;
        }
    }
}
