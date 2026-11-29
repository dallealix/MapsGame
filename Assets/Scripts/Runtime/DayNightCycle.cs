using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace MapsGame
{
    /// <summary>
    /// Cycle jour/nuit : course du soleil, lune, ciel, ambiance, brouillard,
    /// fenêtres et lampadaires allumés la nuit, phares automatiques.
    /// T : accélérer le temps (×60). N : passer directement au jour ou à la nuit.
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        [Header("Temps")]
        [Range(0f, 24f)] public float timeOfDay = 10f;
        [Tooltip("Durée d'une journée complète, en minutes réelles.")]
        public float dayLengthMinutes = 24f;
        public float fastForwardScale = 60f;

        [Header("Lumières")]
        public Light sun;
        public float sunIntensity = 1.6f;
        public float moonIntensity = 0.3f;
        public float sunYaw = -35f;

        [Header("Matériaux allumés la nuit")]
        public Material[] windowMaterials;
        public Material lampMaterial;
        public Color windowEmission = new Color(1f, 0.74f, 0.45f);
        public float windowIntensity = 2.4f;
        public Color lampEmission = new Color(1f, 0.8f, 0.55f);
        public float lampIntensity = 8f;

        [Header("Liens")]
        public CarController car;
        public StreetLightPool streetLights;

        Light moon;
        Material sky;
        readonly List<Material> windowsRuntime = new List<Material>();
        Material lampRuntime;
        bool fast;
        GUIStyle clockStyle;

        /// <summary>0 en plein jour, 1 en pleine nuit.</summary>
        public float Night { get; private set; }

        void Start()
        {
            // Copies des matériaux pour ne pas modifier les fichiers du projet en jouant
            var map = new Dictionary<Material, Material>();
            if (windowMaterials != null)
                foreach (var m in windowMaterials)
                    if (m != null && !map.ContainsKey(m)) { var c = new Material(m); map[m] = c; windowsRuntime.Add(c); }
            if (lampMaterial != null) { lampRuntime = new Material(lampMaterial); map[lampMaterial] = lampRuntime; }
            // L'éditeur coupe le mot-clé d'émission des matériaux dont l'émission est noire : on le réactive
            foreach (var m in map.Values)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }

            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && map.TryGetValue(mats[i], out var rep)) { mats[i] = rep; changed = true; }
                if (changed) r.sharedMaterials = mats;
            }

            if (RenderSettings.skybox != null)
            {
                sky = new Material(RenderSettings.skybox);
                RenderSettings.skybox = sky;
            }
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;

            var moonGo = new GameObject("Lune");
            moonGo.transform.SetParent(transform, false);
            moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.62f, 0.72f, 1f);
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.6f;
            moonGo.transform.rotation = Quaternion.Euler(50f, sunYaw + 160f, 0f);

            Apply();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.tKey.wasPressedThisFrame) fast = !fast;
                if (kb.nKey.wasPressedThisFrame) timeOfDay = Night > 0.5f ? 9f : 21.5f;
            }
            float hoursPerSecond = 24f / Mathf.Max(0.1f, dayLengthMinutes * 60f) * (fast ? fastForwardScale : 1f);
            timeOfDay = Mathf.Repeat(timeOfDay + Time.deltaTime * hoursPerSecond, 24f);
            Apply();
        }

        void Apply()
        {
            // 6 h : lever à l'est ; 12 h : zénith (bas à nos latitudes) ; 18 h : coucher
            float angle = (timeOfDay - 6f) / 12f * 180f;
            float elevation = Mathf.Sin(angle * Mathf.Deg2Rad);         // >0 le jour
            float maxElevation = 55f;                                    // soleil de Lille, environ
            float day = Smooth(-0.08f, 0.3f, elevation);
            Night = 1f - Smooth(-0.1f, 0.12f, elevation);

            if (sun != null)
            {
                float pitch = Mathf.Max(elevation, -0.2f) * maxElevation;
                float yaw = sunYaw + Mathf.Lerp(-80f, 80f, Mathf.Clamp01(angle / 180f));
                sun.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
                sun.intensity = sunIntensity * day;
                var low = new Color(1f, 0.55f, 0.32f);
                var high = new Color(1f, 0.96f, 0.9f);
                sun.color = Color.Lerp(low, high, Smooth(0.05f, 0.5f, elevation));
                sun.enabled = sun.intensity > 0.01f;
            }
            if (moon != null)
            {
                moon.intensity = moonIntensity * Night;
                moon.enabled = moon.intensity > 0.01f;
            }

            var skyDay = new Color(0.55f, 0.66f, 0.82f); var skyNight = new Color(0.11f, 0.13f, 0.22f);
            var eqDay = new Color(0.62f, 0.62f, 0.6f); var eqNight = new Color(0.1f, 0.1f, 0.14f);
            var groundDay = new Color(0.32f, 0.29f, 0.26f); var groundNight = new Color(0.04f, 0.04f, 0.05f);
            float dusk = Smooth(-0.1f, 0.15f, elevation) * (1f - Smooth(0.15f, 0.4f, elevation));
            RenderSettings.ambientSkyColor = Color.Lerp(skyNight, skyDay, day);
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(eqNight, eqDay, day), new Color(0.75f, 0.5f, 0.35f), dusk * 0.5f);
            RenderSettings.ambientGroundColor = Color.Lerp(groundNight, groundDay, day);
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(new Color(0.05f, 0.06f, 0.09f), new Color(0.72f, 0.77f, 0.83f), day),
                new Color(0.85f, 0.6f, 0.45f), dusk * 0.6f);
            if (sky != null)
            {
                sky.SetFloat("_Exposure", Mathf.Lerp(0.3f, 1.25f, day));
                sky.SetFloat("_AtmosphereThickness", Mathf.Lerp(1.0f, 1.25f, dusk));
            }

            foreach (var m in windowsRuntime) m.SetColor("_EmissionColor", windowEmission * (windowIntensity * Night));
            if (lampRuntime != null) lampRuntime.SetColor("_EmissionColor", lampEmission * (lampIntensity * Night));
            if (streetLights != null) streetLights.Level = Night;
            if (car != null) car.SetAutoLights(Night > 0.45f);
        }

        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

        void OnGUI()
        {
            if (clockStyle == null)
            {
                clockStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
                clockStyle.normal.textColor = Color.white;
            }
            int h = Mathf.FloorToInt(timeOfDay), m = Mathf.FloorToInt((timeOfDay - h) * 60f);
            string text = $"{h:00}:{m:00}" + (fast ? "  ×" + fastForwardScale : "");
            var r = new Rect(Screen.width - 220, 12, 200, 30);
            var c = clockStyle.normal.textColor;
            clockStyle.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, clockStyle);
            clockStyle.normal.textColor = c;
            GUI.Label(r, text, clockStyle);
        }
    }
}
