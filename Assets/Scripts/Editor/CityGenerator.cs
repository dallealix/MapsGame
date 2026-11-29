using System;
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

    /// <summary>Résultat de la génération, utilisé pour câbler la scène (éclairage, missions).</summary>
    public class CityResult
    {
        public SpawnPose Spawn;
        public List<Vector3> LampPositions = new List<Vector3>();
        public List<MissionPlace> Places = new List<MissionPlace>();
        public List<Material> WindowMaterials = new List<Material>();
        public Material LampMaterial;
        public CityGenerator.Stats Stats = new CityGenerator.Stats();
    }

    /// <summary>
    /// Génère le Vieux-Lille à partir des données OSM (rues, bâtiments, sols, arbres, lampadaires)
    /// et des hauteurs IGN (gouttière et faîtage). Les maillages sont regroupés par tuiles de 250 m.
    /// </summary>
    public static class CityGenerator
    {
        public const string OsmFile = "vieux_lille_osm.json";
        public const string IgnFile = "ign_batiments.json";

        const float ChunkSize = 250f;
        public const float RoadLevel = 0.08f; // niveau du sol physique (dessus du collider)
        const float PassageClearance = 3.4f;

        const string LayerGround = "Sol";
        const string LayerAreas = "Places et sols";
        const string LayerGreen = "Espaces verts";
        const string LayerWater = "Eau";
        const string LayerRoads = "Rues";
        const string LayerMarkings = "Marquage";
        const string LayerBuildings = "Batiments";
        const string LayerTrunks = "Arbres troncs";
        const string LayerLeaves = "Arbres feuillages";
        const string LayerLamps = "Lampadaires";

        static readonly HashSet<string> CollisionLayers = new HashSet<string> { LayerBuildings, LayerTrunks, LayerLamps };
        static readonly HashSet<string> NoShadowLayers = new HashSet<string> { LayerGround, LayerAreas, LayerGreen, LayerWater, LayerRoads, LayerMarkings };

        /// <summary>Lieux connus du Vieux-Lille (nom OSM → nom affiché).</summary>
        static readonly (string osm, string label)[] Landmarks =
        {
            ("Vieille Bourse", "Vieille Bourse"),
            ("Opéra de Lille", "Opéra de Lille"),
            ("Cathédrale Notre-Dame de la Treille", "Cathédrale de la Treille"),
            ("Musée de l'hospice comtesse", "Hospice Comtesse"),
            ("Place Louise de Bettignies", "Place Louise-de-Bettignies"),
            ("Place aux Oignons", "Place aux Oignons"),
            ("Place du Concert", "Place du Concert"),
            ("Porte de Gand", "Porte de Gand"),
            ("Porte de Roubaix", "Porte de Roubaix"),
            ("Palais Rihour", "Palais Rihour"),
            ("Théâtre du Nord", "Théâtre du Nord"),
            ("Église Saint-Maurice", "Église Saint-Maurice"),
            ("Église Sainte-Catherine", "Église Sainte-Catherine"),
            ("Chambre de Commerce et d'Industrie", "Beffroi de la CCI"),
            ("Hospice général", "Hospice général"),
        };

        class Mats
        {
            public Material Ground, Asphalt, Sett, Paving, Grass, Water, Trunk, Leaves, Marking, LampPole, LampLight;
            public Material[] Walls;
            public float[] WallWeight;
            public Material RoofSlate, RoofTile, Stone, Soffit;

            public Mats(bool regenerateTextures)
            {
                TextureFactory.Set T(string n, Func<TextureFactory.Set> make)
                {
                    var a = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFactory.Folder}/{n}_A.png");
                    if (a != null && !regenerateTextures)
                        return new TextureFactory.Set
                        {
                            Albedo = a,
                            Normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFactory.Folder}/{n}_N.png"),
                            Emission = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFactory.Folder}/{n}_E.png"),
                        };
                    return make();
                }

                void Step(string what, float p) => EditorUtility.DisplayProgressBar("Vieux-Lille", "Textures : " + what, p);
                Step("trottoirs", 0.02f);
                Ground = MaterialLibrary.Textured("Sol_Trottoir", T("Sol_Trottoir", () => TextureFactory.Ground("Sol_Trottoir", TextureFactory.Surface.SmallSlabs, new Color(0.56f, 0.54f, 0.51f), 11)), 0.6f);
                Step("asphalte", 0.04f);
                Asphalt = MaterialLibrary.Textured("Route_Asphalte", T("Route_Asphalte", () => TextureFactory.Ground("Route_Asphalte", TextureFactory.Surface.Asphalt, new Color(0.22f, 0.22f, 0.23f), 12)), 0.5f);
                Step("pavés", 0.06f);
                Sett = MaterialLibrary.Textured("Route_Paves", T("Route_Paves", () => TextureFactory.Ground("Route_Paves", TextureFactory.Surface.Sett, new Color(0.42f, 0.39f, 0.36f), 13)), 0.7f);
                Step("dalles", 0.08f);
                Paving = MaterialLibrary.Textured("Pietons_Dalles", T("Pietons_Dalles", () => TextureFactory.Ground("Pietons_Dalles", TextureFactory.Surface.Slabs, new Color(0.66f, 0.62f, 0.56f), 14)), 0.6f);
                Step("pelouse", 0.1f);
                Grass = MaterialLibrary.Textured("Pelouse", T("Pelouse", () => TextureFactory.Ground("Pelouse", TextureFactory.Surface.Grass, new Color(0.26f, 0.40f, 0.16f), 15)), 0.3f);
                Step("eau", 0.12f);
                Water = MaterialLibrary.Textured("Eau_Canal", T("Eau_Canal", () => TextureFactory.Ground("Eau_Canal", TextureFactory.Surface.Water, new Color(0.10f, 0.19f, 0.21f), 16)), 0.95f, 0.6f);
                Step("ardoises", 0.14f);
                RoofSlate = MaterialLibrary.Textured("Toit_Ardoise", T("Toit_Ardoise", () => TextureFactory.Ground("Toit_Ardoise", TextureFactory.Surface.Slate, new Color(0.27f, 0.28f, 0.31f), 17)), 0.8f);
                Step("tuiles", 0.16f);
                RoofTile = MaterialLibrary.Textured("Toit_Tuiles", T("Toit_Tuiles", () => TextureFactory.Ground("Toit_Tuiles", TextureFactory.Surface.RoofTiles, new Color(0.55f, 0.30f, 0.21f), 18)), 0.6f);

                Step("façades en brique", 0.18f);
                var brickRed = MaterialLibrary.Textured("Facade_BriqueRouge", T("Facade_BriqueRouge", () => TextureFactory.Facade("Facade_BriqueRouge", TextureFactory.Wall.Brick, new Color(0.58f, 0.29f, 0.21f), 21)), 1f);
                var brickDark = MaterialLibrary.Textured("Facade_BriqueSombre", T("Facade_BriqueSombre", () => TextureFactory.Facade("Facade_BriqueSombre", TextureFactory.Wall.Brick, new Color(0.43f, 0.23f, 0.18f), 22)), 1f);
                Step("façades enduites", 0.22f);
                var cream = MaterialLibrary.Textured("Facade_Creme", T("Facade_Creme", () => TextureFactory.Facade("Facade_Creme", TextureFactory.Wall.Plaster, new Color(0.86f, 0.81f, 0.70f), 23)), 1f);
                var ochre = MaterialLibrary.Textured("Facade_Ocre", T("Facade_Ocre", () => TextureFactory.Facade("Facade_Ocre", TextureFactory.Wall.Plaster, new Color(0.80f, 0.62f, 0.40f), 24)), 1f);
                Step("façades en pierre", 0.26f);
                Stone = MaterialLibrary.Textured("Facade_Pierre", T("Facade_Pierre", () => TextureFactory.Facade("Facade_Pierre", TextureFactory.Wall.Stone, new Color(0.74f, 0.70f, 0.62f), 25)), 1f);
                Walls = new[] { brickRed, brickDark, cream, ochre, Stone };
                WallWeight = new[] { 0.38f, 0.17f, 0.18f, 0.14f, 0.13f };

                Trunk = MaterialLibrary.Get("Arbre_Tronc", new Color(0.30f, 0.22f, 0.16f), 0.1f);
                Leaves = MaterialLibrary.Get("Arbre_Feuillage", new Color(0.20f, 0.35f, 0.14f), 0.1f);
                Marking = MaterialLibrary.Get("Marquage_Blanc", new Color(0.85f, 0.85f, 0.82f), 0.35f);
                LampPole = MaterialLibrary.Get("Lampadaire_Mat", new Color(0.08f, 0.12f, 0.10f), 0.45f, 0.6f);
                LampLight = MaterialLibrary.Emissive("Lampadaire_Lumiere", new Color(0.9f, 0.88f, 0.8f), Color.black);
                Soffit = MaterialLibrary.Get("Passage_Plafond", new Color(0.35f, 0.33f, 0.30f), 0.1f);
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
            public int Buildings, BuildingsIgn, BuildingsOsmHeight, PitchedRoofs, Passages, Roads, Areas, Trees, Lamps, Places;
            public override string ToString() =>
                $"{Buildings} bâtiments (hauteur IGN : {BuildingsIgn}, OSM : {BuildingsOsmHeight}, toits à pans : {PitchedRoofs}, passages : {Passages}), " +
                $"{Roads} voies, {Areas} surfaces, {Trees} arbres, {Lamps} lampadaires, {Places} lieux de mission";
        }

        delegate MeshBuilder ChunkFn(string layer, Vector2 p);

        public static CityResult Generate(Transform root, bool regenerateTextures = false)
        {
            var result = new CityResult();
            var stats = result.Stats;
            EditorUtility.DisplayProgressBar("Vieux-Lille", "Lecture des données OSM et IGN…", 0.01f);
            try
            {
                var osm = OsmData.Load(GeneratedAssets.DataPath(OsmFile));
                var ign = IgnData.Load(GeneratedAssets.DataPath(IgnFile));

                MaterialLibrary.ClearCache();
                var mats = new Mats(regenerateTextures);
                result.WindowMaterials.AddRange(mats.Walls);
                result.LampMaterial = mats.LampLight;
                GeneratedAssets.Reset();

                var chunks = new Dictionary<(string, Vector2Int), MeshBuilder>();
                MeshBuilder Chunk(string layer, Vector2 p)
                {
                    var key = (layer, Vector2Int.FloorToInt(p / ChunkSize));
                    if (!chunks.TryGetValue(key, out var b)) chunks[key] = b = new MeshBuilder();
                    return b;
                }

                EditorUtility.DisplayProgressBar("Vieux-Lille", "Sols, places et espaces verts…", 0.35f);
                BuildAreas(osm, mats, Chunk, stats);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Rues et marquage…", 0.45f);
                BuildRoads(osm, mats, Chunk, stats);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Bâtiments et toits…", 0.55f);
                var footprints = new FootprintIndex();
                BuildBuildings(osm, ign, mats, Chunk, stats, footprints);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Arbres et lampadaires…", 0.7f);
                BuildTrees(osm, mats, Chunk, stats);
                BuildLamps(osm, mats, Chunk, stats, footprints, result.LampPositions);
                FindPlaces(osm, result.Places);
                stats.Places = result.Places.Count;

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

                result.Spawn = FindSpawn(osm);
                return result;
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
            AddPolygon(b, mats.Ground, ring, null, 0f, TextureFactory.GroundTile);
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
                return (e.Tag("surface") == "sett" || e.Tag("surface") == "paving_stones" ? m.Sett : m.Asphalt, 0.045f, LayerAreas);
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
                AddPolygon(chunk(c.Value.layer, w.Points[0]), c.Value.mat, w.Points, null, c.Value.y, TextureFactory.GroundTile);
                stats.Areas++;
            }
            foreach (var r in osm.Relations)
            {
                var c = ClassifyArea(r, m);
                if (c == null) continue;
                foreach (var (outer, holes) in GroupRings(r))
                {
                    AddPolygon(chunk(c.Value.layer, outer[0]), c.Value.mat, outer, holes, c.Value.y, TextureFactory.GroundTile);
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

        /// <summary>Polygone horizontal (vers le haut, ou vers le bas si faceDown).</summary>
        static void AddPolygon(MeshBuilder b, Material mat, List<Vector2> outer, List<List<Vector2>> holes, float y, float uvScale, bool faceDown = false)
        {
            var verts = new List<Vector2>();
            var tris = new List<int>();
            if (!Geo2D.Triangulate(outer, holes, verts, tris)) return;

            int start = b.VertexCount;
            var n = faceDown ? Vector3.down : Vector3.up;
            foreach (var v in verts) b.Add(new Vector3(v.x, y, v.y), n, v / uvScale);
            for (int i = 0; i < tris.Count; i += 3)
            {
                // triangles antihoraires en XZ -> inversés pour faire face vers +Y dans Unity
                if (faceDown) b.Tri(mat, start + tris[i], start + tris[i + 1], start + tris[i + 2]);
                else b.Tri(mat, start + tris[i], start + tris[i + 2], start + tris[i + 1]);
            }
        }

        // ------------------------------------------------------------------ Rues

        struct RoadStyle
        {
            public float Width, Y;
            public Material Mat;
            public bool CenterLine;
        }

        static readonly HashSet<string> Drivable = new HashSet<string>
        {
            "trunk", "trunk_link", "primary", "primary_link", "secondary", "secondary_link", "tertiary", "tertiary_link",
            "unclassified", "residential", "living_street", "busway", "road"
        };

        static bool IsPassage(OsmWay w) => w.Has("highway") && (w.Is("tunnel", "building_passage") || w.Is("covered", "yes"));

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

            bool oneway = w.Is("oneway", "yes") || w.Is("oneway", "-1") || w.Is("junction", "roundabout");
            bool centerLine = mat == m.Asphalt && Drivable.Contains(hw) && hw != "living_street" && !oneway && width >= 5.5f;
            return new RoadStyle { Width = width, Y = y, Mat = mat, CenterLine = centerLine };
        }

        static void BuildRoads(OsmData osm, Mats m, ChunkFn chunk, Stats stats)
        {
            foreach (var w in osm.Ways)
            {
                var s = StyleFor(w, m);
                if (s == null) continue;
                AddRibbon(chunk(LayerRoads, w.Points[0]), s.Value.Mat, w.Points, s.Value.Width, s.Value.Y);
                if (s.Value.CenterLine) AddDashes(chunk(LayerMarkings, w.Points[0]), m.Marking, w.Points, s.Value.Y + 0.006f);
                stats.Roads++;
            }
        }

        static List<Vector2> Dedup(List<Vector2> raw)
        {
            var pts = new List<Vector2>(raw.Count);
            foreach (var p in raw) if (pts.Count == 0 || (pts[pts.Count - 1] - p).sqrMagnitude > 0.0025f) pts.Add(p);
            return pts;
        }

        static void AddRibbon(MeshBuilder b, Material mat, List<Vector2> raw, float width, float y)
        {
            var pts = Dedup(raw);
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
                var miter = nIn + nOut;
                if (miter.sqrMagnitude < 1e-6f) miter = nIn; else miter.Normalize();
                float scale = 1f / Mathf.Max(0.5f, Vector2.Dot(miter, nIn));
                left[i] = miter * hw * scale;
            }

            // UV en mètres : la texture garde la même échelle quelle que soit la largeur de la rue
            float tile = TextureFactory.GroundTile;
            float dist = 0f;
            int prevL = -1, prevR = -1;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) dist += Vector2.Distance(pts[i], pts[i - 1]);
                var pl = pts[i] + left[i];
                var pr = pts[i] - left[i];
                int l = b.Add(new Vector3(pl.x, y, pl.y), Vector3.up, new Vector2(0f, dist / tile));
                int r = b.Add(new Vector3(pr.x, y, pr.y), Vector3.up, new Vector2(width / tile, dist / tile));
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
                if (cap) AddDisc(b, mat, pts[i], hw, y - 0.002f);
            }
        }

        static void AddDisc(MeshBuilder b, Material mat, Vector2 c, float radius, float y)
        {
            const int seg = 12;
            float tile = TextureFactory.GroundTile;
            int center = b.Add(new Vector3(c.x, y, c.y), Vector3.up, c / tile);
            int first = -1, prev = -1;
            for (int k = 0; k < seg; k++)
            {
                float ang = k * Mathf.PI * 2f / seg;
                var p = c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
                int idx = b.Add(new Vector3(p.x, y, p.y), Vector3.up, p / tile);
                if (prev >= 0) b.Tri(mat, center, idx, prev);
                else first = idx;
                prev = idx;
            }
            b.Tri(mat, center, first, prev);
        }

        /// <summary>Ligne axiale discontinue : tirets de 3 m, intervalles de 5 m, loin des carrefours.</summary>
        static void AddDashes(MeshBuilder b, Material mat, List<Vector2> raw, float y)
        {
            var pts = Dedup(raw);
            if (pts.Count < 2) return;
            float total = 0f;
            for (int i = 1; i < pts.Count; i++) total += Vector2.Distance(pts[i - 1], pts[i]);
            const float dash = 3f, gap = 5f, halfW = 0.06f, margin = 6f;

            float travelled = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var c = pts[i];
                float len = Vector2.Distance(a, c);
                var dir = (c - a) / len;
                var side = new Vector2(-dir.y, dir.x) * halfW;
                float start = Mathf.Ceil(travelled / (dash + gap)) * (dash + gap);
                for (float s = start; s < travelled + len; s += dash + gap)
                {
                    float s0 = s - travelled, s1 = Mathf.Min(s0 + dash, len);
                    if (s < margin || s + dash > total - margin) continue;
                    var p0 = a + dir * s0; var p1 = a + dir * s1;
                    int v0 = b.Add(new Vector3(p0.x + side.x, y, p0.y + side.y), Vector3.up, Vector2.zero);
                    int v1 = b.Add(new Vector3(p0.x - side.x, y, p0.y - side.y), Vector3.up, Vector2.right);
                    int v2 = b.Add(new Vector3(p1.x + side.x, y, p1.y + side.y), Vector3.up, Vector2.up);
                    int v3 = b.Add(new Vector3(p1.x - side.x, y, p1.y - side.y), Vector3.up, Vector2.one);
                    b.Tri(mat, v0, v2, v1);
                    b.Tri(mat, v1, v2, v3);
                }
                travelled += len;
            }
        }

        // ------------------------------------------------------------------ Bâtiments

        /// <summary>Index spatial des emprises de bâtiments (pour placer les lampadaires hors des murs).</summary>
        class FootprintIndex
        {
            readonly Dictionary<Vector2Int, List<List<Vector2>>> grid = new Dictionary<Vector2Int, List<List<Vector2>>>();
            const float Cell = 40f;

            public void Add(List<Vector2> ring)
            {
                var bounds = Geo2D.BoundsOf(new List<List<Vector2>> { ring });
                var min = Vector2Int.FloorToInt(bounds.min / Cell);
                var max = Vector2Int.FloorToInt(bounds.max / Cell);
                for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                {
                    var k = new Vector2Int(x, y);
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<List<Vector2>>();
                    l.Add(ring);
                }
            }

            public bool Inside(Vector2 p, float margin = 0f)
            {
                if (!grid.TryGetValue(Vector2Int.FloorToInt(p / Cell), out var l)) return false;
                foreach (var r in l)
                {
                    if (Geo2D.PointInPolygon(p, r)) return true;
                    if (margin > 0f)
                        for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
                            if (DistToSegment(p, r[j], r[i]) < margin) return true;
                }
                return false;
            }
        }

        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        static void BuildBuildings(OsmData osm, IgnData ign, Mats m, ChunkFn chunk, Stats stats, FootprintIndex footprints)
        {
            // Points des passages sous bâtiments (rues couvertes) : ces bâtiments sont surélevés
            var passagePoints = new List<Vector2>();
            foreach (var w in osm.Ways)
            {
                if (!IsPassage(w)) continue;
                for (int i = 0; i < w.Points.Count; i++)
                {
                    passagePoints.Add(w.Points[i]);
                    if (i > 0) passagePoints.Add((w.Points[i] + w.Points[i - 1]) * 0.5f);
                }
            }

            foreach (var w in osm.Ways)
            {
                if (!w.Has("building") || w.Is("building", "no") || !w.IsClosed) continue;
                AddBuilding(w, new List<(List<Vector2>, List<List<Vector2>>)> { (w.Points, null) }, ign, m, chunk, stats, footprints, passagePoints);
            }
            foreach (var r in osm.Relations)
            {
                if (!r.Has("building") || r.Is("building", "no")) continue;
                AddBuilding(r, GroupRings(r), ign, m, chunk, stats, footprints, passagePoints);
            }
        }

        static void AddBuilding(OsmElement e, List<(List<Vector2> outer, List<List<Vector2>> holes)> parts,
            IgnData ign, Mats m, ChunkFn chunk, Stats stats, FootprintIndex footprints, List<Vector2> passagePoints)
        {
            string type = e.Tag("building");
            if (e.Is("location", "underground") || type == "roof" || type == "ruins") return;
            var layerTag = e.Tag("layer");
            if (layerTag != null && layerTag.Trim().StartsWith("-")) return;

            bool religious = type == "church" || type == "cathedral" || type == "chapel" || e.Is("amenity", "place_of_worship");
            var wall = religious ? m.Stone : m.WallFor(e.Id);
            var roofMat = religious || Hash01(e.Id, 91) < 0.55f ? m.RoofSlate : m.RoofTile;

            foreach (var (outerRaw, holes) in parts)
            {
                var outer = Geo2D.CleanRing(outerRaw);
                if (outer.Count < 3) continue;
                if (Geo2D.SignedArea(outer) < 0f) outer.Reverse();
                var b = chunk(LayerBuildings, outer[0]);

                var verts = new List<Vector2>();
                var tris = new List<int>();
                if (!Geo2D.Triangulate(outer, holes, verts, tris)) continue;
                footprints.Add(outer);

                Vector2 inside = verts[0];
                float best = -1f;
                for (int i = 0; i < tris.Count; i += 3)
                {
                    var p0 = verts[tris[i]]; var p1 = verts[tris[i + 1]]; var p2 = verts[tris[i + 2]];
                    float a = Geo2D.Cross(p1 - p0, p2 - p0);
                    if (a > best) { best = a; inside = (p0 + p1 + p2) / 3f; }
                }

                var h = HeightFor(e, ign, inside, stats);

                // Passage sous le bâtiment : rez-de-chaussée ouvert
                float baseY = 0f;
                if (h.gutter > PassageClearance + 2.5f)
                {
                    var bounds = Geo2D.BoundsOf(new List<List<Vector2>> { outer });
                    foreach (var p in passagePoints)
                    {
                        if (!bounds.Contains(p) || !Geo2D.PointInPolygon(p, outer)) continue;
                        baseY = PassageClearance;
                        stats.Passages++;
                        break;
                    }
                }

                bool pitched = holes == null || holes.Count == 0
                    ? TryPitchedRoof(b, roofMat, wall, outer, h.gutter, h.roof, baseY)
                    : false;
                if (pitched)
                {
                    stats.PitchedRoofs++;
                }
                else
                {
                    float top = h.gutter + Mathf.Min(h.roof, 8f) * 0.4f;
                    int start = b.VertexCount;
                    foreach (var v in verts) b.Add(new Vector3(v.x, top, v.y), Vector3.up, v / TextureFactory.RoofTile);
                    for (int i = 0; i < tris.Count; i += 3)
                        b.Tri(roofMat, start + tris[i], start + tris[i + 2], start + tris[i + 1]);
                    AddWalls(b, wall, outer, baseY, _ => top);
                    if (holes != null)
                        foreach (var hole in holes)
                        {
                            var hc = Geo2D.CleanRing(hole);
                            if (hc.Count < 3) continue;
                            if (Geo2D.SignedArea(hc) > 0f) hc.Reverse();
                            AddWalls(b, wall, hc, baseY, _ => top);
                        }
                }

                if (baseY > 0f) AddPolygon(b, m.Soffit, outer, holes, baseY, TextureFactory.GroundTile, faceDown: true);
            }
            stats.Buildings++;
        }

        /// <summary>Hauteur à la gouttière et hauteur du toit (gouttière → faîtage).</summary>
        static (float gutter, float roof) HeightFor(OsmElement e, IgnData ign, Vector2 inside, Stats stats)
        {
            var h = OsmData.ParseMeters(e.Tag("height"));
            if (h.HasValue && h.Value > 2f)
            {
                stats.BuildingsOsmHeight++;
                return (Mathf.Min(h.Value, 120f), 0f);
            }
            var ib = ign.FindAt(inside);
            if (ib != null && ib.Height > 1.5f)
            {
                stats.BuildingsIgn++;
                return (Mathf.Min(ib.Height, 110f), Mathf.Min(ib.RoofHeight, 25f));
            }
            var levels = OsmData.ParseMeters(e.Tag("building:levels"));
            if (levels.HasValue && levels.Value > 0f) return (levels.Value * 3.2f + 1f, 3f);
            string type = e.Tag("building");
            if (type == "church" || type == "cathedral") return (18f, 8f);
            if (type == "garage" || type == "shed" || type == "kiosk") return (3f, 0f);
            return (9f, 3f);
        }

        /// <summary>
        /// Toit à deux pans : faîtage selon le grand axe du rectangle englobant orienté
        /// (pignons sur rue, typique des maisons lilloises). Les murs pignons suivent la pente.
        /// </summary>
        static bool TryPitchedRoof(MeshBuilder b, Material roofMat, Material wallMat, List<Vector2> ring,
            float gutter, float roofH, float baseY)
        {
            if (roofH < 1.2f) return false;
            OrientedBox(ring, out var center, out var axis, out float halfLong, out float halfShort);
            if (halfShort < 2f || halfShort > 15f) return false;
            roofH = Mathf.Min(roofH, halfShort * 1.6f, 12f);

            var n = new Vector2(-axis.y, axis.x); // perpendiculaire au faîtage
            float k = roofH / halfShort;
            float D(Vector2 p) => Vector2.Dot(p - center, n);
            float Top(Vector2 p) => gutter + roofH * Mathf.Clamp01(1f - Mathf.Abs(D(p)) / halfShort);

            // Deux pans : chaque moitié du polygone de part et d'autre du faîtage est un plan
            foreach (float sign in new[] { 1f, -1f })
            {
                var half = ClipHalfPlane(ring, center, n * sign);
                var verts = new List<Vector2>();
                var tris = new List<int>();
                if (half.Count < 3 || !Geo2D.Triangulate(half, null, verts, tris)) continue;
                var normal = new Vector3(n.x * sign * k, 1f, n.y * sign * k).normalized;
                float slope = Mathf.Sqrt(1f + k * k);
                int start = b.VertexCount;
                foreach (var v in verts)
                {
                    var uv = new Vector2(Vector2.Dot(v, axis), (halfShort - Mathf.Abs(D(v))) * slope) / TextureFactory.RoofTile;
                    b.Add(new Vector3(v.x, Top(v), v.y), normal, uv);
                }
                for (int i = 0; i < tris.Count; i += 3)
                    b.Tri(roofMat, start + tris[i], start + tris[i + 2], start + tris[i + 1]);
            }

            // Murs : on insère les points où le contour croise le faîtage pour former les pignons
            var walls = new List<Vector2>();
            for (int i = 0; i < ring.Count; i++)
            {
                var p0 = ring[i]; var p1 = ring[(i + 1) % ring.Count];
                walls.Add(p0);
                float d0 = D(p0), d1 = D(p1);
                if (d0 * d1 < 0f) walls.Add(Vector2.Lerp(p0, p1, d0 / (d0 - d1)));
            }
            AddWalls(b, wallMat, walls, baseY, Top);
            return true;
        }

        static void OrientedBox(List<Vector2> ring, out Vector2 center, out Vector2 axisLong, out float halfLong, out float halfShort)
        {
            float bestArea = float.MaxValue;
            center = ring[0]; axisLong = Vector2.right; halfLong = halfShort = 0f;
            for (int i = 0; i < ring.Count; i++)
            {
                var e = ring[(i + 1) % ring.Count] - ring[i];
                if (e.sqrMagnitude < 0.25f) continue;
                var u = e.normalized;
                var v = new Vector2(-u.y, u.x);
                float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
                foreach (var p in ring)
                {
                    float pu = Vector2.Dot(p, u), pv = Vector2.Dot(p, v);
                    minU = Mathf.Min(minU, pu); maxU = Mathf.Max(maxU, pu);
                    minV = Mathf.Min(minV, pv); maxV = Mathf.Max(maxV, pv);
                }
                float area = (maxU - minU) * (maxV - minV);
                if (area >= bestArea) continue;
                bestArea = area;
                center = u * ((minU + maxU) * 0.5f) + v * ((minV + maxV) * 0.5f);
                if (maxU - minU >= maxV - minV) { axisLong = u; halfLong = (maxU - minU) * 0.5f; halfShort = (maxV - minV) * 0.5f; }
                else { axisLong = v; halfLong = (maxV - minV) * 0.5f; halfShort = (maxU - minU) * 0.5f; }
            }
        }

        /// <summary>Découpe de Sutherland-Hodgman : garde la partie où dot(p - c, n) ≥ 0.</summary>
        static List<Vector2> ClipHalfPlane(List<Vector2> poly, Vector2 c, Vector2 n)
        {
            var res = new List<Vector2>();
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                float da = Vector2.Dot(a - c, n), db = Vector2.Dot(b - c, n);
                if (da >= 0f) res.Add(a);
                if ((da >= 0f) != (db >= 0f)) res.Add(Vector2.Lerp(a, b, da / (da - db)));
            }
            return res;
        }

        /// <summary>Murs extrudés de baseY jusqu'à top(p). UV en mètres (tuile de façade 8 m × 6 m, calée sur le sol).</summary>
        static void AddWalls(MeshBuilder b, Material mat, List<Vector2> ring, float baseY, Func<Vector2, float> top)
        {
            float u = 0f;
            int n = ring.Count;
            float tw = TextureFactory.FacadeTileWidth, th = TextureFactory.FacadeTileHeight;
            for (int i = 0; i < n; i++)
            {
                var p0 = ring[i];
                var p1 = ring[(i + 1) % n];
                var d = p1 - p0;
                float len = d.magnitude;
                if (len < 1e-3f) continue;
                var normal = new Vector3(d.y, 0f, -d.x) / len;
                // Démarre chaque mur sur une travée entière pour centrer les fenêtres
                u = Mathf.Round(u * 2f) * 0.5f;
                float u1 = u + len / tw;
                float t0 = top(p0), t1 = top(p1);
                int bl = b.Add(new Vector3(p0.x, baseY, p0.y), normal, new Vector2(u, baseY / th));
                int br = b.Add(new Vector3(p1.x, baseY, p1.y), normal, new Vector2(u1, baseY / th));
                int tl = b.Add(new Vector3(p0.x, t0, p0.y), normal, new Vector2(u, t0 / th));
                int tr = b.Add(new Vector3(p1.x, t1, p1.y), normal, new Vector2(u1, t1 / th));
                b.Tri(mat, bl, tl, tr);
                b.Tri(mat, bl, tr, br);
                u = u1;
            }
        }

        // ------------------------------------------------------------------ Arbres

        static Mesh trunkMesh, crownMesh, poleMesh, lanternMesh;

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
                var leaves = chunk(LayerLeaves, p);
                // Houppier en trois masses pour une silhouette moins régulière
                for (int i = 0; i < 3; i++)
                {
                    float a = (Hash01(seed, 7 + i) + i / 3f) * Mathf.PI * 2f;
                    float r = crownR * Mathf.Lerp(0.6f, 0.85f, Hash01(seed, 11 + i));
                    var off = new Vector3(Mathf.Cos(a), Mathf.Lerp(-0.3f, 0.4f, Hash01(seed, 13 + i)), Mathf.Sin(a)) * crownR * 0.45f;
                    leaves.Append(crownMesh, Matrix4x4.TRS(pos + Vector3.up * (h - crownR) + off,
                        Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), new Vector3(r, r * 1.1f, r)), m.Leaves);
                }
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

        // ------------------------------------------------------------------ Lampadaires

        public const float LampHeight = 5.2f;

        static void BuildLamps(OsmData osm, Mats m, ChunkFn chunk, Stats stats, FootprintIndex footprints, List<Vector3> positions)
        {
            if (poleMesh == null) poleMesh = ProceduralShapes.Cylinder(8, 1f, 1f);
            if (lanternMesh == null) lanternMesh = ProceduralShapes.Cylinder(6, 1f, 1f);
            var placed = new Dictionary<Vector2Int, List<Vector2>>();
            const float spacing = 26f, minDist = 14f;

            bool TooClose(Vector2 p)
            {
                var c = Vector2Int.FloorToInt(p / minDist);
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    if (placed.TryGetValue(c + new Vector2Int(x, y), out var l))
                        foreach (var q in l) if ((q - p).sqrMagnitude < minDist * minDist) return true;
                return false;
            }

            foreach (var w in osm.Ways)
            {
                string hw = w.Tag("highway");
                if (hw == null || IsPassage(w) || w.Is("area", "yes") || w.Is("tunnel", "yes")) continue;
                if (!Drivable.Contains(hw) && hw != "pedestrian") continue;
                var s = StyleFor(w, m);
                if (s == null) continue;
                float offset = s.Value.Width * 0.5f + 0.7f;

                var pts = Dedup(w.Points);
                float next = spacing * 0.5f, travelled = 0f;
                int count = 0;
                for (int i = 1; i < pts.Count; i++)
                {
                    var a = pts[i - 1]; var b = pts[i];
                    float len = Vector2.Distance(a, b);
                    if (len < 1e-3f) continue;
                    var dir = (b - a) / len;
                    var side = new Vector2(-dir.y, dir.x);
                    while (next <= travelled + len)
                    {
                        var c = Vector2.Lerp(a, b, (next - travelled) / len);
                        var p = c + side * (count % 2 == 0 ? offset : -offset);
                        count++;
                        next += spacing;
                        if (footprints.Inside(p, 0.4f) || TooClose(p)) continue;
                        var cell = Vector2Int.FloorToInt(p / minDist);
                        if (!placed.TryGetValue(cell, out var l)) placed[cell] = l = new List<Vector2>();
                        l.Add(p);

                        var pos = new Vector3(p.x, 0f, p.y);
                        chunk(LayerLamps, p).Append(poleMesh, Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(0.08f, LampHeight, 0.08f)), m.LampPole);
                        chunk(LayerLamps, p).Append(poleMesh, Matrix4x4.TRS(pos + Vector3.up * (LampHeight - 0.05f), Quaternion.identity, new Vector3(0.28f, 0.08f, 0.28f)), m.LampPole);
                        chunk(LayerLamps, p).Append(lanternMesh, Matrix4x4.TRS(pos + Vector3.up * (LampHeight - 0.55f), Quaternion.identity, new Vector3(0.22f, 0.5f, 0.22f)), m.LampLight);
                        positions.Add(pos + Vector3.up * (LampHeight - 0.4f));
                        stats.Lamps++;
                    }
                    travelled += len;
                }
            }
        }

        // ------------------------------------------------------------------ Lieux de mission

        static void FindPlaces(OsmData osm, List<MissionPlace> places)
        {
            var roads = new List<OsmWay>();
            foreach (var w in osm.Ways)
            {
                string hw = w.Tag("highway");
                if (hw == null || IsPassage(w) || w.Is("tunnel", "yes") || w.Is("area", "yes")) continue;
                if (Drivable.Contains(hw) || hw == "pedestrian" || hw == "service") roads.Add(w);
            }

            Vector3 Snap(Vector2 target)
            {
                float best = float.MaxValue; Vector2 res = target;
                foreach (var w in roads)
                    for (int i = 1; i < w.Points.Count; i++)
                    {
                        var a = w.Points[i - 1]; var ab = w.Points[i] - a;
                        float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(target - a, ab) / ab.sqrMagnitude);
                        var p = a + ab * t;
                        float d = (p - target).sqrMagnitude;
                        if (d < best) { best = d; res = p; }
                    }
                return new Vector3(res.x, RoadLevel, res.y);
            }

            places.Add(new MissionPlace { name = "Grand'Place", position = Snap(Vector2.zero) });
            foreach (var (osmName, label) in Landmarks)
            {
                List<Vector2> ring = null;
                foreach (var w in osm.Ways) if (w.Tag("name") == osmName && w.Points.Count > 2) { ring = w.Points; break; }
                if (ring == null)
                    foreach (var r in osm.Relations) if (r.Tag("name") == osmName && r.Outers.Count > 0) { ring = r.Outers[0]; break; }
                if (ring == null) continue;
                var c = Vector2.zero;
                foreach (var p in ring) c += p;
                c /= ring.Count;
                var bounds = GeoProjection.LocalBounds;
                if (!bounds.Contains(c)) continue;
                places.Add(new MissionPlace { name = label, position = Snap(c) });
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
