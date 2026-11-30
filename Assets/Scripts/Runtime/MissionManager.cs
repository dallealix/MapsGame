using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MapsGame
{
    [Serializable]
    public class MissionPlace
    {
        public string name;
        public Vector3 position;
    }

    /// <summary>Mission décrite par la liste de ses étapes (noms de lieux).</summary>
    [Serializable]
    public class MissionDefinition
    {
        public string key;
        public string title;          // français
        public string description;    // français
        public string titleEn;
        public string descriptionEn;
        public string[] steps;
    }

    /// <summary>
    /// Missions chronométrées entre lieux réels du Vieux-Lille.
    /// Tab : liste des missions, 1 à 9 : lancer, Échap : abandonner.
    /// Les meilleurs temps sont gardés entre les parties.
    /// </summary>
    public class MissionManager : MonoBehaviour
    {
        public CarController car;
        public MissionPlace[] places = Array.Empty<MissionPlace>();
        public MissionDefinition[] definitions = Array.Empty<MissionDefinition>();
        [Tooltip("Identifiant de la ville, pour séparer les records.")]
        public string cityId = "VieuxLille";
        public string districtLabel = "le Vieux-Lille";
        public string districtLabelEn = "Vieux-Lille";
        public Material beaconMaterial;
        public float reachRadius = 9f;
        [Tooltip("Vitesse moyenne en ville utilisée pour calculer le temps imparti (km/h).")]
        public float referenceSpeedKmh = 26f;

        class Mission
        {
            public string Key, TitleFr, DescriptionFr, TitleEn, DescriptionEn;
            public string Title => Loc.T(TitleEn, TitleFr);
            public string Description => Loc.T(DescriptionEn, DescriptionFr);
            public List<MissionPlace> Steps = new List<MissionPlace>();
            public float TimeLimit;
        }

        enum State { Idle, Menu, Running, Result }

        readonly List<Mission> missions = new List<Mission>();
        State state = State.Idle;
        Mission current;
        int step;
        float elapsed;
        float resultTimer;
        string resultTitle, resultText;
        bool resultSuccess;
        GameObject beacon;
        GUIStyle title, text, big, small, box;
        Texture2D panel, arrow;

        /// <summary>Position de l'étape en cours (pour la minicarte), ou null.</summary>
        public Vector3? CurrentTarget => state == State.Running ? current.Steps[step].position : (Vector3?)null;

        void Start()
        {
            BuildMissions();
            beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beacon.name = "Balise de mission";
            Destroy(beacon.GetComponent<Collider>());
            beacon.transform.localScale = new Vector3(reachRadius * 1.2f, 30f, reachRadius * 1.2f);
            var r = beacon.GetComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (beaconMaterial != null) r.sharedMaterial = beaconMaterial;
            beacon.SetActive(false);
        }

        MissionPlace Place(string name)
        {
            foreach (var p in places) if (p.name == name) return p;
            return null;
        }

        void Add(MissionDefinition d)
        {
            var m = new Mission { Key = d.key, TitleFr = d.title, DescriptionFr = d.description, TitleEn = d.titleEn, DescriptionEn = d.descriptionEn };
            var stepNames = d.steps;
            foreach (var n in stepNames)
            {
                var p = Place(n);
                if (p == null) return; // lieu absent des données : mission ignorée
                m.Steps.Add(p);
            }
            float dist = 0f;
            for (int i = 1; i < m.Steps.Count; i++) dist += Vector3.Distance(m.Steps[i - 1].position, m.Steps[i].position);
            // Les rues ne sont pas droites : on compte 1,6 fois la distance à vol d'oiseau
            float seconds = dist * 1.6f / (referenceSpeedKmh / 3.6f) + 8f;
            m.TimeLimit = Mathf.Ceil(seconds / 5f) * 5f;
            missions.Add(m);
        }

        void BuildMissions()
        {
            missions.Clear();
            foreach (var d in definitions)
                if (d != null && d.steps != null && d.steps.Length >= 2)
                    Add(d);
        }

        string RecordKey(string key) => cityId == "VieuxLille" ? "mission_best_" + key : $"mission_best_{cityId}_{key}";

        /// <summary>Aucune mission ni liste ouverte (Échap peut servir au menu pause).</summary>
        public bool IsIdle => state == State.Idle;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            switch (state)
            {
                case State.Idle:
                    if (kb.tabKey.wasPressedThisFrame) state = State.Menu;
                    break;
                case State.Menu:
                    if (kb.tabKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame) { state = State.Idle; break; }
                    for (int i = 0; i < missions.Count && i < 9; i++)
                        if (kb[Key.Digit1 + i].wasPressedThisFrame || kb[Key.Numpad1 + i].wasPressedThisFrame)
                            StartMission(missions[i]);
                    break;
                case State.Running:
                    elapsed += Time.deltaTime;
                    if (kb.escapeKey.wasPressedThisFrame) { Finish(false, Loc.T("Mission abandoned", "Mission abandonnée")); break; }
                    var target = current.Steps[step].position;
                    var p = PlayerFocus.Current(car).position;
                    if (new Vector2(p.x - target.x, p.z - target.z).magnitude < reachRadius)
                    {
                        step++;
                        if (step >= current.Steps.Count) Finish(true, null);
                        else PlaceBeacon();
                    }
                    else if (elapsed > current.TimeLimit) Finish(false, Loc.T("Time's up", "Temps écoulé"));
                    break;
                case State.Result:
                    resultTimer -= Time.deltaTime;
                    if (resultTimer <= 0f || kb.tabKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
                        state = kb.tabKey.wasPressedThisFrame ? State.Menu : State.Idle;
                    break;
            }
        }

        void StartMission(Mission m)
        {
            PlayerFocus.ForceInCar();
            current = m;
            elapsed = 0f;
            step = 1;
            // Départ : la voiture est placée au premier lieu, tournée vers l'étape suivante
            var start = m.Steps[0].position;
            var dir = m.Steps[1].position - start; dir.y = 0f;
            car.Teleport(start + Vector3.up * 0.15f, Quaternion.LookRotation(dir.sqrMagnitude > 0.01f ? dir : Vector3.forward));
            PlaceBeacon();
            state = State.Running;
        }

        void PlaceBeacon()
        {
            beacon.SetActive(true);
            beacon.transform.position = current.Steps[step].position + Vector3.up * 30f;
        }

        void Finish(bool success, string reason)
        {
            beacon.SetActive(false);
            resultSuccess = success;
            resultTimer = 7f;
            state = State.Result;
            if (success)
            {
                string key = RecordKey(current.Key);
                float best = PlayerPrefs.GetFloat(key, float.MaxValue);
                bool record = elapsed < best;
                if (record) { PlayerPrefs.SetFloat(key, elapsed); PlayerPrefs.Save(); }
                resultTitle = record ? Loc.T("New record!", "Nouveau record !") : Loc.T("Mission complete", "Mission réussie");
                resultText = $"{current.Title}\n{Loc.T("Time", "Temps")} : {FormatTime(elapsed)}" +
                             (record ? "" : $"   ({Loc.T("best", "record")} : {FormatTime(best)})") +
                             $"\n{Loc.T("Time left", "Temps restant")} : {FormatTime(current.TimeLimit - elapsed)}";
            }
            else
            {
                resultTitle = reason;
                resultText = current.Title + "\n" + Loc.T("Press Tab to try again from the mission list.", "Tab pour réessayer depuis la liste des missions.");
            }
        }

        static string FormatTime(float s)
        {
            if (s < 0f) s = 0f;
            int m = Mathf.FloorToInt(s / 60f);
            return $"{m}:{s - m * 60f:00.0}";
        }

        // ------------------------------------------------------------------ Interface

        void Styles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, wordWrap = true };
            text = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.UpperCenter, wordWrap = true };
            big = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
            small = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.UpperLeft, wordWrap = true, richText = true };
            foreach (var s in new[] { title, text, big, small }) s.normal.textColor = Color.white;
            panel = new Texture2D(1, 1);
            panel.SetPixel(0, 0, new Color(0.05f, 0.05f, 0.07f, 0.78f));
            panel.Apply();
            box = new GUIStyle { normal = { background = panel } };
            arrow = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                float v = (31 - y) / 31f, u = Mathf.Abs(x / 31f - 0.5f) * 2f;
                arrow.SetPixel(x, y, u <= v * 0.95f && v > 0.05f ? new Color(1f, 0.82f, 0.1f) : Color.clear);
            }
            arrow.Apply();
        }

        void OnGUI()
        {
            Styles();
            float cx = Screen.width * 0.5f;

            if (state == State.Idle)
            {
                GUI.Label(new Rect(cx - 200, 12, 400, 24), Loc.T("Tab: missions", "Tab : missions"), text);
            }
            else if (state == State.Menu)
            {
                float w = 620, h = 90 + missions.Count * 62;
                var r = new Rect(cx - w / 2, Screen.height / 2f - h / 2, w, h);
                GUI.Box(r, GUIContent.none, box);
                GUI.Label(new Rect(r.x, r.y + 14, w, 32), Loc.T("Missions in " + districtLabelEn, "Missions dans " + districtLabel), title);
                for (int i = 0; i < missions.Count; i++)
                {
                    var m = missions[i];
                    float best = PlayerPrefs.GetFloat(RecordKey(m.Key), -1f);
                    string rec = best > 0f ? $"   {Loc.T("best", "record")} {FormatTime(best)}" : "";
                    GUI.Label(new Rect(r.x + 24, r.y + 60 + i * 62, w - 48, 60),
                        $"<b>{i + 1}. {m.Title}</b>   <color=#ffd34d>{FormatTime(m.TimeLimit)}</color><color=#9fe08f>{rec}</color>\n<size=13>{m.Description}</size>",
                        small);
                }
                GUI.Label(new Rect(r.x, r.yMax - 28, w, 24), Loc.T("Keys 1 to " + Mathf.Min(9, missions.Count) + " to start · Esc to close", "Touches 1 à " + Mathf.Min(9, missions.Count) + " pour lancer · Échap pour fermer"), text);
            }
            else if (state == State.Running)
            {
                var target = current.Steps[step];
                var p = PlayerFocus.Current(car).position;
                float dist = new Vector2(p.x - target.position.x, p.z - target.position.z).magnitude;
                float left = current.TimeLimit - elapsed;

                var r = new Rect(cx - 260, 8, 520, 118);
                GUI.Box(r, GUIContent.none, box);
                GUI.Label(new Rect(r.x, r.y + 6, r.width, 28), current.Title, text);
                var c = big.normal.textColor;
                if (left < 10f) big.normal.textColor = new Color(1f, 0.35f, 0.3f);
                GUI.Label(new Rect(r.x, r.y + 28, r.width, 44), FormatTime(left), big);
                big.normal.textColor = c;
                GUI.Label(new Rect(r.x, r.y + 76, r.width, 40),
                    $"{Loc.T("Stop", "Étape")} {step}/{current.Steps.Count - 1} : {target.name}  ({dist:0} m)", text);

                // Flèche de direction relative à la caméra
                var cam = Camera.main;
                if (cam != null)
                {
                    var to = target.position - cam.transform.position; to.y = 0f;
                    var fwd = cam.transform.forward; fwd.y = 0f;
                    float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
                    var m = GUI.matrix;
                    var pivot = new Vector2(cx, r.yMax + 34);
                    GUIUtility.RotateAroundPivot(angle, pivot);
                    GUI.DrawTexture(new Rect(pivot.x - 22, pivot.y - 22, 44, 44), arrow);
                    GUI.matrix = m;
                }
            }
            else if (state == State.Result)
            {
                var r = new Rect(cx - 260, Screen.height * 0.3f, 520, 150);
                GUI.Box(r, GUIContent.none, box);
                var c = title.normal.textColor;
                title.normal.textColor = resultSuccess ? new Color(0.6f, 1f, 0.5f) : new Color(1f, 0.5f, 0.4f);
                GUI.Label(new Rect(r.x, r.y + 16, r.width, 34), resultTitle, title);
                title.normal.textColor = c;
                GUI.Label(new Rect(r.x + 20, r.y + 58, r.width - 40, 90), resultText, text);
            }
        }
    }
}
