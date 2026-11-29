using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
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

        /// <summary>Crée la scène complète : ville, voiture, caméra, lumière, HUD. Utilisable sans interface.</summary>
        public static string BuildScene()
        {
            if (!File.Exists(GeneratedAssets.DataPath(CityGenerator.OsmFile))) DownloadData();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var city = new GameObject("VieuxLille");
            var spawn = CityGenerator.Generate(city.transform, out var stats);

            var car = CarBuilder.Build();
            car.transform.SetPositionAndRotation(spawn.Position, spawn.Rotation);

            var cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault();
            if (cam != null)
            {
                cam.nearClipPlane = 0.2f;
                cam.farClipPlane = 2500f;
                cam.fieldOfView = 60f;
                var follow = cam.gameObject.AddComponent<CarFollowCamera>();
                follow.target = car.transform;
                cam.transform.position = spawn.Position + spawn.Rotation * new Vector3(0f, 2.4f, -6.5f);
                cam.transform.LookAt(spawn.Position + Vector3.up);
            }

            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun != null)
            {
                sun.name = "Soleil";
                sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
                sun.intensity = 1.6f;
                sun.color = new Color(1f, 0.96f, 0.9f);
                sun.shadows = LightShadows.Soft;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0007f;
            RenderSettings.fogColor = new Color(0.72f, 0.77f, 0.83f);
            RenderSettings.ambientMode = AmbientMode.Skybox;

            var hud = new GameObject("HUD").AddComponent<GameHud>();
            hud.car = car.GetComponent<CarController>();

            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Scenes"));
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            string msg = $"[MapsGame] Scène Vieux-Lille construite : {stats}";
            Debug.Log(msg);
            return msg;
        }

        [MenuItem("MapsGame/Régénérer la ville uniquement", priority = 21)]
        public static void RegenerateCity()
        {
            var old = GameObject.Find("VieuxLille");
            if (old != null) Object.DestroyImmediate(old);
            var city = new GameObject("VieuxLille");
            CityGenerator.Generate(city.transform, out var stats);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"[MapsGame] Ville régénérée : {stats}");
        }
    }
}
