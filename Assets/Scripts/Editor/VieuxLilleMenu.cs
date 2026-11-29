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
    /// <summary>Menu « MapsGame » : téléchargement des données et construction de la scène.</summary>
    public static class VieuxLilleMenu
    {
        public const string ScenePath = "Assets/Scenes/VieuxLille.unity";

        static string Bbox => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2},{3}",
            GeoProjection.South, GeoProjection.West, GeoProjection.North, GeoProjection.East);

        static string OverpassQuery
        {
            get
            {
                string b = Bbox;
                return "[out:json][timeout:120];(" +
                       $"way[\"highway\"]({b});way[\"building\"]({b});relation[\"building\"]({b});way[\"building:part\"]({b});" +
                       $"way[\"area:highway\"]({b});way[\"landuse\"]({b});way[\"leisure\"]({b});way[\"natural\"]({b});" +
                       $"relation[\"natural\"=\"water\"]({b});way[\"waterway\"]({b});node[\"natural\"=\"tree\"]({b});" +
                       $"way[\"amenity\"=\"parking\"]({b});" +
                       ");out geom;";
            }
        }

        [MenuItem("MapsGame/Télécharger les données (OSM + IGN)", priority = 1)]
        public static void DownloadData()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "MapData"));
            bool ok = Download("OpenStreetMap (Overpass)", "https://overpass-api.de/api/interpreter",
                "data=" + UnityWebRequest.EscapeURL(OverpassQuery), GeneratedAssets.DataPath(CityGenerator.OsmFile));

            string ignUrl = "https://data.geopf.fr/wfs/ows?SERVICE=WFS&VERSION=2.0.0&REQUEST=GetFeature" +
                            "&TYPENAMES=BDTOPO_V3:batiment&OUTPUTFORMAT=application/json&COUNT=10000" +
                            $"&BBOX={Bbox},urn:ogc:def:crs:EPSG::4326";
            ok &= Download("IGN BD TOPO", ignUrl, null, GeneratedAssets.DataPath(CityGenerator.IgnFile));
            ok &= Download("Relief IGN RGE ALTI", Heightmap.WmsUrl, null, GeneratedAssets.DataPath(Heightmap.File));
            AssetDatabase.Refresh();
            Debug.Log(ok ? "[MapsGame] Données téléchargées dans Assets/MapData." : "[MapsGame] Échec d'un téléchargement, voir la console.");
        }

        static bool Download(string label, string url, string postBody, string dest)
        {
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
            req.timeout = 180;

            using (req)
            {
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("Téléchargement", label, req.downloadProgress))
                    {
                        req.Abort();
                        break;
                    }
                    System.Threading.Thread.Sleep(100);
                }
                EditorUtility.ClearProgressBar();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogError($"[MapsGame] {label} : {req.error}");
                    return false;
                }
                File.WriteAllBytes(dest, req.downloadHandler.data);
                Debug.Log($"[MapsGame] {label} : {req.downloadHandler.data.Length / 1024} Ko");
                return true;
            }
        }

        [MenuItem("MapsGame/Construire la scène Vieux-Lille", priority = 20)]
        public static void BuildSceneMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildScene();
        }

        /// <summary>Crée la scène complète : ville, voiture, caméra, jour/nuit, missions, minicarte. Utilisable sans interface.</summary>
        public static string BuildScene() => BuildScene(false);

        [MenuItem("MapsGame/Construire la scène (régénérer aussi les textures)", priority = 22)]
        public static void BuildSceneWithTextures()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildScene(true);
        }

        public static string BuildScene(bool regenerateTextures)
        {
            if (!File.Exists(GeneratedAssets.DataPath(CityGenerator.OsmFile)) || !File.Exists(GeneratedAssets.DataPath(Heightmap.File)))
                DownloadData();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var city = new GameObject("VieuxLille");
            var result = CityGenerator.Generate(city.transform, regenerateTextures);
            var spawn = result.Spawn;

            // Ciel, soleil, brouillard
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).First(l => l.type == LightType.Directional);
            sun.name = "Soleil";
            sun.shadows = LightShadows.Soft;
            var sky = SkyMaterial();
            RenderSettings.skybox = sky;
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

            var map = BakeMinimap(sun, out var mapMin, out var mapSize);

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

            var lightsGo = new GameObject("Eclairage public");
            var pool = lightsGo.AddComponent<StreetLightPool>();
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
            missions.beaconMaterial = MaterialLibrary.TransparentUnlit("Balise_Mission", new Color(1f, 0.8f, 0.1f, 0.28f));
            var minimap = hudGo.AddComponent<Minimap>();
            minimap.mapTexture = map;
            minimap.worldMin = mapMin;
            minimap.worldSize = mapSize;
            minimap.car = ctrl;
            minimap.missions = missions;

            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Scenes"));
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();

            string msg = $"[MapsGame] Scène Vieux-Lille construite : {result.Stats}";
            Debug.Log(msg);
            return msg;
        }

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
            m.SetColor("_GroundColor", new Color(0.37f, 0.35f, 0.33f));
            m.SetFloat("_Exposure", 1.25f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static VolumeProfile PostProcessProfile()
        {
            const string path = "Assets/Settings/VieuxLille_PostProcess.asset";
            AssetDatabase.DeleteAsset(path);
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

        /// <summary>Vue aérienne orthographique de toute la zone, en plein jour, pour la minicarte.</summary>
        static Texture2D BakeMinimap(Light sun, out Vector2 worldMin, out float worldSize)
        {
            var b = GeoProjection.LocalBounds;
            worldSize = Mathf.Max(b.width, b.height) + 160f;
            worldMin = b.center - Vector2.one * (worldSize * 0.5f);

            var oldRot = sun.transform.rotation;
            float oldIntensity = sun.intensity;
            bool oldFog = RenderSettings.fog;
            sun.transform.rotation = Quaternion.Euler(65f, -35f, 0f);
            sun.intensity = 1.6f;
            RenderSettings.fog = false;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.66f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.62f, 0.6f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.29f, 0.26f);

            var go = new GameObject("Minimap Bake");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = worldSize * 0.5f;
            cam.transform.position = new Vector3(b.center.x, 600f, b.center.y);
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 1000f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.5f, 0.5f, 0.5f);
            const int size = 2048;
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(rt);

            sun.transform.rotation = oldRot;
            sun.intensity = oldIntensity;
            RenderSettings.fog = oldFog;

            if (!AssetDatabase.IsValidFolder(TextureFactory.Folder)) AssetDatabase.CreateFolder("Assets", "Textures");
            const string path = TextureFactory.Folder + "/Minicarte.png";
            File.WriteAllBytes(Path.Combine(Directory.GetParent(Application.dataPath).FullName, path), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.maxTextureSize = 2048;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        [MenuItem("MapsGame/Régénérer la ville uniquement", priority = 21)]
        public static void RegenerateCity()
        {
            var old = GameObject.Find("VieuxLille");
            if (old != null) Object.DestroyImmediate(old);
            var city = new GameObject("VieuxLille");
            var result = CityGenerator.Generate(city.transform);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"[MapsGame] Ville régénérée : {result.Stats}");
        }
    }
}
