using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MapsGame
{
    /// <summary>Affichage en jeu : vitesse, aide des touches, mentions des sources et menu pause (Échap).</summary>
    public class GameHud : MonoBehaviour
    {
        public const string MainMenuScene = "MainMenu";

        public CarController car;
        bool showHelp = true;
        bool paused;
        bool missionsIdleLastFrame = true;
        MissionManager missions;
        GUIStyle speedStyle, textStyle, smallStyle;

        public bool Paused => paused;

        void Start()
        {
            missions = FindFirstObjectByType<MissionManager>();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.hKey.wasPressedThisFrame && !paused) showHelp = !showHelp;

            // Échap ouvre la pause seulement si Échap ne sert pas déjà aux missions
            if (kb.escapeKey.wasPressedThisFrame && (paused || missions == null || missionsIdleLastFrame))
                SetPaused(!paused);
        }

        void LateUpdate()
        {
            if (missions != null) missionsIdleLastFrame = missions.IsIdle;
        }

        void SetPaused(bool p)
        {
            paused = p;
            Time.timeScale = p ? 0f : 1f;
            AudioListener.pause = p;
        }

        void OnDestroy()
        {
            if (paused) Time.timeScale = 1f;
        }

        void OnGUI()
        {
            if (speedStyle == null)
            {
                speedStyle = new GUIStyle(GUI.skin.label) { fontSize = 42, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
                textStyle = new GUIStyle(GUI.skin.label) { fontSize = 16 };
                smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.LowerLeft };
                speedStyle.normal.textColor = Color.white;
                textStyle.normal.textColor = Color.white;
                smallStyle.normal.textColor = new Color(1f, 1f, 1f, 0.8f);
            }

            if (car != null)
            {
                var r = new Rect(Screen.width - 260, Screen.height - 80, 240, 60);
                UiKit.Shadowed(r, $"{car.SpeedKmh:0} km/h", speedStyle);
            }

            if (showHelp && !paused)
            {
                const string help =
                    "Z / ↑  accélérer\n" +
                    "S / ↓  freiner, reculer\n" +
                    "Q D / ← →  tourner\n" +
                    "Espace  frein à main\n" +
                    "R  remettre sur les roues\n" +
                    "Retour arrière  revenir au départ\n" +
                    "Tab  missions · Échap  pause\n" +
                    "L  phares · M  grande carte\n" +
                    "T  accélérer le temps · N  jour / nuit\n" +
                    "H  masquer l'aide";
                UiKit.Shadowed(new Rect(16, 12, 360, 230), help, textStyle);
            }

            UiKit.Shadowed(new Rect(12, Screen.height - 26, 760, 22),
                "Données : © contributeurs OpenStreetMap (ODbL) · © IGN BD TOPO et RGE ALTI (Licence Ouverte)", smallStyle);

            if (paused) DrawPause();
        }

        void DrawPause()
        {
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), UiKit.White, ScaleMode.StretchToFill, true, 0,
                new Color(0f, 0f, 0f, 0.55f), 0, 0);
            float w = 420, h = 340;
            var r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.Box(r, GUIContent.none, UiKit.Panel);
            var city = CityInfo.Current;
            UiKit.Shadowed(new Rect(r.x, r.y + 18, w, 50), "Pause", UiKit.Subtitle);
            if (city != null) GUI.Label(new Rect(r.x, r.y + 60, w, 24), $"{city.cityName} · {city.districtName}", UiKit.Small);

            float bx = r.x + 50, bw = w - 100, by = r.y + 110;
            if (GUI.Button(new Rect(bx, by, bw, 52), "Reprendre", UiKit.Button)) SetPaused(false);
            if (GUI.Button(new Rect(bx, by + 66, bw, 52), "Menu principal", UiKit.Button))
            {
                SetPaused(false);
                SceneManager.LoadScene(MainMenuScene);
            }
            if (GUI.Button(new Rect(bx, by + 132, bw, 52), "Quitter le jeu", UiKit.Button))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }
    }
}
