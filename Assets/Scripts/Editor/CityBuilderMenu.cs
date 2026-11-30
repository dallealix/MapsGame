using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace MapsGame.EditorTools
{
    /// <summary>
    /// Menu « MapsGame » : téléchargement des données de chaque ville, construction des scènes
    /// (Vieux-Lille, Montmartre) et du menu principal.
    /// </summary>
    public static class CityBuilderMenu
    {
        public const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";

        // ------------------------------------------------------------------ Menus

        [MenuItem("MapsGame/Tout construire (villes + menu principal)", priority = 1)]
        public static void BuildAllMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        [MenuItem("MapsGame/Construire la ville/Lille - Vieux-Lille", priority = 20)]
        static void BuildLilleMenu() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) BuildScene("VieuxLille"); }

        [MenuItem("MapsGame/Construire la ville/Paris - Montmartre", priority = 21)]
        static void BuildMontmartreMenu() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) BuildScene("Montmartre"); }

        [MenuItem("MapsGame/Construire la ville/New York - Manhattan", priority = 22)]
        static void BuildManhattanMenu() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) BuildScene("Manhattan"); }

        [MenuItem("MapsGame/Construire la ville/San Francisco - Russian Hill et Nob Hill", priority = 23)]
        static void BuildSanFranciscoMenu() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) BuildScene("SanFrancisco"); }

        [MenuItem("MapsGame/Construire le menu principal", priority = 30)]
        static void BuildMainMenuMenu() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) BuildMainMenu(); }

        [MenuItem("MapsGame/Télécharger les données/Lille - Vieux-Lille", priority = 40)]
        static void DownloadLille() => DownloadData(CityCatalog.VieuxLille);

        [MenuItem("MapsGame/Télécharger les données/Paris - Montmartre", priority = 41)]
        static void DownloadMontmartre() => DownloadData(CityCatalog.Montmartre);

        [MenuItem("MapsGame/Télécharger les données/New York - Manhattan", priority = 42)]
        static void DownloadManhattan() => DownloadData(CityCatalog.Manhattan);

        [MenuItem("MapsGame/Télécharger les données/San Francisco - Russian Hill et Nob Hill", priority = 43)]
        static void DownloadSanFrancisco() => DownloadData(CityCatalog.SanFrancisco);

        [MenuItem("MapsGame/Régénérer les textures procédurales", priority = 50)]
        static void RegenerateTextures()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildScene("VieuxLille", true);
            foreach (var c in CityCatalog.All) if (c.Id != "VieuxLille") BuildScene(c.Id);
            BuildMainMenu();
        }

        public static string BuildAll()
        {
            var sb = new StringBuilder();
            foreach (var c in CityCatalog.All) sb.AppendLine(BuildScene(c.Id));
            sb.AppendLine(BuildMainMenu());
            return sb.ToString();
        }

        // ------------------------------------------------------------------ Données

        static string Bbox(CityDefinition c) => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0},{1},{2},{3}", c.South, c.West, c.North, c.East);

        static string OverpassQuery(CityDefinition c)
        {
            string b = Bbox(c);
            return "[out:json][timeout:180];(" +
                   $"way[\"highway\"]({b});way[\"building\"]({b});relation[\"building\"]({b});way[\"building:part\"]({b});" +
                   $"way[\"area:highway\"]({b});way[\"landuse\"]({b});way[\"leisure\"]({b});way[\"natural\"]({b});" +
                   $"relation[\"natural\"=\"water\"]({b});way[\"waterway\"]({b});node[\"natural\"=\"tree\"]({b});" +
                   $"way[\"amenity\"=\"parking\"]({b});way[\"amenity\"=\"grave_yard\"]({b});" +
                   ");out geom;";
        }

        public static bool DownloadData(CityDefinition c)
        {
            c.Apply();
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "MapData", c.Id));
            bool ok = Download("OpenStreetMap (Overpass)", "https://overpass-api.de/api/interpreter",
                "data=" + UnityWebRequest.EscapeURL(OverpassQuery(c)), GeneratedAssets.DataPath(c, CityGenerator.OsmFile));
            if (c.InFrance)
            {
                string ignUrl = "https://data.geopf.fr/wfs/ows?SERVICE=WFS&VERSION=2.0.0&REQUEST=GetFeature" +
                                "&TYPENAMES=BDTOPO_V3:batiment&OUTPUTFORMAT=application/json&COUNT=10000" +
                                $"&BBOX={Bbox(c)},urn:ogc:def:crs:EPSG::4326";
                ok &= Download("IGN BD TOPO", ignUrl, null, GeneratedAssets.DataPath(c, CityGenerator.IgnFile));
                ok &= Download("Relief IGN RGE ALTI", Heightmap.WmsUrl, null, GeneratedAssets.DataPath(c, Heightmap.File));
            }
            else ok &= DownloadTerrarium(c, GeneratedAssets.DataPath(c, Heightmap.File));
            AssetDatabase.Refresh();
            Debug.Log(ok ? $"[MapsGame] Données de {c.DistrictName} téléchargées." : "[MapsGame] Échec d'un téléchargement, voir la console.");
            return ok;
        }

        /// <summary>
        /// Relief hors de France : tuiles « Terrarium » de Mapzen (AWS Open Data, monde entier), niveau 15,
        /// rééchantillonnées sur la grille de la ville et enregistrées au même format que le RGE ALTI.
        /// </summary>
        static bool DownloadTerrarium(CityDefinition c, string dest)
        {
            const int z = 15;
            double n = 1 << z;
            double PxX(double lon) => (lon + 180.0) / 360.0 * n * 256.0;
            double PxY(double lat) { double r = lat * System.Math.PI / 180.0; return (1 - System.Math.Log(System.Math.Tan(r) + 1 / System.Math.Cos(r)) / System.Math.PI) / 2 * n * 256.0; }
            var tiles = new System.Collections.Generic.Dictionary<(int, int), float[]>();
            float Sample(int x, int y)
            {
                var k = (x >> 8, y >> 8);
                if (!tiles.TryGetValue(k, out var t))
                {
                    string url = $"https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{k.Item1}/{k.Item2}.png";
                    string tmp = Path.Combine(Path.GetTempPath(), $"terrarium_{k.Item1}_{k.Item2}.png");
                    t = new float[256 * 256];
                    if (Download($"Relief (tuile {k.Item1},{k.Item2})", url, null, tmp))
                    {
                        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                        tex.LoadImage(File.ReadAllBytes(tmp));
                        var px = tex.GetPixels32();
                        for (int yy = 0; yy < 256; yy++)
                        for (int xx = 0; xx < 256; xx++)
                        {
                            var p = px[(255 - yy) * 256 + xx]; // Unity : ligne 0 en bas
                            t[yy * 256 + xx] = p.r * 256f + p.g + p.b / 256f - 32768f;
                        }
                        Object.DestroyImmediate(tex);
                    }
                    tiles[k] = t;
                }
                return t[(y & 255) * 256 + (x & 255)];
            }

            int W = c.DemWidth, Hh = c.DemHeight;
            var bytes = new byte[W * Hh * 4];
            for (int row = 0; row < Hh; row++)
            {
                double lat = c.DemNorth - (row + 0.5) / Hh * (c.DemNorth - c.DemSouth);
                for (int col = 0; col < W; col++)
                {
                    double lon = c.DemWest + (col + 0.5) / W * (c.DemEast - c.DemWest);
                    double x = PxX(lon) - 0.5, y = PxY(lat) - 0.5;
                    int x0 = (int)System.Math.Floor(x), y0 = (int)System.Math.Floor(y);
                    float fx = (float)(x - x0), fy = (float)(y - y0);
                    float v = Mathf.Lerp(Mathf.Lerp(Sample(x0, y0), Sample(x0 + 1, y0), fx), Mathf.Lerp(Sample(x0, y0 + 1), Sample(x0 + 1, y0 + 1), fx), fy);
                    System.Buffer.BlockCopy(System.BitConverter.GetBytes(v), 0, bytes, (row * W + col) * 4, 4);
                }
            }
            File.WriteAllBytes(dest, bytes);
            Debug.Log($"[MapsGame] Relief Terrarium : {tiles.Count} tuiles");
            return true;
        }

        /// <summary>Téléchargement avec nouvelles tentatives (le serveur Overpass public est souvent saturé).</summary>
        static bool Download(string label, string url, string postBody, string dest)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (attempt > 0) System.Threading.Thread.Sleep(5000 * attempt);
                UnityWebRequest req;
                if (postBody != null)
                {
                    req = new UnityWebRequest(url, "POST")
                    {
                        uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(postBody)),
                        downloadHandler = new DownloadHandlerBuffer()
                    };
                    req.SetRequestHeader("Content-Type", "application/x-www-form-urlencoded");
                }
                else req = UnityWebRequest.Get(url);
                req.timeout = 240;

                using (req)
                {
                    var op = req.SendWebRequest();
                    bool cancelled = false;
                    while (!op.isDone)
                    {
                        if (EditorUtility.DisplayCancelableProgressBar("Téléchargement", label, req.downloadProgress))
                        {
                            req.Abort();
                            cancelled = true;
                            break;
                        }
                        System.Threading.Thread.Sleep(100);
                    }
                    EditorUtility.ClearProgressBar();
                    if (cancelled) return false;
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        File.WriteAllBytes(dest, req.downloadHandler.data);
                        Debug.Log($"[MapsGame] {label} : {req.downloadHandler.data.Length / 1024} Ko");
                        return true;
                    }
                    Debug.LogWarning($"[MapsGame] {label} (essai {attempt + 1}) : {req.error}");
                }
            }
            Debug.LogError($"[MapsGame] {label} : échec après 5 essais");
            return false;
        }

        // ------------------------------------------------------------------ Scène d'une ville

        public static string BuildScene(string cityId) => BuildScene(cityId, false);

        public static string BuildScene(string cityId, bool regenerateTextures)
        {
            var def = CityCatalog.Get(cityId);
            if (def == null) return $"Ville inconnue : {cityId}";
            def.Apply();
            if (!File.Exists(GeneratedAssets.DataPath(def, CityGenerator.OsmFile)) || !File.Exists(GeneratedAssets.DataPath(def, Heightmap.File)))
                DownloadData(def);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var info = new GameObject("Ville").AddComponent<CityInfo>();
            info.cityId = def.Id;
            info.cityName = def.CityName;
            info.districtName = def.DistrictName;
            info.inFrance = def.InFrance;
            info.south = def.South; info.west = def.West; info.north = def.North; info.east = def.East;
            info.originLat = def.OriginLat; info.originLon = def.OriginLon;

            var city = new GameObject(def.Id);
            var result = CityGenerator.Generate(city.transform, def, regenerateTextures);
            var spawn = result.Spawn;

            // Ciel, soleil, brouillard
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).First(l => l.type == LightType.Directional);
            sun.name = "Soleil";
            sun.shadows = LightShadows.Soft;
            RenderSettings.skybox = SkyMaterial();
            RenderSettings.sun = sun;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0007f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = 150f;
                EditorUtility.SetDirty(urp);
            }

            var map = BakeMinimap(def, sun, out var mapMin, out var mapSize);
            BakePreview(def, sun);

            var car = CarBuilder.Build();
            car.transform.SetPositionAndRotation(spawn.Position, spawn.Rotation);
            var ctrl = car.GetComponent<CarController>();

            var cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).First();
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 2500f;
            cam.fieldOfView = 60f;
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var follow = cam.gameObject.AddComponent<CarFollowCamera>();
            follow.target = car.transform;
            cam.transform.position = spawn.Position + spawn.Rotation * new Vector3(0f, 2.4f, -6.5f);
            cam.transform.LookAt(spawn.Position + Vector3.up);

            var volume = new GameObject("Post-traitement").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = PostProcessProfile();

            var pool = new GameObject("Eclairage public").AddComponent<StreetLightPool>();
            pool.lampPositions = result.LampPositions.ToArray();

            var tunnelLights = new GameObject("Eclairage souterrains").AddComponent<StreetLightPool>();
            tunnelLights.lampPositions = result.TunnelLights.ToArray();
            tunnelLights.alwaysOn = true;
            tunnelLights.poolSize = 12;
            tunnelLights.range = 9f;
            tunnelLights.intensity = 6f;
            tunnelLights.color = new Color(1f, 0.95f, 0.85f);

            var water = new GameObject("Eau (plouf)").AddComponent<WaterHazard>();
            water.car = ctrl;
            water.areas = result.Water.ToArray();
            water.bridgeRootName = CityGenerator.LayerBridges;

            var cycle = sun.gameObject.AddComponent<DayNightCycle>();
            cycle.sun = sun;
            cycle.windowMaterials = result.WindowMaterials.ToArray();
            cycle.lampMaterial = result.LampMaterial;
            cycle.car = ctrl;
            cycle.streetLights = pool;
            cycle.timeOfDay = 10f;

            var hudGo = new GameObject("HUD");
            hudGo.AddComponent<GameHud>().car = ctrl;
            var missions = hudGo.AddComponent<MissionManager>();
            missions.car = ctrl;
            missions.places = result.Places.ToArray();
            missions.definitions = def.Missions;
            missions.cityId = def.Id;
            missions.districtLabel = def.DistrictLabel;
            missions.districtLabelEn = def.DistrictLabelEn;
            missions.beaconMaterial = MaterialLibrary.TransparentUnlit("Balise_Mission", new Color(1f, 0.8f, 0.1f, 0.28f));
            var minimap = hudGo.AddComponent<Minimap>();
            minimap.mapTexture = map;
            minimap.worldMin = mapMin;
            minimap.worldSize = mapSize;
            minimap.car = ctrl;
            minimap.missions = missions;
            var focus = hudGo.AddComponent<PlayerFocus>();
            focus.car = ctrl;
            focus.followCamera = follow;

            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Scenes"));
            EditorSceneManager.SaveScene(scene, def.ScenePath);
            UpdateBuildSettings();
            AssetDatabase.SaveAssets();

            string msg = $"[MapsGame] {def.CityName} · {def.DistrictName} construit : {result.Stats}";
            Debug.Log(msg);
            return msg;
        }

        static void UpdateBuildSettings()
        {
            var paths = new[] { MainMenuScenePath }.Concat(CityCatalog.All.Select(c => c.ScenePath)).Where(File.Exists).ToList();
            var others = EditorBuildSettings.scenes.Where(s => !paths.Contains(s.path) && s.path != "Assets/Scenes/SampleScene.unity");
            EditorBuildSettings.scenes = paths.Select(p => new EditorBuildSettingsScene(p, true)).Concat(others).ToArray();
        }

        // ------------------------------------------------------------------ Menu principal

        public static string BuildMainMenu()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.05f, 0.07f);
            camGo.tag = "MainCamera";

            var menu = new GameObject("Menu principal").AddComponent<MainMenu>();
            menu.cities = CityCatalog.All.Select(c => new MainMenu.CityEntry
            {
                cityName = c.CityName,
                districtName = c.DistrictName,
                description = c.Description,
                descriptionEn = c.DescriptionEn,
                sceneName = c.Id,
                preview = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFactory.Folder}/Apercu_{c.Id}.png"),
            }).ToArray();

            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Scenes"));
            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
            UpdateBuildSettings();
            AssetDatabase.SaveAssets();
            return "[MapsGame] Menu principal construit : " + string.Join(", ", menu.cities.Select(c => $"{c.cityName} ({(c.preview != null ? "aperçu ok" : "sans aperçu")})"));
        }

        // ------------------------------------------------------------------ Ressources partagées

        static Material SkyMaterial()
        {
            const string path = MaterialLibrary.Folder + "/Ciel.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Skybox/Procedural")) { name = "Ciel" };
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetFloat("_SunDisk", 2f);
            m.SetFloat("_SunSize", 0.035f);
            m.SetFloat("_SunSizeConvergence", 6f);
            m.SetFloat("_AtmosphereThickness", 1.0f);
            m.SetColor("_SkyTint", new Color(0.5f, 0.52f, 0.56f));
            m.SetColor("_GroundColor", new Color(0.55f, 0.58f, 0.62f)); // horizon brumeux au-delà de la zone
            m.SetFloat("_Exposure", 1.25f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static VolumeProfile PostProcessProfile()
        {
            const string path = "Assets/Settings/VieuxLille_PostProcess.asset";
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null) return existing;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.6f);
            bloom.scatter.Override(0.65f);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.15f);
            color.contrast.Override(8f);
            color.saturation.Override(6f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        static void SetDaylight(Light sun, Quaternion rot)
        {
            sun.transform.rotation = rot;
            sun.intensity = 1.6f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.66f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.62f, 0.6f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.29f, 0.26f);
        }

        static Texture2D RenderToPng(Camera cam, int w, int h, string path, bool clamp)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);

            if (!AssetDatabase.IsValidFolder(TextureFactory.Folder)) AssetDatabase.CreateFolder("Assets", "Textures");
            File.WriteAllBytes(Path.Combine(Directory.GetParent(Application.dataPath).FullName, path), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.maxTextureSize = 2048;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Vue aérienne orthographique de toute la zone, en plein jour, pour la minicarte.</summary>
        static Texture2D BakeMinimap(CityDefinition def, Light sun, out Vector2 worldMin, out float worldSize)
        {
            var b = GeoProjection.LocalBounds;
            worldSize = Mathf.Max(b.width, b.height) + 160f;
            worldMin = b.center - Vector2.one * (worldSize * 0.5f);

            var oldRot = sun.transform.rotation;
            bool oldFog = RenderSettings.fog;
            SetDaylight(sun, Quaternion.Euler(65f, -35f, 0f));
            RenderSettings.fog = false;

            var go = new GameObject("Minimap Bake");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = worldSize * 0.5f;
            cam.transform.position = new Vector3(b.center.x, 800f, b.center.y);
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 1500f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.5f, 0.5f, 0.5f);
            var tex = RenderToPng(cam, 2048, 2048, $"{TextureFactory.Folder}/Minicarte_{def.Id}.png", true);
            Object.DestroyImmediate(go);

            sun.transform.rotation = oldRot;
            RenderSettings.fog = oldFog;
            return tex;
        }

        /// <summary>Vue en perspective de la ville en fin d'après-midi, pour le menu principal.</summary>
        static void BakePreview(CityDefinition def, Light sun)
        {
            var oldRot = sun.transform.rotation;
            SetDaylight(sun, Quaternion.Euler(28f, -60f, 0f));
            sun.color = new Color(1f, 0.88f, 0.72f);
            var go = new GameObject("Preview Bake");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 4000f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            var volume = new GameObject("Preview Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = PostProcessProfile();
            cam.transform.position = def.PreviewOffset;
            cam.transform.LookAt(new Vector3(0f, 0f, 140f));
            RenderToPng(cam, 1600, 900, $"{TextureFactory.Folder}/Apercu_{def.Id}.png", true);
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(volume.gameObject);
            sun.transform.rotation = oldRot;
        }
    }
}
