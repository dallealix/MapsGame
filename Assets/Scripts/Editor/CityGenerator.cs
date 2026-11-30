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

    /// <summary>Résultat de la génération, utilisé pour câbler la scène (éclairage, missions, eau).</summary>
    public class CityResult
    {
        public SpawnPose Spawn;
        public List<Vector3> LampPositions = new List<Vector3>();
        public List<Vector3> TunnelLights = new List<Vector3>();
        public List<MissionPlace> Places = new List<MissionPlace>();
        public List<WaterArea> Water = new List<WaterArea>();
        public List<Material> WindowMaterials = new List<Material>();
        public Material LampMaterial;
        public CityGenerator.Stats Stats = new CityGenerator.Stats();
    }

    /// <summary>
    /// Génère le Vieux-Lille à partir des données OSM (rues, ponts, souterrains, bâtiments, sols, arbres,
    /// lampadaires), des hauteurs de bâtiments IGN et du relief IGN RGE ALTI.
    /// Les maillages sont regroupés par tuiles de 250 m.
    /// </summary>
    public static class CityGenerator
    {
        public const string OsmFile = "osm.json";
        public const string IgnFile = "ign_batiments.json";

        const float ChunkSize = 250f;
        public const float RoadLevel = 0.08f; // hauteur du collider du sol au-dessus du relief
        const float PassageClearance = 3.4f;
        const float SurfaceLift = 0.015f;     // marge entre le relief et les revêtements posés dessus

        // Souterrains
        const float TunnelClearance = 3.2f;   // hauteur libre sous plafond
        const float TunnelCover = 3.6f;       // profondeur à partir de laquelle le tunnel est couvert
        const float TunnelMaxDepth = 4.8f;
        const float TunnelRampSlope = 0.14f;  // pente des trémies (14 %)
        const float TunnelWall = 0.4f;
        const float TunnelMouthDepth = 0.35f; // en dessous, l'entrée reste ouverte sur les côtés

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
        public const string LayerBridges = "Ponts";
        const string LayerTunnels = "Souterrains";

        static readonly HashSet<string> CollisionLayers = new HashSet<string> { LayerBuildings, LayerTrunks, LayerLamps, LayerBridges, LayerTunnels };
        static readonly HashSet<string> NoShadowLayers = new HashSet<string> { LayerAreas, LayerGreen, LayerWater, LayerRoads, LayerMarkings };


        class Mats
        {
            public Material Ground, Asphalt, Sett, Paving, Grass, Water, Trunk, Leaves, Marking, LampPole, LampLight;
            public Material Concrete, TunnelLight, DomeStone;
            public Material[] Walls;
            public float[] WallWeight;
            public Material RoofSlate, RoofTile, RoofZinc, Stone, StoneParis, Soffit;
            public float[] RoofWeight, TallWallWeight;
            public Material FlatRoof;
            public Material ReligiousWall;

            public Mats(CityDefinition city, bool regenerateTextures)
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
                Step("façades en pierre de Paris", 0.28f);
                StoneParis = MaterialLibrary.Textured("Facade_PierreParis", T("Facade_PierreParis", () => TextureFactory.Facade("Facade_PierreParis", TextureFactory.Wall.Stone, new Color(0.86f, 0.81f, 0.70f), 26)), 1f);
                Step("zinc", 0.3f);
                RoofZinc = MaterialLibrary.Textured("Toit_Zinc", T("Toit_Zinc", () => TextureFactory.Ground("Toit_Zinc", TextureFactory.Surface.Zinc, new Color(0.56f, 0.59f, 0.62f), 19)), 0.7f);
                Step("façades américaines", 0.32f);
                var glass = MaterialLibrary.Textured("Facade_Verre", T("Facade_Verre", () => TextureFactory.CurtainWall("Facade_Verre", new Color(0.36f, 0.48f, 0.58f), 27)), 1f);
                var stuccoBlue = MaterialLibrary.Textured("Facade_StucBleu", T("Facade_StucBleu", () => TextureFactory.Facade("Facade_StucBleu", TextureFactory.Wall.Plaster, new Color(0.70f, 0.78f, 0.84f), 28)), 1f);
                var stuccoWhite = MaterialLibrary.Textured("Facade_StucBlanc", T("Facade_StucBlanc", () => TextureFactory.Facade("Facade_StucBlanc", TextureFactory.Wall.Plaster, new Color(0.92f, 0.91f, 0.87f), 29)), 1f);
                var brickBrown = MaterialLibrary.Textured("Facade_BriqueBrune", T("Facade_BriqueBrune", () => TextureFactory.Facade("Facade_BriqueBrune", TextureFactory.Wall.Brick, new Color(0.47f, 0.32f, 0.25f), 30)), 1f);
                FlatRoof = MaterialLibrary.Textured("Toit_Plat", T("Toit_Plat", () => TextureFactory.Ground("Toit_Plat", TextureFactory.Surface.Asphalt, new Color(0.46f, 0.46f, 0.45f), 31)), 0.3f);
                Walls = new[] { brickRed, brickDark, cream, ochre, Stone, StoneParis, glass, stuccoBlue, stuccoWhite, brickBrown };
                TallWallWeight = city.TallWallWeights;
                WallWeight = city.WallWeights;
                RoofWeight = city.RoofWeights;
                ReligiousWall = Walls[Mathf.Clamp(city.ReligiousWall, 0, Walls.Length - 1)];

                Trunk = MaterialLibrary.Get("Arbre_Tronc", new Color(0.30f, 0.22f, 0.16f), 0.1f);
                Leaves = MaterialLibrary.Get("Arbre_Feuillage", new Color(0.20f, 0.35f, 0.14f), 0.1f);
                Marking = MaterialLibrary.Get("Marquage_Blanc", new Color(0.85f, 0.85f, 0.82f), 0.35f);
                LampPole = MaterialLibrary.Get("Lampadaire_Mat", new Color(0.08f, 0.12f, 0.10f), 0.45f, 0.6f);
                LampLight = MaterialLibrary.Emissive("Lampadaire_Lumiere", new Color(0.9f, 0.88f, 0.8f), Color.black);
                Soffit = MaterialLibrary.Get("Passage_Plafond", new Color(0.35f, 0.33f, 0.30f), 0.1f);
                Concrete = MaterialLibrary.Get("Beton", new Color(0.55f, 0.54f, 0.52f), 0.15f);
                DomeStone = MaterialLibrary.Get("Dome_Pierre", new Color(0.93f, 0.91f, 0.86f), 0.25f);
                TunnelLight = MaterialLibrary.Emissive("Tunnel_Lumiere", new Color(1f, 0.97f, 0.9f), new Color(1f, 0.93f, 0.8f) * 3f);
            }

            public Material RoofFor(long id)
            {
                float r = Hash01(id, 91), acc = 0f;
                var roofs = new[] { RoofSlate, RoofTile, RoofZinc };
                for (int i = 0; i < roofs.Length; i++)
                {
                    acc += RoofWeight[i];
                    if (r <= acc) return roofs[i];
                }
                return RoofSlate;
            }

            public Material WallFor(long id, float height = 0f)
            {
                var weights = height >= 40f && TallWallWeight != null ? TallWallWeight : WallWeight;
                float r = Hash01(id, 17);
                float acc = 0f;
                for (int i = 0; i < Walls.Length && i < weights.Length; i++)
                {
                    acc += weights[i];
                    if (r <= acc) return Walls[i];
                }
                return Walls[0];
            }
        }

        public class Stats
        {
            public int Buildings, BuildingsIgn, BuildingsOsmHeight, PitchedRoofs, Passages, Roads, Areas, Trees, Lamps, Places;
            public int Bridges, Tunnels, WaterAreas, Underpasses, BuildingParts;
            public float MinHeight = float.MaxValue, MaxHeight = float.MinValue;
            public override string ToString() =>
                $"{Buildings} bâtiments ({BuildingParts} parties de gratte-ciel, hauteur IGN : {BuildingsIgn}, OSM : {BuildingsOsmHeight}, toits à pans : {PitchedRoofs}, passages : {Passages}), " +
                $"{Roads} voies, {Bridges} ponts ({Underpasses} rues creusées dessous), {Tunnels} voies souterraines, {Areas} surfaces, {WaterAreas} plans d'eau, {Trees} arbres, {Lamps} lampadaires, " +
                $"{Places} lieux de mission, relief de {MinHeight:0.0} à {MaxHeight:0.0} m autour de l'origine";
        }

        delegate MeshBuilder ChunkFn(string layer, Vector2 p);

        static Heightmap hm;
        static float H(Vector2 p) => hm.At(p);

        static CityDefinition city;

        public static CityResult Generate(Transform root, CityDefinition cityDef, bool regenerateTextures = false)
        {
            var result = new CityResult();
            var stats = result.Stats;
            EditorUtility.DisplayProgressBar("Vieux-Lille", "Lecture des données OSM et IGN…", 0.01f);
            try
            {
                city = cityDef;
                city.Apply();
                var osm = OsmData.Load(GeneratedAssets.DataPath(city, OsmFile));
                var ign = IgnData.Load(GeneratedAssets.DataPath(city, IgnFile));
                hm = Heightmap.Load(GeneratedAssets.DataPath(city, Heightmap.File));
                if (hm.IsFlat) Debug.LogWarning("[MapsGame] Relief IGN absent : sol plat. Menu MapsGame > Télécharger les données.");

                MaterialLibrary.ClearCache();
                var mats = new Mats(city, regenerateTextures);
                result.WindowMaterials.AddRange(mats.Walls);
                result.LampMaterial = mats.LampLight;
                GeneratedAssets.Reset(city);

                var chunks = new Dictionary<(string, Vector2Int), MeshBuilder>();
                MeshBuilder Chunk(string layer, Vector2 p)
                {
                    var key = (layer, Vector2Int.FloorToInt(p / ChunkSize));
                    if (!chunks.TryGetValue(key, out var b)) chunks[key] = b = new MeshBuilder();
                    return b;
                }

                EditorUtility.DisplayProgressBar("Vieux-Lille", "Ponts : passages en dessous…", 0.28f);
                PlanBridgeCarves(osm, mats, stats);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Souterrains…", 0.3f);
                trench.Clear();
                trenchJoints.Clear();
                var tunnels = PlanTunnels(osm, mats);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Sols, places, eau…", 0.35f);
                BuildAreas(osm, mats, Chunk, stats, result.Water);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Rues et marquage…", 0.42f);
                BuildRoads(osm, mats, Chunk, stats);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Ponts et souterrains…", 0.48f);
                BuildBridges(osm, mats, Chunk, stats);
                BuildTunnels(tunnels, mats, Chunk, stats, result.TunnelLights);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Bâtiments et toits…", 0.55f);
                var footprints = new FootprintIndex();
                BuildBuildings(osm, ign, mats, Chunk, stats, footprints);
                EditorUtility.DisplayProgressBar("Vieux-Lille", "Arbres et lampadaires…", 0.7f);
                BuildTrees(osm, mats, Chunk, stats);
                BuildLamps(osm, mats, Chunk, stats, footprints, result.LampPositions);
                FindPlaces(osm, result.Places);
                stats.Places = result.Places.Count;

                EditorUtility.DisplayProgressBar("Vieux-Lille", "Relief et enregistrement des maillages…", 0.85f);
                AssetDatabase.StartAssetEditing();
                try
                {
                    BuildTerrain(root, mats, stats);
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

        // ------------------------------------------------------------------ Outils géométriques

        static List<Vector2> Dedup(List<Vector2> raw)
        {
            var pts = new List<Vector2>(raw.Count);
            foreach (var p in raw) if (pts.Count == 0 || (pts[pts.Count - 1] - p).sqrMagnitude > 0.0025f) pts.Add(p);
            return pts;
        }

        /// <summary>Ajoute des points pour qu'aucun segment ne dépasse maxSeg (pour épouser le relief).</summary>
        static List<Vector2> Densify(List<Vector2> pts, float maxSeg)
        {
            var res = new List<Vector2>(pts.Count * 2);
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0)
                {
                    var a = pts[i - 1]; var b = pts[i];
                    int n = Mathf.CeilToInt(Vector2.Distance(a, b) / maxSeg);
                    for (int k = 1; k < n; k++) res.Add(Vector2.Lerp(a, b, k / (float)n));
                }
                res.Add(pts[i]);
            }
            return res;
        }

        /// <summary>Vecteurs « à gauche » de la ligne, allongés aux angles (onglet) pour garder une largeur constante.</summary>
        static Vector2[] MiterDirs(List<Vector2> pts)
        {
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
                left[i] = miter / Mathf.Max(0.5f, Vector2.Dot(miter, nIn));
            }
            return left;
        }

        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Quadrilatère p0-p1-p2-p3 (dans l'ordre du contour), orienté pour faire face à « facing ».</summary>
        static void Quad(MeshBuilder b, Material m, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 facing, float uvScale = 4f)
        {
            var n = facing.normalized;
            var cross = Vector3.Cross(p1 - p0, p2 - p0);
            // UV : projection sur le plan du quad
            var t = (p1 - p0).sqrMagnitude > 1e-6f ? (p1 - p0).normalized : Vector3.right;
            var bt = Vector3.Cross(n, t);
            Vector2 UV(Vector3 p) => new Vector2(Vector3.Dot(p, t), Vector3.Dot(p, bt)) / uvScale;
            int i0 = b.Add(p0, n, UV(p0)), i1 = b.Add(p1, n, UV(p1)), i2 = b.Add(p2, n, UV(p2)), i3 = b.Add(p3, n, UV(p3));
            if (Vector3.Dot(cross, n) >= 0f) { b.Tri(m, i0, i1, i2); b.Tri(m, i0, i2, i3); }
            else { b.Tri(m, i0, i2, i1); b.Tri(m, i0, i3, i2); }
        }

        static void Box(MeshBuilder b, Material m, Vector3 center, Vector3 size, float yawDeg)
        {
            var rot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 C(float x, float y, float z) => center + rot * new Vector3(x * size.x * 0.5f, y * size.y * 0.5f, z * size.z * 0.5f);
            var r = rot * Vector3.right; var u = Vector3.up; var f = rot * Vector3.forward;
            Quad(b, m, C(1, -1, -1), C(1, -1, 1), C(1, 1, 1), C(1, 1, -1), r);
            Quad(b, m, C(-1, -1, -1), C(-1, 1, -1), C(-1, 1, 1), C(-1, -1, 1), -r);
            Quad(b, m, C(-1, 1, -1), C(1, 1, -1), C(1, 1, 1), C(-1, 1, 1), u);
            Quad(b, m, C(-1, -1, -1), C(-1, -1, 1), C(1, -1, 1), C(1, -1, -1), -u);
            Quad(b, m, C(-1, -1, 1), C(-1, 1, 1), C(1, 1, 1), C(1, -1, 1), f);
            Quad(b, m, C(-1, -1, -1), C(1, -1, -1), C(1, 1, -1), C(-1, 1, -1), -f);
        }

        /// <summary>Découpe récursive des grands triangles (bissection du plus grand côté) pour épouser le relief.</summary>
        static void Subdivide(List<Vector2> v, List<int> t, float maxEdge)
        {
            var cache = new Dictionary<long, int>();
            float max2 = maxEdge * maxEdge;
            int Mid(int a, int b)
            {
                long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (!cache.TryGetValue(k, out var m)) { m = v.Count; v.Add((v[a] + v[b]) * 0.5f); cache[k] = m; }
                return m;
            }
            var stack = new List<int>(t);
            t.Clear();
            int guard = 0;
            while (stack.Count >= 3 && guard++ < 4_000_000)
            {
                int c = stack[stack.Count - 1], bb = stack[stack.Count - 2], a = stack[stack.Count - 3];
                stack.RemoveRange(stack.Count - 3, 3);
                float ab = (v[a] - v[bb]).sqrMagnitude, bc = (v[bb] - v[c]).sqrMagnitude, ca = (v[c] - v[a]).sqrMagnitude;
                float m = Mathf.Max(ab, Mathf.Max(bc, ca));
                if (m <= max2) { t.Add(a); t.Add(bb); t.Add(c); continue; }
                if (m == ab) { int x = Mid(a, bb); stack.AddRange(new[] { a, x, c, x, bb, c }); }
                else if (m == bc) { int x = Mid(bb, c); stack.AddRange(new[] { a, bb, x, a, x, c }); }
                else { int x = Mid(c, a); stack.AddRange(new[] { a, bb, x, x, bb, c }); }
            }
        }

        // ------------------------------------------------------------------ Trémies (zones où le sol est ouvert)

        static readonly List<(Vector2 a, Vector2 b, float r)> trench = new List<(Vector2, Vector2, float)>();
        static readonly List<(Vector2 c, float r)> trenchJoints = new List<(Vector2, float)>();
        static Rect trenchBounds;

        static void AddTrench(Vector2 a, Vector2 b, float r)
        {
            var seg = Rect.MinMaxRect(Mathf.Min(a.x, b.x) - r, Mathf.Min(a.y, b.y) - r, Mathf.Max(a.x, b.x) + r, Mathf.Max(a.y, b.y) + r);
            trenchBounds = trench.Count == 0 ? seg : Rect.MinMaxRect(Mathf.Min(trenchBounds.xMin, seg.xMin), Mathf.Min(trenchBounds.yMin, seg.yMin),
                Mathf.Max(trenchBounds.xMax, seg.xMax), Mathf.Max(trenchBounds.yMax, seg.yMax));
            trench.Add((a, b, r));
        }

        /// <summary>Le point est-il dans une trémie ouverte (avec une marge « extra » pour la recherche de voisinage) ?</summary>
        static bool InTrench(Vector2 p, float extra = 0f)
        {
            if (trench.Count == 0) return false;
            if (p.x < trenchBounds.xMin - extra || p.x > trenchBounds.xMax + extra ||
                p.y < trenchBounds.yMin - extra || p.y > trenchBounds.yMax + extra) return false;
            foreach (var s in trench)
            {
                var ab = s.b - s.a;
                float len2 = ab.sqrMagnitude;
                if (len2 < 1e-6f) continue;
                float len = Mathf.Sqrt(len2);
                float t = Vector2.Dot(p - s.a, ab) / len2;
                float te = extra / len;
                if (t < -te || t > 1f + te) continue; // couloir rectangulaire : rien ne dépasse au-delà de l'entrée
                if (Vector2.Distance(p, s.a + ab * Mathf.Clamp01(t)) < s.r + extra) return true;
            }
            foreach (var j in trenchJoints) if ((p - j.c).sqrMagnitude < (j.r + extra) * (j.r + extra)) return true;
            return false;
        }

        // ------------------------------------------------------------------ Relief

        static void BuildTerrain(Transform root, Mats mats, Stats stats)
        {
            var r = GeoProjection.LocalBounds;
            const float margin = 400f, cell = 4f;
            const int block = 62; // ~250 m par tuile
            var min = r.min - Vector2.one * margin;
            var max = r.max + Vector2.one * margin;
            int nx = Mathf.CeilToInt((max.x - min.x) / cell), nz = Mathf.CeilToInt((max.y - min.y) / cell);

            var parent = new GameObject(LayerGround).transform;
            parent.SetParent(root, false);

            for (int bx = 0; bx * block < nx; bx++)
            for (int bz = 0; bz * block < nz; bz++)
            {
                int i0 = bx * block, j0 = bz * block;
                int i1 = Mathf.Min(nx, i0 + block), j1 = Mathf.Min(nz, j0 + block);
                int w = i1 - i0 + 1;
                var b = new MeshBuilder();
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var p = min + new Vector2(i * cell, j * cell);
                    float h = H(p);
                    if (r.Contains(p)) { stats.MinHeight = Mathf.Min(stats.MinHeight, h); stats.MaxHeight = Mathf.Max(stats.MaxHeight, h); }
                    float dx = H(p + Vector2.right * cell) - H(p - Vector2.right * cell);
                    float dz = H(p + Vector2.up * cell) - H(p - Vector2.up * cell);
                    var n = new Vector3(-dx, 2f * cell, -dz).normalized;
                    b.Add(new Vector3(p.x, h, p.y), n, p / TextureFactory.GroundTile);
                }
                for (int j = j0; j < j1; j++)
                for (int i = i0; i < i1; i++)
                {
                    var c = min + new Vector2((i + 0.5f) * cell, (j + 0.5f) * cell);
                    if (InTrench(c, cell) || hm.NearCarve(c, cell))
                    {
                        // Près d'une trémie : maillage fin (50 cm) pour découper le sol au ras des murs
                        AddFineCell(b, mats.Ground, min + new Vector2(i * cell, j * cell), cell, 8);
                        continue;
                    }
                    int v00 = (j - j0) * w + (i - i0), v10 = v00 + 1, v01 = v00 + w, v11 = v01 + 1;
                    b.Tri(mats.Ground, v00, v01, v10);
                    b.Tri(mats.Ground, v10, v01, v11);
                }
                var mesh = GeneratedAssets.Save(b.Build($"Sol_{bx}_{bz}", out var m));
                var go = new GameObject($"Sol {bx},{bz}");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = m;
                mr.shadowCastingMode = ShadowCastingMode.On; // le sol fait de l'ombre dans les souterrains
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                // Collider légèrement au-dessus du relief, au niveau des chaussées
                var col = new GameObject("Collider");
                col.transform.SetParent(go.transform, false);
                col.transform.localPosition = new Vector3(0f, RoadLevel, 0f);
                col.AddComponent<MeshCollider>().sharedMesh = mesh;
                GameObjectUtility.SetStaticEditorFlags(col, StaticEditorFlags.BatchingStatic);
            }
        }

        static void AddFineCell(MeshBuilder b, Material mat, Vector2 origin, float cell, int sub)
        {
            float step = cell / sub;
            int w = sub + 1;
            int start = b.VertexCount;
            for (int j = 0; j <= sub; j++)
            for (int i = 0; i <= sub; i++)
            {
                var p = origin + new Vector2(i * step, j * step);
                float dx = H(p + Vector2.right * cell) - H(p - Vector2.right * cell);
                float dz = H(p + Vector2.up * cell) - H(p - Vector2.up * cell);
                b.Add(new Vector3(p.x, H(p), p.y), new Vector3(-dx, 2f * cell, -dz).normalized, p / TextureFactory.GroundTile);
            }
            for (int j = 0; j < sub; j++)
            for (int i = 0; i < sub; i++)
            {
                if (InTrench(origin + new Vector2((i + 0.5f) * step, (j + 0.5f) * step))) continue;
                int v00 = start + j * w + i, v10 = v00 + 1, v01 = v00 + w, v11 = v01 + 1;
                b.Tri(mat, v00, v01, v10);
                b.Tri(mat, v10, v01, v11);
            }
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
                natural == "grass" || natural == "scrub" || natural == "wood" || natural == "heath" ||
                landuse == "cemetery" || e.Is("amenity", "grave_yard") || landuse == "vineyard")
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

        static void BuildAreas(OsmData osm, Mats m, ChunkFn chunk, Stats stats, List<WaterArea> water)
        {
            void Area((Material mat, float y, string layer) c, List<Vector2> outer, List<List<Vector2>> holes)
            {
                float y = c.y + SurfaceLift;
                AddPolygon(chunk(c.layer, outer[0]), c.mat, outer, holes, p => H(p) + y, TextureFactory.GroundTile, 6f, cutTrench: true);
                stats.Areas++;
                if (c.layer == LayerWater)
                {
                    float level = 0f;
                    foreach (var p in outer) level += H(p);
                    level = level / outer.Count + y;
                    water.Add(new WaterArea
                    {
                        points = outer.ToArray(),
                        level = level,
                        bounds = Geo2D.BoundsOf(new List<List<Vector2>> { outer }),
                    });
                    stats.WaterAreas++;
                }
            }

            foreach (var w in osm.Ways)
            {
                if (!w.IsClosed) continue;
                var c = ClassifyArea(w, m);
                if (c != null) Area(c.Value, w.Points, null);
            }
            foreach (var r in osm.Relations)
            {
                var c = ClassifyArea(r, m);
                if (c == null) continue;
                foreach (var (outer, holes) in GroupRings(r)) Area(c.Value, outer, holes);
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

        /// <summary>
        /// Polygone horizontal (vers le haut, ou vers le bas si faceDown). La hauteur de chaque sommet
        /// vient de height(p) ; maxEdge > 0 redécoupe les triangles pour suivre le relief.
        /// </summary>
        static void AddPolygon(MeshBuilder b, Material mat, List<Vector2> outer, List<List<Vector2>> holes,
            Func<Vector2, float> height, float uvScale, float maxEdge = 0f, bool faceDown = false, bool cutTrench = false)
        {
            var verts = new List<Vector2>();
            var tris = new List<int>();
            if (!Geo2D.Triangulate(outer, holes, verts, tris)) return;
            if (maxEdge > 0f) Subdivide(verts, tris, maxEdge);

            int start = b.VertexCount;
            var n = faceDown ? Vector3.down : Vector3.up;
            foreach (var v in verts) b.Add(new Vector3(v.x, height(v), v.y), n, v / uvScale);
            for (int i = 0; i < tris.Count; i += 3)
            {
                if (cutTrench && InTrench((verts[tris[i]] + verts[tris[i + 1]] + verts[tris[i + 2]]) / 3f)) continue;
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

        static int LayerOf(OsmElement e)
        {
            var t = e.Tag("layer");
            return t != null && int.TryParse(t.Trim(), out var l) ? l : 0;
        }

        /// <summary>Voie qui passe sous un bâtiment, au niveau de la rue.</summary>
        static bool IsPassage(OsmWay w) => w.Has("highway") &&
            (w.Is("tunnel", "building_passage") || w.Is("covered", "yes") || (w.Is("tunnel", "yes") && LayerOf(w) >= 0));

        /// <summary>Voie réellement souterraine (trémie, parking souterrain).</summary>
        static bool IsUnderground(OsmWay w) => w.Has("highway") && w.Is("tunnel", "yes") && LayerOf(w) < 0 &&
            (Drivable.Contains(w.Tag("highway")) || w.Is("highway", "service"));

        /// <summary>Couloir piéton souterrain (métro…) : ni dessiné, ni creusé.</summary>
        static bool IsPedestrianUnderground(OsmWay w) => w.Has("highway") && w.Is("tunnel", "yes") && LayerOf(w) < 0 && !IsUnderground(w);

        static bool IsBridge(OsmWay w) => w.Has("highway") && w.Has("bridge") && !w.Is("bridge", "no");

        static RoadStyle? StyleFor(OsmWay w, Mats m)
        {
            string hw = w.Tag("highway");
            if (hw == null) return null;
            if (w.Is("area", "yes") || w.Is("indoor", "yes")) return null;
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
                if (IsBridge(w) || IsUnderground(w) || IsPedestrianUnderground(w)) continue;
                var s = StyleFor(w, m);
                if (s == null) continue;
                var pts = Densify(Dedup(w.Points), 4f);
                if (pts.Count < 2) continue;
                if (w.Is("highway", "steps")) AddBollards(chunk, m, Dedup(w.Points), s.Value.Width);
                float y = s.Value.Y + SurfaceLift;
                AddRibbon(chunk(LayerRoads, pts[0]), s.Value.Mat, pts, s.Value.Width, (i, p) => H(p) + y, caps: true, cutTrench: true);
                if (s.Value.CenterLine) AddDashes(chunk(LayerMarkings, pts[0]), m.Marking, pts, y + 0.006f);
                stats.Roads++;
            }
        }

        /// <summary>Ruban de chaussée ; height(i, p) donne la hauteur du bord au point p (indice i de la ligne).</summary>
        static void AddRibbon(MeshBuilder b, Material mat, List<Vector2> pts, float width, Func<int, Vector2, float> height,
            bool caps, bool cutTrench)
        {
            if (pts.Count < 2) return;
            float hw = width * 0.5f;
            int n = pts.Count;
            var left = MiterDirs(pts);

            // UV en mètres : la texture garde la même échelle quelle que soit la largeur de la rue
            float tile = TextureFactory.GroundTile;
            float dist = 0f;
            int prevL = -1, prevR = -1;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) dist += Vector2.Distance(pts[i], pts[i - 1]);
                var pl = pts[i] + left[i] * hw;
                var pr = pts[i] - left[i] * hw;
                int l = b.Add(new Vector3(pl.x, height(i, pl), pl.y), Vector3.up, new Vector2(0f, dist / tile));
                int r = b.Add(new Vector3(pr.x, height(i, pr), pr.y), Vector3.up, new Vector2(width / tile, dist / tile));
                bool cut = cutTrench && i > 0 && (InTrench((pts[i] + pts[i - 1]) * 0.5f) ||
                    InTrench((pl + pts[i - 1] + left[i - 1] * hw) * 0.5f) || InTrench((pr + pts[i - 1] - left[i - 1] * hw) * 0.5f));
                if (prevL >= 0 && !cut)
                {
                    b.Tri(mat, prevL, l, prevR);
                    b.Tri(mat, prevR, l, r);
                }
                prevL = l; prevR = r;
            }

            if (!caps) return;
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
                if (cap && !(cutTrench && InTrench(pts[i])))
                {
                    int idx = i;
                    AddDisc(b, mat, pts[i], hw, p => height(idx, p) - 0.002f);
                }
            }
        }

        /// <summary>Potelets en travers des deux bouts d'un escalier : les voitures ne peuvent pas l'emprunter.</summary>
        static void AddBollards(ChunkFn chunk, Mats m, List<Vector2> pts, float width)
        {
            if (pts.Count < 2) return;
            if (poleMesh == null) poleMesh = ProceduralShapes.Cylinder(8, 1f, 1f);
            foreach (var (p, q) in new[] { (pts[0], pts[1]), (pts[pts.Count - 1], pts[pts.Count - 2]) })
            {
                var dir = (q - p).normalized;
                var side = new Vector2(-dir.y, dir.x);
                var c = p + dir * 0.6f;
                float half = width * 0.5f + 0.4f;
                for (float o = -half; o <= half + 0.01f; o += 1.1f)
                {
                    var at = c + side * o;
                    var pos = new Vector3(at.x, H(at) - 0.2f, at.y);
                    chunk(LayerLamps, at).Append(poleMesh, Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(0.1f, 1.15f, 0.1f)), m.LampPole);
                }
            }
        }

        static void AddDisc(MeshBuilder b, Material mat, Vector2 c, float radius, Func<Vector2, float> height)
        {
            const int seg = 12;
            float tile = TextureFactory.GroundTile;
            int center = b.Add(new Vector3(c.x, height(c), c.y), Vector3.up, c / tile);
            int first = -1, prev = -1;
            for (int k = 0; k < seg; k++)
            {
                float ang = k * Mathf.PI * 2f / seg;
                var p = c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
                int idx = b.Add(new Vector3(p.x, height(p), p.y), Vector3.up, p / tile);
                if (prev >= 0) b.Tri(mat, center, idx, prev);
                else first = idx;
                prev = idx;
            }
            b.Tri(mat, center, first, prev);
        }

        /// <summary>Ligne axiale discontinue : tirets de 3 m, intervalles de 5 m, loin des carrefours.</summary>
        static void AddDashes(MeshBuilder b, Material mat, List<Vector2> pts, float y)
        {
            float total = 0f;
            for (int i = 1; i < pts.Count; i++) total += Vector2.Distance(pts[i - 1], pts[i]);
            const float dash = 3f, gap = 5f, halfW = 0.06f, margin = 6f;

            float travelled = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var c = pts[i];
                float len = Vector2.Distance(a, c);
                if (len < 1e-3f) continue;
                var dir = (c - a) / len;
                var side = new Vector2(-dir.y, dir.x) * halfW;
                float start = Mathf.Ceil(travelled / (dash + gap)) * (dash + gap);
                for (float s = start; s < travelled + len; s += dash + gap)
                {
                    float s0 = s - travelled, s1 = Mathf.Min(s0 + dash, len);
                    if (s < margin || s + dash > total - margin) continue;
                    var p0 = a + dir * s0; var p1 = a + dir * s1;
                    if (InTrench(p0) || InTrench(p1)) continue;
                    float y0 = H(p0) + y, y1 = H(p1) + y;
                    int v0 = b.Add(new Vector3(p0.x + side.x, y0, p0.y + side.y), Vector3.up, Vector2.zero);
                    int v1 = b.Add(new Vector3(p0.x - side.x, y0, p0.y - side.y), Vector3.up, Vector2.right);
                    int v2 = b.Add(new Vector3(p1.x + side.x, y1, p1.y + side.y), Vector3.up, Vector2.up);
                    int v3 = b.Add(new Vector3(p1.x - side.x, y1, p1.y - side.y), Vector3.up, Vector2.one);
                    b.Tri(mat, v0, v2, v1);
                    b.Tri(mat, v1, v2, v3);
                }
                travelled += len;
            }
        }

        // ------------------------------------------------------------------ Ponts

        static void BuildBridges(OsmData osm, Mats m, ChunkFn chunk, Stats stats)
        {
            const float thick = 0.8f, parapetH = 1.0f, parapetW = 0.3f;
            foreach (var w in osm.Ways)
            {
                if (!IsBridge(w)) continue;
                var s = StyleFor(w, m);
                if (s == null) continue;
                var pts = Densify(Dedup(w.Points), 2f);
                if (pts.Count < 2) continue;
                int n = pts.Count;
                var dist = new float[n];
                for (int i = 1; i < n; i++) dist[i] = dist[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
                float total = Mathf.Max(dist[n - 1], 0.01f);
                var deck = DeckProfile(pts, dist);

                float y = s.Value.Y, hw = s.Value.Width * 0.5f, outer = hw + parapetW;
                var b = chunk(LayerBridges, pts[0]);
                AddRibbon(b, s.Value.Mat, pts, s.Value.Width, (i, p) => deck[i] + y, caps: false, cutTrench: false);

                var left = MiterDirs(pts);
                for (int i = 0; i < n - 1; i++)
                {
                    float topA = deck[i] + y, topB = deck[i + 1] + y;
                    foreach (float side in new[] { 1f, -1f })
                    {
                        Vector3 P(int k, float off, float yy) { var q = pts[k] + left[k] * (side * off); return new Vector3(q.x, yy, q.y); }
                        var outDir = new Vector3(left[i].x, 0f, left[i].y) * side;
                        // Flanc du tablier
                        Quad(b, m.Paving, P(i, outer, topA), P(i + 1, outer, topB), P(i + 1, outer, deck[i + 1] - thick), P(i, outer, deck[i] - thick), outDir);
                        // Parapet : faces intérieure, extérieure et dessus
                        Quad(b, m.Paving, P(i, hw, topA), P(i + 1, hw, topB), P(i + 1, hw, topB + parapetH), P(i, hw, topA + parapetH), -outDir);
                        Quad(b, m.Paving, P(i, outer, topA), P(i + 1, outer, topB), P(i + 1, outer, topB + parapetH), P(i, outer, topA + parapetH), outDir);
                        Quad(b, m.Paving, P(i, hw, topA + parapetH), P(i + 1, hw, topB + parapetH), P(i + 1, outer, topB + parapetH), P(i, outer, topA + parapetH), Vector3.up);
                    }
                    // Dessous du tablier
                    Vector3 U(int k, float side) { var q = pts[k] + left[k] * (side * outer); return new Vector3(q.x, deck[k] - thick, q.y); }
                    Quad(b, m.Paving, U(i, 1f), U(i + 1, 1f), U(i + 1, -1f), U(i, -1f), Vector3.down);
                }
                // Extrémités des parapets
                foreach (int k in new[] { 0, n - 1 })
                foreach (float side in new[] { 1f, -1f })
                {
                    var dir = k == 0 ? pts[1] - pts[0] : pts[n - 1] - pts[n - 2];
                    var c = pts[k] + left[k] * (side * (hw + parapetW * 0.5f));
                    Box(b, m.Paving, new Vector3(c.x, deck[k] + y + parapetH * 0.5f + 0.1f, c.y), new Vector3(parapetW + 0.1f, parapetH + 0.2f, 0.5f),
                        Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
                }
                // Piles pour les ponts qui franchissent un creux
                if (total > 15f)
                {
                    for (float d = 10f; d < total - 5f; d += 12f)
                    {
                        int k = 0;
                        while (k < n - 1 && dist[k] < d) k++;
                        float gapH = deck[k] - thick - H(pts[k]);
                        if (gapH < 1.5f || OverUnderpass(pts[k])) continue;
                        var dir = pts[Mathf.Min(k + 1, n - 1)] - pts[Mathf.Max(k - 1, 0)];
                        float height = gapH + 0.6f;
                        Box(b, m.Paving, new Vector3(pts[k].x, deck[k] - thick - height * 0.5f, pts[k].y),
                            new Vector3(s.Value.Width * 0.8f, height, 1.2f), Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
                    }
                }
                stats.Bridges++;
            }
        }

        // ------------------------------------------------------------------ Passages sous les ponts

        const float BridgeThickness = 0.8f;
        const float UnderpassClearance = 3.3f; // hauteur libre sous les ponts (gabarit réel : 3,5 m)
        static readonly List<(Vector2 a, Vector2 b, float r)> underpasses = new List<(Vector2, Vector2, float)>();

        /// <summary>Tablier rectiligne entre les deux culées (terrain naturel), jamais sous le terrain.</summary>
        static float[] DeckProfile(List<Vector2> pts, float[] dist)
        {
            int n = pts.Count;
            float total = Mathf.Max(dist[n - 1], 0.01f);
            // Culées : niveau de la rue un peu avant le pont (le relief peut plonger au bord d'un ravin)
            var out0 = (pts[0] - pts[1]).normalized; var out1 = (pts[n - 1] - pts[n - 2]).normalized;
            float h0 = Mathf.Max(hm.AtBase(pts[0]), hm.AtBase(pts[0] + out0 * 8f));
            float h1 = Mathf.Max(hm.AtBase(pts[n - 1]), hm.AtBase(pts[n - 1] + out1 * 8f));
            var deck = new float[n];
            for (int i = 0; i < n; i++) deck[i] = Mathf.Max(Mathf.Lerp(h0, h1, dist[i] / total), hm.AtBase(pts[i]));
            return deck;
        }

        static bool SegmentsCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t, out Vector2 x)
        {
            var r = b - a; var q = d - c;
            float den = Geo2D.Cross(r, q);
            t = 0f; x = a;
            if (Mathf.Abs(den) < 1e-6f) return false;
            t = Geo2D.Cross(c - a, q) / den;
            float u = Geo2D.Cross(c - a, r) / den;
            if (t <= 0.001f || t >= 0.999f || u <= 0.001f || u >= 0.999f) return false;
            x = a + r * t;
            return true;
        }

        static bool OverUnderpass(Vector2 p)
        {
            foreach (var u in underpasses) if (DistToSegment(p, u.a, u.b) < u.r) return true;
            return false;
        }

        /// <summary>
        /// Pour chaque rue qui croise un pont par en dessous, on creuse le terrain le long de la rue
        /// pour laisser au moins 3,8 m sous le tablier (rampes à 10 % et talus).
        /// </summary>
        static void PlanBridgeCarves(OsmData osm, Mats m, Stats stats)
        {
            underpasses.Clear();
            var bridges = new List<OsmWay>();
            var surface = new List<OsmWay>();
            foreach (var w in osm.Ways)
            {
                if (!w.Has("highway") || StyleFor(w, m) == null) continue;
                if (IsBridge(w)) bridges.Add(w);
                else if (!IsUnderground(w) && !IsPedestrianUnderground(w)) surface.Add(w);
            }

            foreach (var br in bridges)
            {
                var bpts = Densify(Dedup(br.Points), 2f);
                if (bpts.Count < 2) continue;
                var dist = new float[bpts.Count];
                for (int i = 1; i < bpts.Count; i++) dist[i] = dist[i - 1] + Vector2.Distance(bpts[i - 1], bpts[i]);
                var deck = DeckProfile(bpts, dist);
                float bridgeHalf = StyleFor(br, m).Value.Width * 0.5f + 0.3f;

                // Remblais aux deux bouts : la rue rejoint le tablier sans marche
                int nb = bpts.Count;
                foreach (var (end, next, top) in new[] { (bpts[0], bpts[1], deck[0]), (bpts[nb - 1], bpts[nb - 2], deck[nb - 1]) })
                {
                    var dirOut = (end - next).normalized;
                    var fill = new Heightmap.Fill { A = end, Dir = dirOut, Length = 14f, HalfWidth = bridgeHalf + 1.5f, Fade = 3f, Top = top };
                    var far = end + dirOut * fill.Length;
                    float pad = fill.HalfWidth + fill.Fade;
                    fill.Bounds = Rect.MinMaxRect(Mathf.Min(end.x, far.x) - pad, Mathf.Min(end.y, far.y) - pad, Mathf.Max(end.x, far.x) + pad, Mathf.Max(end.y, far.y) + pad);
                    hm.AddFill(fill);
                }

                foreach (var w in surface)
                {
                    var wp = w.Points;
                    for (int j = 1; j < wp.Count; j++)
                    for (int i = 1; i < bpts.Count; i++)
                    {
                        if (!SegmentsCross(bpts[i - 1], bpts[i], wp[j - 1], wp[j], out float t, out var x)) continue;
                        float deckAt = Mathf.Lerp(deck[i - 1], deck[i], t);
                        float bottom = deckAt - BridgeThickness - UnderpassClearance;
                        var style = StyleFor(w, m).Value;
                        underpasses.Add((wp[j - 1], wp[j], style.Width * 0.5f + 1f));
                        if (hm.AtBase(x) <= bottom) continue; // assez de place naturellement

                        // Ligne de la rue autour du croisement : le tronçon croisé et ses prolongements directs
                        // (tronçons reliés bout à bout, même nom), pas les chaussées parallèles
                        float reach = bridgeHalf + 2f + (hm.AtBase(x) - bottom) / 0.10f + 6f;
                        string name = w.Tag("name");
                        var chain = new List<OsmWay> { w };
                        for (int iter = 0; iter < 4; iter++)
                        {
                            var ends = new HashSet<(int, int)>();
                            foreach (var c in chain) { ends.Add(Key(c.Points[0])); ends.Add(Key(c.Points[c.Points.Count - 1])); }
                            foreach (var o in surface)
                            {
                                if (chain.Contains(o) || o.Tag("name") != name) continue;
                                // relié par une extrémité située dans la zone creusée (sinon c'est une autre chaussée)
                                Vector2? shared = ends.Contains(Key(o.Points[0])) ? o.Points[0]
                                    : ends.Contains(Key(o.Points[o.Points.Count - 1])) ? o.Points[o.Points.Count - 1] : (Vector2?)null;
                                if (shared == null || Vector2.Distance(shared.Value, x) > reach) continue;
                                chain.Add(o);
                            }
                        }
                        var pts = new List<Vector2>();
                        var sArr = new List<float>();
                        foreach (var o in chain)
                            foreach (var p in Densify(Dedup(o.Points), 1f))
                            {
                                float dd = Vector2.Distance(p, x);
                                if (dd > reach) continue;
                                pts.Add(p); sArr.Add(dd);
                            }
                        if (pts.Count == 0) continue;
                        // Le creusement ne doit pas atteindre les culées : les rues qui montent sur le pont restent à niveau
                        float toAbutment = float.MaxValue;
                        foreach (var e in new[] { bpts[0], bpts[bpts.Count - 1] })
                            for (int q = 1; q < pts.Count; q++) toAbutment = Mathf.Min(toAbutment, DistToSegment(e, pts[q - 1], pts[q]));
                        const float fade = 1.2f;
                        float half = Mathf.Max(style.Width * 0.5f + 0.2f, Mathf.Min(style.Width * 0.5f + 0.4f, toAbutment - fade - 1f));
                        var carve = new Heightmap.Carve
                        {
                            Pts = pts.ToArray(),
                            S = sArr.ToArray(),
                            Bottom = bottom,
                            Span = bridgeHalf + 2f,
                            Slope = 0.10f,
                            HalfWidth = half,
                            Fade = fade,
                        };
                        var bb = Geo2D.BoundsOf(new List<List<Vector2>> { pts });
                        float pad = carve.HalfWidth + carve.Fade;
                        carve.Bounds = Rect.MinMaxRect(bb.xMin - pad, bb.yMin - pad, bb.xMax + pad, bb.yMax + pad);
                        hm.AddCarve(carve);
                        stats.Underpasses++;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Souterrains

        class TunnelPlan
        {
            public List<Vector2> Pts;
            public float[] Floor;
            public bool[] Covered;
            public float[] Depth;
            public RoadStyle Style;
            public bool StartDead, EndDead; // extrémité en cul-de-sac (ni entrée, ni jonction)
        }

        static readonly List<Vector2> tunnelJunctions = new List<Vector2>();
        static readonly List<float> tunnelJunctionFloors = new List<float>();

        static (int, int) Key(Vector2 p) => (Mathf.RoundToInt(p.x * 20f), Mathf.RoundToInt(p.y * 20f));

        /// <summary>
        /// Profil des voies souterraines : la profondeur augmente avec la distance aux entrées
        /// (sommets partagés avec une rue de surface), avec des trémies à 14 %.
        /// </summary>
        static List<TunnelPlan> PlanTunnels(OsmData osm, Mats m)
        {
            var plans = new List<TunnelPlan>();
            var under = new List<OsmWay>();
            var surface = new HashSet<(int, int)>();
            foreach (var w in osm.Ways)
            {
                if (!w.Has("highway")) continue;
                if (IsUnderground(w)) { if (StyleFor(w, m) != null) under.Add(w); }
                else foreach (var p in w.Points) surface.Add(Key(p));
            }
            if (under.Count == 0) return plans;

            // Distance de chaque sommet souterrain à l'entrée la plus proche (Bellman-Ford, petit graphe)
            var uses = new Dictionary<(int, int), int>();
            foreach (var w in under)
                foreach (var p in w.Points) { var k = Key(p); uses[k] = uses.TryGetValue(k, out var c) ? c + 1 : 1; }
            var dist = new Dictionary<(int, int), float>();
            var edges = new List<((int, int) a, (int, int) b, float len)>();
            foreach (var w in under)
                for (int i = 0; i < w.Points.Count; i++)
                {
                    var k = Key(w.Points[i]);
                    if (!dist.ContainsKey(k)) dist[k] = surface.Contains(k) ? 0f : float.PositiveInfinity;
                    if (i > 0) edges.Add((Key(w.Points[i - 1]), k, Vector2.Distance(w.Points[i - 1], w.Points[i])));
                }
            for (bool changed = true; changed;)
            {
                changed = false;
                foreach (var (a, b, len) in edges)
                {
                    if (dist[a] + len < dist[b] - 1e-3f) { dist[b] = dist[a] + len; changed = true; }
                    if (dist[b] + len < dist[a] - 1e-3f) { dist[a] = dist[b] + len; changed = true; }
                }
            }

            foreach (var w in under)
            {
                var style = StyleFor(w, m).Value;
                style.Width = Mathf.Max(style.Width, 5f);
                style.Mat = m.Asphalt;
                var raw = Dedup(w.Points);
                if (raw.Count < 2) continue;
                bool reachable = false;
                foreach (var p in raw) if (!float.IsInfinity(dist[Key(p)])) { reachable = true; break; }
                if (!reachable) continue; // réseau sans entrée : inaccessible, ignoré

                // Virages arrondis (rayon 7 m) : pas d'angle vif où les murs se croiseraient
                var smooth = Fillet(raw, 7f);
                var pts = Densify(smooth, 2f);
                float da = dist[Key(raw[0])], db = dist[Key(raw[raw.Count - 1])];
                float total = 0f;
                for (int i = 1; i < pts.Count; i++) total += Vector2.Distance(pts[i - 1], pts[i]);
                var d = new List<float>();
                float acc = 0f;
                for (int i = 0; i < pts.Count; i++)
                {
                    if (i > 0) acc += Vector2.Distance(pts[i - 1], pts[i]);
                    d.Add(Mathf.Min(da + acc, db + (total - acc)));
                }

                var plan = new TunnelPlan { Pts = pts, Style = style, Floor = new float[pts.Count], Covered = new bool[pts.Count], Depth = new float[pts.Count] };
                var k0 = Key(raw[0]); var k1 = Key(raw[raw.Count - 1]);
                plan.StartDead = dist[k0] > 0f && uses[k0] == 1;
                plan.EndDead = dist[k1] > 0f && uses[k1] == 1;
                bool through = da == 0f && db == 0f && total > 80f;
                float h0 = H(pts[0]), h1 = H(pts[pts.Count - 1]);
                float acc2 = 0f;
                for (int i = 0; i < pts.Count; i++)
                {
                    if (i > 0) acc2 += Vector2.Distance(pts[i - 1], pts[i]);
                    float ramp = H(pts[i]) - Mathf.Min(TunnelMaxDepth, d[i] * TunnelRampSlope);
                    // Tunnel sous une colline (Broadway à San Francisco) : sol rectiligne d'une entrée à l'autre
                    plan.Floor[i] = through ? Mathf.Min(H(pts[i]), Mathf.Lerp(h0, h1, acc2 / total)) : ramp;
                }
                plans.Add(plan);
            }

            // Jonctions souterraines : sol commun et plat autour du carrefour (pas de marche entre deux rampes)
            var junctions = new List<(Vector2 p, float floor)>();
            tunnelJunctions.Clear();
            tunnelJunctionFloors.Clear();
            foreach (var w in under)
                foreach (var p in new[] { w.Points[0], w.Points[w.Points.Count - 1] })
                {
                    var k = Key(p);
                    if (uses[k] < 2 || dist[k] <= 0f || float.IsInfinity(dist[k])) continue;
                    bool known = false;
                    foreach (var j in junctions) if ((j.p - p).sqrMagnitude < 0.01f) known = true;
                    if (!known)
                    {
                        junctions.Add((p, H(p) - Mathf.Min(TunnelMaxDepth, dist[k] * TunnelRampSlope)));
                        tunnelJunctions.Add(p);
                        tunnelJunctionFloors.Add(H(p) - Mathf.Min(TunnelMaxDepth, dist[k] * TunnelRampSlope));
                    }
                }
            foreach (var plan in plans)
            {
                var pts = plan.Pts;
                for (int i = 0; i < pts.Count; i++)
                {
                    foreach (var j in junctions)
                    {
                        float dj = Vector2.Distance(pts[i], j.p);
                        float wgt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(11f, 6f, dj));
                        if (wgt > 0f) plan.Floor[i] = Mathf.Lerp(plan.Floor[i], j.floor, wgt);
                    }
                    plan.Depth[i] = Mathf.Max(0f, H(pts[i]) - plan.Floor[i]);
                    plan.Covered[i] = plan.Depth[i] >= TunnelCover;
                }
                float r = plan.Style.Width * 0.5f + TunnelWall - 0.1f;
                for (int i = 0; i < pts.Count - 1; i++)
                    if (!plan.Covered[i] || !plan.Covered[i + 1])
                    {
                        AddTrench(pts[i], pts[i + 1], r);
                        if (i > 0) trenchJoints.Add((pts[i], r)); // virage : pas de pointe de sol dans la rampe
                    }
            }
            return plans;
        }

        /// <summary>Remplace chaque angle de la ligne par un arc de cercle (rayon limité par la longueur des segments).</summary>
        static List<Vector2> Fillet(List<Vector2> pts, float radius)
        {
            if (pts.Count < 3) return new List<Vector2>(pts);
            var res = new List<Vector2> { pts[0] };
            for (int i = 1; i < pts.Count - 1; i++)
            {
                var v = pts[i];
                var d1 = pts[i - 1] - v; var d2 = pts[i + 1] - v;
                float l1 = d1.magnitude, l2 = d2.magnitude;
                if (l1 < 1e-3f || l2 < 1e-3f) { res.Add(v); continue; }
                d1 /= l1; d2 /= l2;
                float theta = Mathf.Acos(Mathf.Clamp(Vector2.Dot(d1, d2), -1f, 1f)); // angle intérieur
                if (theta > Mathf.PI * 0.97f) { res.Add(v); continue; } // quasi droit
                float tanHalf = Mathf.Tan(theta * 0.5f);
                float t = Mathf.Min(radius / tanHalf, 0.45f * Mathf.Min(l1, l2));
                float r = t * tanHalf;
                var bis = (d1 + d2).normalized;
                var center = v + bis * (r / Mathf.Sin(theta * 0.5f));
                var p1 = v + d1 * t; var p2 = v + d2 * t;
                float a1 = Mathf.Atan2(p1.y - center.y, p1.x - center.x);
                float a2 = Mathf.Atan2(p2.y - center.y, p2.x - center.x);
                float sweep = Mathf.DeltaAngle(a1 * Mathf.Rad2Deg, a2 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                int steps = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(sweep) / (15f * Mathf.Deg2Rad)));
                for (int k = 0; k <= steps; k++)
                {
                    float a = a1 + sweep * k / steps;
                    res.Add(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            }
            res.Add(pts[pts.Count - 1]);
            return res;
        }

        static void BuildTunnels(List<TunnelPlan> plans, Mats m, ChunkFn chunk, Stats stats, List<Vector3> lights)
        {
            const float parapet = 0.7f;
            // Une paroi qui couperait une autre voie souterraine (jonction) n'est pas construite
            bool InOtherTunnel(TunnelPlan self, Vector2 p)
            {
                foreach (var o in plans)
                {
                    if (o == self) continue;
                    float r = o.Style.Width * 0.5f + 0.5f;
                    for (int k = 1; k < o.Pts.Count; k++)
                        if (DistToSegment(p, o.Pts[k - 1], o.Pts[k]) < r) return true;
                }
                return false;
            }
            // Carrefours souterrains : dalle, plafond et paroi circulaire entre les voies
            for (int jIdx = 0; jIdx < tunnelJunctions.Count; jIdx++)
            {
                var jp = tunnelJunctions[jIdx];
                float jf = tunnelJunctionFloors[jIdx];
                float maxHw = 2.5f;
                foreach (var pl in plans) maxHw = Mathf.Max(maxHw, pl.Style.Width * 0.5f);
                float radius = maxHw + 2.6f;
                var b = chunk(LayerTunnels, jp);
                const int seg = 24;
                bool covered = H(jp) - jf >= TunnelCover;
                float top = covered ? jf + TunnelClearance : H(jp) + 0.7f;
                for (int k = 0; k < seg; k++)
                {
                    float a0 = k * Mathf.PI * 2f / seg, a1 = (k + 1) * Mathf.PI * 2f / seg;
                    var e0 = jp + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius;
                    var e1 = jp + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius;
                    Vector3 V(Vector2 q, float y) => new Vector3(q.x, y, q.y);
                    // dalle (au niveau des chaussées souterraines)
                    Quad(b, m.Asphalt, V(jp, jf + 0.07f), V(jp, jf + 0.07f), V(e1, jf + 0.07f), V(e0, jf + 0.07f), Vector3.up);
                    if (covered)
                        Quad(b, m.Concrete, V(jp, jf + TunnelClearance), V(jp, jf + TunnelClearance), V(e1, jf + TunnelClearance), V(e0, jf + TunnelClearance), Vector3.down);
                    // paroi, sauf là où une voie part
                    var mid = (e0 + e1) * 0.5f;
                    bool lane = false;
                    foreach (var pl in plans)
                        for (int q = 1; q < pl.Pts.Count && !lane; q++)
                            if (DistToSegment(mid, pl.Pts[q - 1], pl.Pts[q]) < pl.Style.Width * 0.5f + 0.3f) lane = true;
                    if (lane) continue;
                    var inward = new Vector3(jp.x - mid.x, 0f, jp.y - mid.y);
                    Quad(b, m.Concrete, V(e0, jf - 0.5f), V(e1, jf - 0.5f), V(e1, top), V(e0, top), inward);
                }
            }

            foreach (var plan in plans)
            {
                var pts = plan.Pts; var floor = plan.Floor; var cov = plan.Covered;
                int n = pts.Count;
                float hw = plan.Style.Width * 0.5f, y = plan.Style.Y, outer = hw + TunnelWall;
                var b = chunk(LayerTunnels, pts[0]);
                var left = MiterDirs(pts);

                AddRibbon(b, plan.Style.Mat, pts, plan.Style.Width, (i, p) => floor[i] + y, caps: false, cutTrench: false);

                float Top(int k, float side) => cov[k] ? floor[k] + TunnelClearance : H(pts[k] + left[k] * (side * outer)) + parapet;
                Vector3 P(int k, float off, float yy) { var q = pts[k] + left[k] * off; return new Vector3(q.x, yy, q.y); }

                float sinceLight = 3f;
                for (int i = 0; i < n - 1; i++)
                {
                    foreach (float side in new[] { 1f, -1f })
                    {
                        var outDir = new Vector3(left[i].x, 0f, left[i].y) * side;
                        float ta = Top(i, side), tb = Top(i + 1, side);
                        var w0 = pts[i] + left[i] * (side * hw); var w1 = pts[i + 1] + left[i + 1] * (side * hw);
                        bool blocksJunction = false;
                        for (int sIdx = 0; sIdx <= 4 && !blocksJunction; sIdx++)
                        {
                            var wp = Vector2.Lerp(w0, w1, sIdx / 4f);
                            if (InOtherTunnel(plan, wp)) blocksJunction = true;
                            foreach (var jp in tunnelJunctions) if (Vector2.Distance(wp, jp) < hw + 2f) blocksJunction = true;
                        }
                        if (blocksJunction) continue; // carrefour souterrain : pas de paroi en travers
                        // Embouchure : pas de muret tant que la rampe est presque au niveau de la rue (accès en biais possible)
                        if (plan.Depth[i] < TunnelMouthDepth && plan.Depth[i + 1] < TunnelMouthDepth) continue;
                        Quad(b, m.Concrete, P(i, side * hw, floor[i]), P(i + 1, side * hw, floor[i + 1]), P(i + 1, side * hw, tb), P(i, side * hw, ta), -outDir);
                        Quad(b, m.Concrete, P(i, side * outer, floor[i] - 0.5f), P(i + 1, side * outer, floor[i + 1] - 0.5f), P(i + 1, side * outer, tb), P(i, side * outer, ta), outDir);
                        Quad(b, m.Concrete, P(i, side * hw, ta), P(i + 1, side * hw, tb), P(i + 1, side * outer, tb), P(i, side * outer, ta), Vector3.up);

                        // Bordure de trottoir autour de la trémie ouverte (cache le découpage du sol)
                        // (le sol est découpé au ras des murs : plus besoin de bordure)
                    }

                    if (cov[i] && cov[i + 1])
                    {
                        // Plafond
                        Quad(b, m.Concrete, P(i, hw, floor[i] + TunnelClearance), P(i + 1, hw, floor[i + 1] + TunnelClearance),
                            P(i + 1, -hw, floor[i + 1] + TunnelClearance), P(i, -hw, floor[i] + TunnelClearance), Vector3.down);
                        // Éclairage tous les 7 m
                        sinceLight += Vector2.Distance(pts[i], pts[i + 1]);
                        if (sinceLight >= 7f)
                        {
                            sinceLight = 0f;
                            var dir = pts[i + 1] - pts[i];
                            var c = pts[i];
                            Box(b, m.TunnelLight, new Vector3(c.x, floor[i] + TunnelClearance - 0.05f, c.y), new Vector3(0.3f, 0.08f, 1.4f),
                                Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
                            lights.Add(new Vector3(c.x, floor[i] + TunnelClearance - 0.4f, c.y));
                        }
                    }
                    else if (cov[i] != cov[i + 1])
                    {
                        // Tête de tunnel : mur au-dessus de l'entrée
                        int c = cov[i] ? i : i + 1, o = cov[i] ? i + 1 : i;
                        var dir2 = (pts[o] - pts[c]).normalized;
                        var facing = new Vector3(dir2.x, 0f, dir2.y);
                        float bottom = floor[c] + TunnelClearance, top = H(pts[c]) + parapet;
                        Quad(b, m.Concrete, P(c, outer, bottom), P(c, -outer, bottom), P(c, -outer, top), P(c, outer, top), facing);
                        Quad(b, m.Concrete, P(c, outer, bottom), P(c, -outer, bottom), P(c, -outer, top), P(c, outer, top), -facing);
                    }
                }
                // Fond des culs-de-sac
                foreach (var (k, dead, inward) in new[] { (0, plan.StartDead, 1), (n - 1, plan.EndDead, -1) })
                {
                    if (!dead) continue;
                    var dir = (pts[k + inward] - pts[k]).normalized;
                    float top = cov[k] ? floor[k] + TunnelClearance : H(pts[k]) + parapet;
                    Quad(b, m.Concrete, P(k, outer, floor[k] - 0.5f), P(k, -outer, floor[k] - 0.5f), P(k, -outer, top), P(k, outer, top), new Vector3(dir.x, 0f, dir.y));
                }
                stats.Tunnels++;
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

        static void BuildBuildings(OsmData osm, IgnData ign, Mats m, ChunkFn chunk, Stats stats, FootprintIndex footprints)
        {
            // Tronçons des passages sous bâtiments (rues couvertes) : seul le couloir du passage est ouvert
            var passages = new List<(Vector2 a, Vector2 b, float hw)>();
            foreach (var w in osm.Ways)
            {
                if (!IsPassage(w)) continue;
                var st = StyleFor(w, m);
                float hw = (st?.Width ?? 3f) * 0.5f + 0.2f;
                for (int i = 1; i < w.Points.Count; i++) passages.Add((w.Points[i - 1], w.Points[i], hw));
            }

            // Gratte-ciel décrits par parties (building:part) : les parties remplacent le contour
            partCentroids.Clear();
            var partElements = new List<(OsmElement e, List<(List<Vector2>, List<List<Vector2>>)> rings)>();
            if (city.UseBuildingParts)
            {
                foreach (var w in osm.Ways)
                    if (w.Has("building:part") && !w.Is("building:part", "no") && w.IsClosed)
                        partElements.Add((w, new List<(List<Vector2>, List<List<Vector2>>)> { (w.Points, null) }));
                foreach (var r in osm.Relations)
                    if (r.Has("building:part") && !r.Is("building:part", "no"))
                        partElements.Add((r, GroupRings(r)));
                foreach (var (_, rings) in partElements)
                    foreach (var (o, _) in rings)
                    {
                        var c = Vector2.zero;
                        foreach (var p in o) c += p;
                        c /= o.Count;
                        var k = Vector2Int.FloorToInt(c / 40f);
                        if (!partCentroids.TryGetValue(k, out var l)) partCentroids[k] = l = new List<Vector2>();
                        l.Add(c);
                    }
            }

            foreach (var w in osm.Ways)
            {
                if (!w.Has("building") || w.Is("building", "no") || !w.IsClosed) continue;
                AddBuilding(w, new List<(List<Vector2>, List<List<Vector2>>)> { (w.Points, null) }, ign, m, chunk, stats, footprints, passages);
            }
            foreach (var r in osm.Relations)
            {
                if (!r.Has("building") || r.Is("building", "no")) continue;
                AddBuilding(r, GroupRings(r), ign, m, chunk, stats, footprints, passages);
            }
            foreach (var (e, rings) in partElements) AddBuildingPart(e, rings, m, chunk, stats);
        }

        static readonly Dictionary<Vector2Int, List<Vector2>> partCentroids = new Dictionary<Vector2Int, List<Vector2>>();

        static bool HasParts(List<Vector2> outer)
        {
            if (partCentroids.Count == 0) return false;
            var bb = Geo2D.BoundsOf(new List<List<Vector2>> { outer });
            var min = Vector2Int.FloorToInt(bb.min / 40f); var max = Vector2Int.FloorToInt(bb.max / 40f);
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
                if (partCentroids.TryGetValue(new Vector2Int(x, y), out var l))
                    foreach (var c in l)
                        if (bb.Contains(c) && Geo2D.PointInPolygon(c, outer)) return true;
            return false;
        }

        /// <summary>Partie de gratte-ciel : prisme entre min_height et height (toit plat).</summary>
        static void AddBuildingPart(OsmElement e, List<(List<Vector2> outer, List<List<Vector2>> holes)> rings, Mats m, ChunkFn chunk, Stats stats)
        {
            float? height = OsmData.ParseMeters(e.Tag("height"));
            var levels = OsmData.ParseMeters(e.Tag("building:levels"));
            if (height == null && levels.HasValue) height = levels.Value * 3.4f;
            float top = Mathf.Min(height ?? city.DefaultBuildingHeight, city.MaxBuildingHeight);
            float? minH = OsmData.ParseMeters(e.Tag("min_height"));
            var minLevel = OsmData.ParseMeters(e.Tag("building:min_level"));
            if (minH == null && minLevel.HasValue) minH = minLevel.Value * 3.4f;
            float bottom = minH ?? 0f;
            if (top <= bottom + 0.5f) return;
            var wall = m.WallFor(e.Id, top);
            foreach (var (outerRaw, holes) in rings)
            {
                var outer = Geo2D.CleanRing(outerRaw);
                if (outer.Count < 3) continue;
                if (Geo2D.SignedArea(outer) < 0f) outer.Reverse();
                float gMin = float.MaxValue, gSum = 0f;
                foreach (var p in outer) { float g = H(p); gMin = Mathf.Min(gMin, g); gSum += g; }
                float ground = gSum / outer.Count;
                float baseY = bottom > 0.5f ? ground + bottom : gMin - 0.3f;
                float topY = ground + top;
                var b = chunk(LayerBuildings, outer[0]);
                AddPolygon(b, m.FlatRoof, outer, holes, _ => topY, TextureFactory.RoofTile);
                if (bottom > 0.5f) AddPolygon(b, wall, outer, holes, _ => baseY, TextureFactory.GroundTile, faceDown: true);
                AddWalls(b, wall, outer, baseY, ground, _ => topY);
                if (holes != null)
                    foreach (var hole in holes)
                    {
                        var hc = Geo2D.CleanRing(hole);
                        if (hc.Count < 3) continue;
                        if (Geo2D.SignedArea(hc) > 0f) hc.Reverse();
                        AddWalls(b, wall, hc, baseY, ground, _ => topY);
                    }
            }
            stats.BuildingParts++;
        }

        static void AddBuilding(OsmElement e, List<(List<Vector2> outer, List<List<Vector2>> holes)> parts,
            IgnData ign, Mats m, ChunkFn chunk, Stats stats, FootprintIndex footprints, List<(Vector2 a, Vector2 b, float hw)> passages)
        {
            string type = e.Tag("building");
            if (e.Is("location", "underground") || type == "roof" || type == "ruins") return;
            if (LayerOf(e) < 0) return;

            bool religious = type == "church" || type == "cathedral" || type == "chapel" || e.Is("amenity", "place_of_worship");
            var roofMat = religious ? m.RoofSlate : m.RoofFor(e.Id);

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
                if (city.UseBuildingParts && HasParts(outer)) continue; // dessiné par ses parties

                Vector2 inside = verts[0];
                float best = -1f;
                for (int i = 0; i < tris.Count; i += 3)
                {
                    var p0 = verts[tris[i]]; var p1 = verts[tris[i + 1]]; var p2 = verts[tris[i + 2]];
                    float a = Geo2D.Cross(p1 - p0, p2 - p0);
                    if (a > best) { best = a; inside = (p0 + p1 + p2) / 3f; }
                }

                // Sol sous le bâtiment : les murs descendent au point le plus bas, la hauteur part du niveau moyen
                float gMin = float.MaxValue, gSum = 0f;
                foreach (var p in outer) { float g = H(p); gMin = Mathf.Min(gMin, g); gSum += g; }
                float ground = gSum / outer.Count;

                var h = HeightFor(e, ign, inside, stats);
                var wall = religious ? m.ReligiousWall : m.WallFor(e.Id, h.gutter);

                // Hautes églises : murs limités à 22 m, puis dôme ou flèche jusqu'à la hauteur mesurée
                float spireTop = 0f;
                if (religious && h.gutter + h.roof > 30f)
                {
                    spireTop = Mathf.Min(h.gutter + h.roof, 90f);
                    h = (Mathf.Min(h.gutter, 22f), Mathf.Min(h.roof, 6f));
                }

                float groundBase = gMin - 0.3f;
                bool noHoles = holes == null || holes.Count == 0;

                // Passage sous le bâtiment : on découpe l'emprise en trois. Les deux côtés restent posés au sol,
                // seule la bande au-dessus du passage est surélevée (avant, tout le bâtiment flottait d'un étage).
                var pieces = new List<(List<Vector2> ring, float baseY, bool raised)> { (outer, groundBase, false) };
                if (h.gutter > PassageClearance + 2.5f)
                {
                    var bounds = Geo2D.BoundsOf(new List<List<Vector2>> { outer });
                    foreach (var ps in passages)
                    {
                        var mid = (ps.a + ps.b) * 0.5f;
                        bool crosses = (bounds.Contains(mid) && Geo2D.PointInPolygon(mid, outer)) ||
                                       (bounds.Contains(ps.a) && Geo2D.PointInPolygon(ps.a, outer)) ||
                                       (bounds.Contains(ps.b) && Geo2D.PointInPolygon(ps.b, outer));
                        if (!crosses || (ps.b - ps.a).sqrMagnitude < 0.01f) continue;
                        stats.Passages++;
                        float raisedBase = ground + PassageClearance;
                        if (!noHoles) { pieces = new List<(List<Vector2>, float, bool)> { (outer, raisedBase, true) }; break; }
                        var dir = (ps.b - ps.a).normalized;
                        var nrm = new Vector2(-dir.y, dir.x);
                        var lineL = ps.a + nrm * ps.hw; var lineR = ps.a - nrm * ps.hw;
                        var left = ClipHalfPlane(outer, lineL, nrm);
                        var right = ClipHalfPlane(outer, lineR, -nrm);
                        var middle = ClipHalfPlane(ClipHalfPlane(outer, lineR, nrm), lineL, -nrm);
                        pieces.Clear();
                        foreach (var (ring, raised) in new[] { (left, false), (right, false), (middle, true) })
                        {
                            var c = Geo2D.CleanRing(ring);
                            if (c.Count < 3 || Mathf.Abs(Geo2D.SignedArea(c)) < 1f) continue;
                            if (Geo2D.SignedArea(c) < 0f) c.Reverse();
                            pieces.Add((c, raised ? raisedBase : groundBase, raised));
                        }
                        break;
                    }
                }

                // Le toit est calculé sur l'emprise entière pour que les morceaux se raccordent
                OrientedBox(outer, out var roofCenter, out var roofAxis, out _, out float roofHalfShort);
                foreach (var (ring, baseY, raised) in pieces)
                {
                    bool pitched = noHoles &&
                                   TryPitchedRoof(b, roofMat, wall, ring, ground + h.gutter, h.roof, baseY, ground, roofCenter, roofAxis, roofHalfShort);
                    if (pitched)
                    {
                        stats.PitchedRoofs++;
                    }
                    else
                    {
                        float top = ground + h.gutter + Mathf.Min(h.roof, 8f) * 0.4f;
                        var roofHoles = ring == outer ? holes : null;
                        AddPolygon(b, city.FlatRoofs ? m.FlatRoof : roofMat, ring, roofHoles, _ => top, TextureFactory.RoofTile);
                        AddWalls(b, wall, ring, baseY, ground, _ => top);
                        if (roofHoles != null)
                            foreach (var hole in roofHoles)
                            {
                                var hc = Geo2D.CleanRing(hole);
                                if (hc.Count < 3) continue;
                                if (Geo2D.SignedArea(hc) > 0f) hc.Reverse();
                                AddWalls(b, wall, hc, baseY, ground, _ => top);
                            }
                    }
                    if (raised) AddPolygon(b, m.Soffit, ring, ring == outer ? holes : null, _ => baseY, TextureFactory.GroundTile, faceDown: true);
                }

                if (spireTop > 0f)
                {
                    OrientedBox(outer, out var oc, out _, out _, out float halfShort);
                    float r = Mathf.Clamp(halfShort * 0.45f, 3f, 12f);
                    float baseTop = ground + h.gutter + h.roof * 0.5f;
                    float height = Mathf.Max(ground + spireTop - baseTop, r);
                    var center = new Vector3(oc.x, baseTop, oc.y);
                    if (domeMesh == null) domeMesh = ProceduralShapes.Sphere(16, 12, 1f);
                    if (coneMesh == null) coneMesh = ProceduralShapes.Cone(12, 1f, 1f);
                    if (poleMesh == null) poleMesh = ProceduralShapes.Cylinder(8, 1f, 1f);
                    if (city.DomedChurches)
                    {
                        // tambour puis dôme en demi-sphère légèrement surhaussée, et lanterneau
                        float domeH = r * 1.15f;
                        float drum = Mathf.Clamp(height - domeH - 3f, 2f, 30f);
                        b.Append(poleMesh, Matrix4x4.TRS(center, Quaternion.identity, new Vector3(r, drum, r)), wall);
                        b.Append(domeMesh, Matrix4x4.TRS(center + Vector3.up * drum, Quaternion.identity, new Vector3(r * 1.02f, domeH, r * 1.02f)), m.DomeStone);
                        b.Append(poleMesh, Matrix4x4.TRS(center + Vector3.up * (drum + domeH * 0.92f), Quaternion.identity, new Vector3(r * 0.18f, 3.2f, r * 0.18f)), m.DomeStone);
                    }
                    else
                    {
                        float tower = Mathf.Min(height * 0.4f, 18f);
                        b.Append(poleMesh, Matrix4x4.TRS(center, Quaternion.identity, new Vector3(r * 0.8f, tower, r * 0.8f)), wall);
                        b.Append(coneMesh, Matrix4x4.TRS(center + Vector3.up * tower, Quaternion.identity, new Vector3(r * 0.85f, height - tower, r * 0.85f)), m.RoofSlate);
                    }
                }
            }
            stats.Buildings++;
        }

        /// <summary>Hauteur à la gouttière et hauteur du toit (gouttière → faîtage), au-dessus du sol.</summary>
        static (float gutter, float roof) HeightFor(OsmElement e, IgnData ign, Vector2 inside, Stats stats)
        {
            var h = OsmData.ParseMeters(e.Tag("height"));
            if (h.HasValue && h.Value > 2f)
            {
                stats.BuildingsOsmHeight++;
                return (Mathf.Min(h.Value, city.MaxBuildingHeight), 0f);
            }
            var ib = ign.FindAt(inside);
            if (ib != null && ib.Height > 1.5f)
            {
                stats.BuildingsIgn++;
                return (Mathf.Min(ib.Height, 110f), Mathf.Min(ib.RoofHeight, 25f));
            }
            float defRoof = city.FlatRoofs ? 0f : 3f;
            var levels = OsmData.ParseMeters(e.Tag("building:levels"));
            if (levels.HasValue && levels.Value > 0f) return (Mathf.Min(levels.Value * 3.2f + 1f, 200f), defRoof);
            string type = e.Tag("building");
            if (type == "church" || type == "cathedral") return (18f, 8f);
            if (type == "garage" || type == "shed" || type == "kiosk") return (3f, 0f);
            return (city.DefaultBuildingHeight, defRoof);
        }

        /// <summary>
        /// Toit à deux pans : faîtage selon le grand axe du rectangle englobant orienté
        /// (pignons sur rue, typique des maisons lilloises). Les murs pignons suivent la pente.
        /// </summary>
        static bool TryPitchedRoof(MeshBuilder b, Material roofMat, Material wallMat, List<Vector2> ring,
            float gutterY, float roofH, float baseY, float ground, Vector2 center, Vector2 axis, float halfShort)
        {
            if (roofH < 1.2f) return false;
            if (halfShort < 2f || halfShort > 15f) return false;
            roofH = Mathf.Min(roofH, halfShort * 1.6f, 12f);

            var n = new Vector2(-axis.y, axis.x); // perpendiculaire au faîtage
            float k = roofH / halfShort;
            float D(Vector2 p) => Vector2.Dot(p - center, n);
            float Top(Vector2 p) => gutterY + roofH * Mathf.Clamp01(1f - Mathf.Abs(D(p)) / halfShort);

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

            var walls = new List<Vector2>();
            for (int i = 0; i < ring.Count; i++)
            {
                var p0 = ring[i]; var p1 = ring[(i + 1) % ring.Count];
                walls.Add(p0);
                float d0 = D(p0), d1 = D(p1);
                if (d0 * d1 < 0f) walls.Add(Vector2.Lerp(p0, p1, d0 / (d0 - d1)));
            }
            AddWalls(b, wallMat, walls, baseY, ground, Top);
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
        static void AddWalls(MeshBuilder b, Material mat, List<Vector2> ring, float baseY, float ground, Func<Vector2, float> top)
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
                u = Mathf.Round(u * 2f) * 0.5f; // chaque mur commence sur une travée entière
                float u1 = u + len / tw;
                float t0 = top(p0), t1 = top(p1);
                int bl = b.Add(new Vector3(p0.x, baseY, p0.y), normal, new Vector2(u, (baseY - ground) / th));
                int br = b.Add(new Vector3(p1.x, baseY, p1.y), normal, new Vector2(u1, (baseY - ground) / th));
                int tl = b.Add(new Vector3(p0.x, t0, p0.y), normal, new Vector2(u, (t0 - ground) / th));
                int tr = b.Add(new Vector3(p1.x, t1, p1.y), normal, new Vector2(u1, (t1 - ground) / th));
                b.Tri(mat, bl, tl, tr);
                b.Tri(mat, bl, tr, br);
                u = u1;
            }
        }

        // ------------------------------------------------------------------ Arbres

        static Mesh trunkMesh, crownMesh, poleMesh, lanternMesh, domeMesh, coneMesh;

        static void BuildTrees(OsmData osm, Mats m, ChunkFn chunk, Stats stats)
        {
            if (trunkMesh == null) trunkMesh = ProceduralShapes.Cylinder(8, 1f, 1f);
            if (crownMesh == null) crownMesh = ProceduralShapes.Sphere(10, 7, 1f);

            void Tree(Vector2 p, long seed)
            {
                if (InTrench(p)) return;
                float h = Mathf.Lerp(7f, 12f, Hash01(seed, 3));
                float crownR = Mathf.Lerp(2.0f, 3.2f, Hash01(seed, 5));
                float trunkH = h - crownR * 1.4f;
                var pos = new Vector3(p.x, H(p) - 0.2f, p.y);
                chunk(LayerTrunks, p).Append(trunkMesh, Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(0.18f, trunkH + 0.7f, 0.18f)), m.Trunk);
                var leaves = chunk(LayerLeaves, p);
                for (int i = 0; i < 3; i++)
                {
                    float a = (Hash01(seed, 7 + i) + i / 3f) * Mathf.PI * 2f;
                    float r = crownR * Mathf.Lerp(0.6f, 0.85f, Hash01(seed, 11 + i));
                    var off = new Vector3(Mathf.Cos(a), Mathf.Lerp(-0.3f, 0.4f, Hash01(seed, 13 + i)), Mathf.Sin(a)) * crownR * 0.45f;
                    leaves.Append(crownMesh, Matrix4x4.TRS(pos + Vector3.up * (h - crownR + 0.2f) + off,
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
                if (hw == null || IsPassage(w) || IsUnderground(w) || IsPedestrianUnderground(w) || IsBridge(w) || w.Is("area", "yes")) continue;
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
                        if (footprints.Inside(p, 0.4f) || TooClose(p) || InTrench(p)) continue;
                        var cell = Vector2Int.FloorToInt(p / minDist);
                        if (!placed.TryGetValue(cell, out var l)) placed[cell] = l = new List<Vector2>();
                        l.Add(p);

                        var pos = new Vector3(p.x, H(p), p.y);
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
                if (hw == null || IsPassage(w) || IsUnderground(w) || IsPedestrianUnderground(w) || IsBridge(w) || w.Is("area", "yes")) continue;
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
                        if (d < best && !InTrench(p)) { best = d; res = p; }
                    }
                return new Vector3(res.x, H(res) + RoadLevel, res.y);
            }

            places.Add(new MissionPlace { name = city.OriginLabel, position = Snap(Vector2.zero) });
            foreach (var lm in city.Landmarks)
            {
                Vector2? c = null;
                if (lm.OsmName != null)
                {
                    List<Vector2> ring = null;
                    foreach (var w in osm.Ways) if (w.Tag("name") == lm.OsmName && w.Points.Count >= 2) { ring = w.Points; break; }
                    if (ring == null)
                        foreach (var r in osm.Relations) if (r.Tag("name") == lm.OsmName && r.Outers.Count > 0) { ring = r.Outers[0]; break; }
                    if (ring != null)
                    {
                        var sum = Vector2.zero;
                        foreach (var p in ring) sum += p;
                        c = sum / ring.Count;
                    }
                }
                if (c == null && (lm.Lat != 0 || lm.Lon != 0)) c = GeoProjection.ToLocal(lm.Lat, lm.Lon);
                if (c == null) { Debug.LogWarning($"[MapsGame] Lieu introuvable : {lm.Label}"); continue; }
                if (!GeoProjection.LocalBounds.Contains(c.Value)) { Debug.LogWarning($"[MapsGame] Lieu hors zone : {lm.Label}"); continue; }
                places.Add(new MissionPlace { name = lm.Label, position = Snap(c.Value) });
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
                if (hw == null || !Drivable.Contains(hw) || w.Is("area", "yes") || IsBridge(w) || IsUnderground(w)) continue;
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
                Position = new Vector3(pos.x, H(pos) + RoadLevel + 0.1f, pos.y),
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
