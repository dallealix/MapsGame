using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MapsGame.EditorTools
{
    public struct SpawnPose
    {
        public Vector3 Position;
        public Quaternion Rotation;
    }

    /// <summary>
    /// Génère le Vieux-Lille à partir des données OSM (rues, bâtiments, sols, arbres)
    /// et des hauteurs IGN. Les maillages sont regroupés par tuiles de 250 m.
    /// </summary>
    public static class CityGenerator
    {
        public const string OsmFile = "vieux_lille_osm.json";
        public const string IgnFile = "ign_batiments.json";

        const float ChunkSize = 250f;
        public const float RoadLevel = 0.08f; // niveau du sol physique (dessus du collider)

        const string LayerGround = "Sol";
        const string LayerAreas = "Places et sols";
        const string LayerGreen = "Espaces verts";
        const string LayerWater = "Eau";
        const string LayerRoads = "Rues";
        const string LayerBuildings = "Batiments";
        const string LayerTrunks = "Arbres troncs";
        const string LayerLeaves = "Arbres feuillages";

        static readonly HashSet<string> CollisionLayers = new HashSet<string> { LayerBuildings, LayerTrunks };
        static readonly HashSet<string> NoShadowLayers = new HashSet<string> { LayerGround, LayerAreas, LayerGreen, LayerWater, LayerRoads };

        class Mats
        {
            public Material Ground, Asphalt, Sett, Paving, Grass, Water, Trunk, Leaves;
            public Material[] Walls;
            public float[] WallWeight;
            public Material RoofSlate, RoofTile, Stone;

            public Mats()
            {
                Ground = MaterialLibrary.Get("Sol_Trottoir", new Color(0.50f, 0.49f, 0.47f), 0.15f);
                Asphalt = MaterialLibrary.Get("Route_Asphalte", new Color(0.20f, 0.20f, 0.21f), 0.25f);
                Sett = MaterialLibrary.Get("Route_Paves", new Color(0.36f, 0.34f, 0.32f), 0.3f);
                Paving = MaterialLibrary.Get("Pietons_Dalles", new Color(0.62f, 0.58f, 0.52f), 0.2f);
                Grass = MaterialLibrary.Get("Pelouse", new Color(0.27f, 0.42f, 0.18f), 0.05f);
                Water = MaterialLibrary.Get("Eau_Canal", new Color(0.12f, 0.22f, 0.24f), 0.92f);
                Trunk = MaterialLibrary.Get("Arbre_Tronc", new Color(0.30f, 0.22f, 0.16f), 0.1f);
                Leaves = MaterialLibrary.Get("Arbre_Feuillage", new Color(0.20f, 0.35f, 0.14f), 0.1f);
                RoofSlate = MaterialLibrary.Get("Toit_Ardoise", new Color(0.24f, 0.25f, 0.28f), 0.35f);
                RoofTile = MaterialLibrary.Get("Toit_Tuiles", new Color(0.46f, 0.26f, 0.19f), 0.2f);
                Stone = MaterialLibrary.Get("Facade_Pierre", new Color(0.70f, 0.67f, 0.60f), 0.15f);
                Walls = new[]
                {
                    MaterialLibrary.Get("Facade_BriqueRouge", new Color(0.56f, 0.28f, 0.20f), 0.12f),
                    MaterialLibrary.Get("Facade_BriqueSombre", new Color(0.42f, 0.22f, 0.17f), 0.12f),
                    MaterialLibrary.Get("Facade_Creme", new Color(0.86f, 0.81f, 0.69f), 0.15f),
                    MaterialLibrary.Get("Facade_Ocre", new Color(0.80f, 0.62f, 0.38f), 0.15f),
                    Stone,
                };
                WallWeight = new[] { 0.35f, 0.15f, 0.2f, 0.15f, 0.15f };
            }

            public Material WallFor(long id)
            {
                float r = Hash01(id, 17);
                float acc = 0f;
                for (int i = 0; i < Walls.Length; i++)
                {
                    acc += WallWeight[i];
                    if (r <= acc) return Walls[i];
                }
                return Walls[0];
            }
        }

        public class Stats
        {
            public int Buildings, BuildingsIgn, BuildingsOsmHeight, Roads, Areas, Trees;
            public override string ToString() =>
                $"{Buildings} bâtiments (hauteur IGN : {BuildingsIgn}, OSM : {BuildingsOsmHeight}), {Roads} voies, {Areas} surfaces, {Trees} arbres";
        }

        public static SpawnPose Generate(Transform root, out Stats stats)
        {
            stats = new Stats();
            EditorUtility.DisplayProgressBar("Vieux-Lille", "Lecture des données OSM et IGN…", 0.05f);
            try
            {
                var osm = OsmData.Load(GeneratedAssets.DataPath(OsmFile));
                var ign = IgnData.Load(GeneratedAssets.DataPath(IgnFile));

                MaterialLibrary.ClearCache();
                var mats = new Mats();
                GeneratedAssets.Reset();

                var chunks = new Dictionary<(string, Vector2Int), MeshBuilder>();
                MeshBuilder Chunk(string layer, Vector2 p)
                {
                    var key = (layer, Vector2Int.FloorToInt(p / ChunkSize));
                    if (!chunks.TryGetValue(key, out var b)) chunks[key] = b = new MeshBuilder();
                    return b;
                }

                EditorUtility.DisplayProgressBar("Vieux-Lille", "Sols, places et espaces verts…", 0.2f);
                BuildAreas(osm, mats, Chunk, stats);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Rues…", 0.35f);
                BuildRoads(osm, mats, Chunk, stats);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Bâtiments…", 0.5f);
                BuildBuildings(osm, ign, mats, Chunk, stats);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Arbres…", 0.7f);
                BuildTrees(osm, mats, Chunk, stats);

                EditorUtility.DisplayProgressBar("Vieux-Lille", "Enregistrement des maillages…", 0.85f);
                AssetDatabase.StartAssetEditing();
                try
                {
                    BuildGround(root, mats);
                    EmitChunks(root, chunks);
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }
                AssetDatabase.SaveAssets();

                return FindSpawn(osm);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ------------------------------------------------------------------ Sol

        static void BuildGround(Transform root, Mats mats)
        {
            var r = GeoProjection.LocalBounds;
            const float margin = 400f;
            var min = r.min - Vector2.one * margin;
            var max = r.max + Vector2.one * margin;

            var b = new MeshBuilder();
            var ring = new List<Vector2> { min, new Vector2(max.x, min.y), max, new Vector2(min.x, max.y) };
            AddPolygon(b, mats.Ground, ring, null, 0f, 3f);
            var mesh = GeneratedAssets.Save(b.Build("Sol", out var m));

            var go = new GameObject(LayerGround);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = m;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            var box = go.AddComponent<BoxCollider>();
            var size = max - min;
            var center = (min + max) * 0.5f;
            box.center = new Vector3(center.x, RoadLevel - 0.5f, center.y);
            box.size = new Vector3(size.x, 1f, size.y);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // ------------------------------------------------------------------ Surfaces

        delegate MeshBuilder ChunkFn(string layer, Vector2 p);

        static (Material mat, float y, string layer)? ClassifyArea(OsmElement e, Mats m)
        {
            if (e.Has("building") || e.Has("building:part")) return null;
            string natural = e.Tag("natural"), landuse = e.Tag("landuse"), leisure = e.Tag("leisure");
            string amenity = e.Tag("amenity"), highway = e.Tag("highway"), areaHighway = e.Tag("area:highway");

            if (natural == "water" || landuse == "basin" || landuse == "reservoir" || e.Is("waterway", "riverbank"))
                return (m.Water, 0.03f, LayerWater);
            if (landuse == "grass" || landuse == "meadow" || landuse == "village_green" || landuse == "recreation_ground" ||
                landuse == "flowerbed" || landuse == "forest" ||
                leisure == "park" || leisure == "garden" || leisure == "pitch" || leisure == "playground" ||
                natural == "grass" || natural == "scrub" || natural == "wood" || natural == "heath")
                return (m.Grass, 0.02f, LayerGreen);
            if (amenity == "parking" && e.Tag("parking") != "underground" && e.Tag("parking") != "multi-storey")
                return (m.Asphalt, 0.045f, LayerAreas);
            if (areaHighway != null)
                return areaHighway == "footway" || areaHighway == "pedestrian" || areaHighway == "cycleway"
                    ? (m.Paving, 0.04f, LayerAreas)
                    : (m.Asphalt, 0.075f, LayerAreas);
            if ((highway == "pedestrian" || highway == "footway" || highway == "service" || highway == "living_street") && e.Is("area", "yes"))
                return (highway == "service" ? m.Asphalt : m.Paving, 0.04f, LayerAreas);
            return null;
        }

        static void BuildAreas(OsmData osm, Mats m, ChunkFn chunk, Stats stats)
        {
            foreach (var w in osm.Ways)
            {
                if (!w.IsClosed) continue;
                var c = ClassifyArea(w, m);
                if (c == null) continue;
                AddPolygon(chunk(c.Value.layer, w.Points[0]), c.Value.mat, w.Points, null, c.Value.y, 3f);
                stats.Areas++;
            }
            foreach (var r in osm.Relations)
            {
                var c = ClassifyArea(r, m);
                if (c == null) continue;
                foreach (var (outer, holes) in GroupRings(r))
                {
                    AddPolygon(chunk(c.Value.layer, outer[0]), c.Value.mat, outer, holes, c.Value.y, 3f);
                    stats.Areas++;
                }
            }
        }

        /// <summary>Associe chaque trou de la relation à l'anneau extérieur qui le contient.</summary>
        static List<(List<Vector2>, List<List<Vector2>>)> GroupRings(OsmArea a)
        {
            var res = new List<(List<Vector2>, List<List<Vector2>>)>();
            foreach (var o in a.Outers) res.Add((o, new List<List<Vector2>>()));
            foreach (var inner in a.Inners)
            {
                foreach (var (outer, holes) in res)
                {
                    if (Geo2D.PointInPolygon(inner[0], outer)) { holes.Add(inner); break; }
                }
            }
            return res;
        }

        /// <summary>Polygone horizontal orienté vers le haut. Renvoie un point intérieur (centre du plus grand triangle).</summary>
        static Vector2? AddPolygon(MeshBuilder b, Material mat, List<Vector2> outer, List<List<Vector2>> holes, float y, float uvScale)
        {
            var verts = new List<Vector2>();
            var tris = new List<int>();
            if (!Geo2D.Triangulate(outer, holes, verts, tris)) return null;

            int start = b.VertexCount;
            foreach (var v in verts) b.Add(new Vector3(v.x, y, v.y), Vector3.up, v / uvScale);

            float bestArea = -1f;
            Vector2 inside = verts[0];
            for (int i = 0; i < tris.Count; i += 3)
            {
                // triangles antihoraires en XZ -> inversés pour faire face vers +Y dans Unity
                b.Tri(mat, start + tris[i], start + tris[i + 2], start + tris[i + 1]);
                var p0 = verts[tris[i]]; var p1 = verts[tris[i + 1]]; var p2 = verts[tris[i + 2]];
                float area = Geo2D.Cross(p1 - p0, p2 - p0);
                if (area > bestArea) { bestArea = area; inside = (p0 + p1 + p2) / 3f; }
            }
            return inside;
        }

        // ------------------------------------------------------------------ Rues

        struct RoadStyle
        {
            public float Width, Y;
            public Material Mat;
        }

        static readonly HashSet<string> Drivable = new HashSet<string>
        {
            "trunk", "trunk_link", "primary", "primary_link", "secondary", "secondary_link", "tertiary", "tertiary_link",
            "unclassified", "residential", "living_street", "busway", "road"
        };

        static RoadStyle? StyleFor(OsmWay w, Mats m)
        {
            string hw = w.Tag("highway");
            if (hw == null) return null;
            if (w.Is("area", "yes") || w.Is("tunnel", "yes") || w.Is("indoor", "yes")) return null;
            if (hw == "elevator" || hw == "proposed" || hw == "construction" || hw == "platform" ||
                hw == "bus_stop" || hw == "corridor" || hw == "raceway") return null;

            float width; float y; bool paved = false;
            switch (hw)
            {
                case "trunk": case "primary": width = 10f; y = 0.08f; break;
                case "secondary": width = 8f; y = 0.08f; break;
                case "tertiary": width = 7f; y = 0.08f; break;
                case "trunk_link": case "primary_link": case "secondary_link": case "tertiary_link": width = 6f; y = 0.08f; break;
                case "residential": case "unclassified": case "road": case "busway": width = 6f; y = 0.08f; break;
                case "living_street": width = 5.5f; y = 0.075f; paved = true; break;
                case "pedestrian": width = 6f; y = 0.06f; paved = true; break;
                case "service": width = w.Is("service", "parking_aisle") ? 5f : 4f; y = 0.07f; break;
                case "track": width = 3f; y = 0.055f; break;
                case "steps": width = 2.5f; y = 0.05f; paved = true; break;
                case "cycleway": width = 2f; y = 0.052f; break;
                case "footway": case "path": case "bridleway": width = 2f; y = 0.05f; paved = true; break;
                default: width = 3f; y = 0.055f; break;
            }

            var tagWidth = OsmData.ParseMeters(w.Tag("width"));
            if (tagWidth.HasValue && tagWidth.Value > 1f && tagWidth.Value < 30f) width = tagWidth.Value;
            else if (Drivable.Contains(hw) && OsmData.ParseMeters(w.Tag("lanes")) is float lanes && lanes >= 1f)
                width = Mathf.Max(width, lanes * 3.1f);

            string surface = w.Tag("surface");
            Material mat;
            if (hw == "pedestrian" || hw == "footway" || hw == "steps" || hw == "path")
                mat = surface == "asphalt" ? m.Asphalt : m.Paving;
            else if (surface == "sett" || surface == "cobblestone" || surface == "unhewn_cobblestone" || surface == "paving_stones" || (paved && surface == null))
                mat = m.Sett;
            else
                mat = m.Asphalt;

            return new RoadStyle { Width = width, Y = y, Mat = mat };
        }

        static void BuildRoads(OsmData osm, Mats m, ChunkFn chunk, Stats stats)
        {
            foreach (var w in osm.Ways)
            {
                var s = StyleFor(w, m);
                if (s == null) continue;
                AddRibbon(chunk(LayerRoads, w.Points[0]), s.Value.Mat, w.Points, s.Value.Width, s.Value.Y);
                stats.Roads++;
            }
        }

        static void AddRibbon(MeshBuilder b, Material mat, List<Vector2> raw, float width, float y)
        {
            var pts = new List<Vector2>(raw.Count);
            foreach (var p in raw) if (pts.Count == 0 || (pts[pts.Count - 1] - p).sqrMagnitude > 0.0025f) pts.Add(p);
            if (pts.Count < 2) return;

            float hw = width * 0.5f;
            int n = pts.Count;
            var left = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 dirIn = i > 0 ? (pts[i] - pts[i - 1]).normalized : (pts[1] - pts[0]).normalized;
                Vector2 dirOut = i < n - 1 ? (pts[i + 1] - pts[i]).normalized : dirIn;
                var nIn = new Vector2(-dirIn.y, dirIn.x);
                var nOut = new Vector2(-dirOut.y, dirOut.x);
                var miter = (nIn + nOut);
                if (miter.sqrMagnitude < 1e-6f) miter = nIn; else miter.Normalize();
                float scale = 1f / Mathf.Max(0.5f, Vector2.Dot(miter, nIn));
                left[i] = miter * hw * scale;
            }

            float dist = 0f;
            int prevL = -1, prevR = -1;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) dist += Vector2.Distance(pts[i], pts[i - 1]);
                float v = dist / Mathf.Max(width, 1f);
                var pl = pts[i] + left[i];
                var pr = pts[i] - left[i];
                int l = b.Add(new Vector3(pl.x, y, pl.y), Vector3.up, new Vector2(0f, v));
                int r = b.Add(new Vector3(pr.x, y, pr.y), Vector3.up, new Vector2(1f, v));
                if (prevL >= 0)
                {
                    b.Tri(mat, prevL, l, prevR);
                    b.Tri(mat, prevR, l, r);
                }
                prevL = l; prevR = r;
            }

            // Disques aux extrémités et aux virages serrés pour combler les carrefours
            for (int i = 0; i < n; i++)
            {
                bool cap = i == 0 || i == n - 1;
                if (!cap)
                {
                    var a = (pts[i] - pts[i - 1]).normalized;
                    var c = (pts[i + 1] - pts[i]).normalized;
                    cap = Vector2.Dot(a, c) < 0.87f; // > 30°
                }
                if (cap) AddDisc(b, mat, pts[i], hw, y - 0.002f, width);
            }
        }

        static void AddDisc(MeshBuilder b, Material mat, Vector2 c, float radius, float y, float uvScale)
        {
            const int seg = 12;
            int center = b.Add(new Vector3(c.x, y, c.y), Vector3.up, new Vector2(0.5f, 0f));
            int first = -1, prev = -1;
            for (int k = 0; k < seg; k++)
            {
                float ang = k * Mathf.PI * 2f / seg;
                var p = c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
                int idx = b.Add(new Vector3(p.x, y, p.y), Vector3.up, new Vector2(0.5f + Mathf.Cos(ang) * 0.5f, Mathf.Sin(ang) * radius / uvScale));
                if (prev >= 0) b.Tri(mat, center, idx, prev);
                else first = idx;
                prev = idx;
            }
            b.Tri(mat, center, first, prev);
        }

        // ------------------------------------------------------------------ Bâtiments

        static void BuildBuildings(OsmData osm, IgnData ign, Mats m, ChunkFn chunk, Stats stats)
        {
            foreach (var w in osm.Ways)
            {
                if (!w.Has("building") || w.Is("building", "no") || !w.IsClosed) continue;
                AddBuilding(w, new List<(List<Vector2>, List<List<Vector2>>)> { (w.Points, null) }, ign, m, chunk, stats);
            }
            foreach (var r in osm.Relations)
            {
                if (!r.Has("building") || r.Is("building", "no")) continue;
                AddBuilding(r, GroupRings(r), ign, m, chunk, stats);
            }
        }

        static void AddBuilding(OsmElement e, List<(List<Vector2> outer, List<List<Vector2>> holes)> parts,
            IgnData ign, Mats m, ChunkFn chunk, Stats stats)
        {
            string type = e.Tag("building");
            if (e.Is("location", "underground") || type == "roof" || type == "ruins") return;
            var layerTag = e.Tag("layer");
            if (layerTag != null && layerTag.Trim().StartsWith("-")) return;

            bool religious = type == "church" || type == "cathedral" || type == "chapel" || e.Is("amenity", "place_of_worship");
            var wall = religious ? m.Stone : m.WallFor(e.Id);
            var roof = Hash01(e.Id, 91) < 0.55f ? m.RoofSlate : m.RoofTile;

            foreach (var (outer, holes) in parts)
            {
                var b = chunk(LayerBuildings, outer[0]);
                // Le toit est calculé une première fois à hauteur 0 pour trouver un point intérieur,
                // puis remonté : on mesure d'abord la hauteur.
                var verts = new List<Vector2>();
                var tris = new List<int>();
                if (!Geo2D.Triangulate(outer, holes, verts, tris)) continue;
                Vector2 inside = verts[0];
                float best = -1f;
                for (int i = 0; i < tris.Count; i += 3)
                {
                    var p0 = verts[tris[i]]; var p1 = verts[tris[i + 1]]; var p2 = verts[tris[i + 2]];
                    float a = Geo2D.Cross(p1 - p0, p2 - p0);
                    if (a > best) { best = a; inside = (p0 + p1 + p2) / 3f; }
                }

                float height = HeightFor(e, ign, inside, stats);

                // Toit plat (les toits à pans viendront au jalon rendu)
                int start = b.VertexCount;
                foreach (var v in verts) b.Add(new Vector3(v.x, height, v.y), Vector3.up, v / 4f);
                for (int i = 0; i < tris.Count; i += 3)
                    b.Tri(roof, start + tris[i], start + tris[i + 2], start + tris[i + 1]);

                // Murs : anneau extérieur antihoraire, trous horaires -> normales vers l'extérieur de la matière
                var o = Geo2D.CleanRing(outer);
                if (Geo2D.SignedArea(o) < 0f) o.Reverse();
                AddWalls(b, wall, o, height);
                if (holes != null)
                    foreach (var h in holes)
                    {
                        var hc = Geo2D.CleanRing(h);
                        if (hc.Count < 3) continue;
                        if (Geo2D.SignedArea(hc) > 0f) hc.Reverse();
                        AddWalls(b, wall, hc, height);
                    }
            }
            stats.Buildings++;
        }

        static float HeightFor(OsmElement e, IgnData ign, Vector2 inside, Stats stats)
        {
            var h = OsmData.ParseMeters(e.Tag("height"));
            if (h.HasValue && h.Value > 2f)
            {
                stats.BuildingsOsmHeight++;
                return Mathf.Min(h.Value, 120f);
            }
            var ib = ign.FindAt(inside);
            if (ib != null && ib.Height > 1.5f)
            {
                stats.BuildingsIgn++;
                // Murs jusqu'à la gouttière + une partie du toit, en attendant les toits à pans
                return Mathf.Min(ib.Height + Mathf.Min(ib.RoofHeight, 8f) * 0.4f, 120f);
            }
            var levels = OsmData.ParseMeters(e.Tag("building:levels"));
            if (levels.HasValue && levels.Value > 0f) return levels.Value * 3.2f + 1f;
            string type = e.Tag("building");
            if (type == "church" || type == "cathedral") return 20f;
            if (type == "garage" || type == "shed" || type == "kiosk") return 3f;
            return 10f;
        }

        static void AddWalls(MeshBuilder b, Material mat, List<Vector2> ring, float height)
        {
            float u = 0f;
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                var p0 = ring[i];
                var p1 = ring[(i + 1) % n];
                var d = p1 - p0;
                float len = d.magnitude;
                if (len < 1e-3f) continue;
                var normal = new Vector3(d.y, 0f, -d.x) / len;
                float u1 = u + len / 4f;
                float v1 = height / 3f;
                int bl = b.Add(new Vector3(p0.x, 0f, p0.y), normal, new Vector2(u, 0f));
                int br = b.Add(new Vector3(p1.x, 0f, p1.y), normal, new Vector2(u1, 0f));
                int tl = b.Add(new Vector3(p0.x, height, p0.y), normal, new Vector2(u, v1));
                int tr = b.Add(new Vector3(p1.x, height, p1.y), normal, new Vector2(u1, v1));
                b.Tri(mat, bl, tl, tr);
                b.Tri(mat, bl, tr, br);
                u = u1;
            }
        }

        // ------------------------------------------------------------------ Arbres

        static Mesh trunkMesh, crownMesh;

        static void BuildTrees(OsmData osm, Mats m, ChunkFn chunk, Stats stats)
        {
            if (trunkMesh == null) trunkMesh = ProceduralShapes.Cylinder(8, 1f, 1f);
            if (crownMesh == null) crownMesh = ProceduralShapes.Sphere(10, 7, 1f);

            void Tree(Vector2 p, long seed)
            {
                float h = Mathf.Lerp(7f, 12f, Hash01(seed, 3));
                float crownR = Mathf.Lerp(2.0f, 3.2f, Hash01(seed, 5));
                float trunkH = h - crownR * 1.4f;
                var pos = new Vector3(p.x, 0f, p.y);
                chunk(LayerTrunks, p).Append(trunkMesh, Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(0.18f, trunkH + 0.5f, 0.18f)), m.Trunk);
                var rot = Quaternion.Euler(0f, Hash01(seed, 7) * 360f, 0f);
                chunk(LayerLeaves, p).Append(crownMesh,
                    Matrix4x4.TRS(pos + Vector3.up * (h - crownR), rot, new Vector3(crownR, crownR * 1.15f, crownR)), m.Leaves);
                stats.Trees++;
            }

            foreach (var n in osm.Nodes)
                if (n.Is("natural", "tree")) Tree(n.Pos, n.Id);

            foreach (var w in osm.Ways)
            {
                if (!w.Is("natural", "tree_row")) continue;
                const float spacing = 9f;
                float next = 0f, travelled = 0f;
                for (int i = 1; i < w.Points.Count; i++)
                {
                    var a = w.Points[i - 1]; var b = w.Points[i];
                    float len = Vector2.Distance(a, b);
                    while (next <= travelled + len && len > 0f)
                    {
                        Tree(Vector2.Lerp(a, b, (next - travelled) / len), w.Id * 1000 + (long)next);
                        next += spacing;
                    }
                    travelled += len;
                }
            }
        }

        // ------------------------------------------------------------------ Sortie

        static void EmitChunks(Transform root, Dictionary<(string layer, Vector2Int cell), MeshBuilder> chunks)
        {
            var parents = new Dictionary<string, Transform>();
            foreach (var kv in chunks)
            {
                if (kv.Value.IsEmpty) continue;
                var (layer, cell) = kv.Key;
                if (!parents.TryGetValue(layer, out var parent))
                {
                    parent = new GameObject(layer).transform;
                    parent.SetParent(root, false);
                    parents[layer] = parent;
                }

                string safe = layer.Replace(' ', '_').Replace("'", "");
                var mesh = GeneratedAssets.Save(kv.Value.Build($"{safe}_{cell.x}_{cell.y}", out var mats));
                var go = new GameObject($"{layer} {cell.x},{cell.y}");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                if (NoShadowLayers.Contains(layer)) mr.shadowCastingMode = ShadowCastingMode.Off;
                if (CollisionLayers.Contains(layer)) go.AddComponent<MeshCollider>().sharedMesh = mesh;
                GameObjectUtility.SetStaticEditorFlags(go,
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }
        }

        static SpawnPose FindSpawn(OsmData osm)
        {
            float best = float.MaxValue;
            Vector2 pos = Vector2.zero, dir = Vector2.up;
            foreach (var w in osm.Ways)
            {
                string hw = w.Tag("highway");
                if (hw == null || !Drivable.Contains(hw) || w.Is("area", "yes")) continue;
                for (int i = 1; i < w.Points.Count; i++)
                {
                    var a = w.Points[i - 1]; var b = w.Points[i];
                    var ab = b - a;
                    float len2 = ab.sqrMagnitude;
                    if (len2 < 4f) continue;
                    float t = Mathf.Clamp(Vector2.Dot(-a, ab) / len2, 0.2f, 0.8f);
                    var p = a + ab * t;
                    float d = p.sqrMagnitude;
                    if (d < best) { best = d; pos = p; dir = ab.normalized; }
                }
            }
            return new SpawnPose
            {
                Position = new Vector3(pos.x, RoadLevel + 0.1f, pos.y),
                Rotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y), Vector3.up),
            };
        }

        static float Hash01(long id, int salt)
        {
            unchecked
            {
                ulong x = (ulong)id * 0x9E3779B97F4A7C15UL + (ulong)salt * 0xBF58476D1CE4E5B9UL;
                x ^= x >> 31; x *= 0x94D049BB133111EBUL; x ^= x >> 29;
                return (x & 0xFFFFFF) / (float)0x1000000;
            }
        }
    }
}
