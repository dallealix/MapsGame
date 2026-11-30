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
        GUIStyle speedStyle, textStyle, smallStyle, centerStyle;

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
                centerStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                centerStyle.normal.textColor = Color.white;
                speedStyle.normal.textColor = Color.white;
                textStyle.normal.textColor = Color.white;
                smallStyle.normal.textColor = new Color(1f, 1f, 1f, 0.8f);
            }

            if (car != null && !PlayerFocus.OnFoot)
            {
                var r = new Rect(Screen.width - 260, Screen.height - 80, 240, 60);
                UiKit.Shadowed(r, $"{car.SpeedKmh:0} km/h", speedStyle);
            }
            if (PlayerFocus.CanEnterCar)
                UiKit.Shadowed(new Rect(0, Screen.height * 0.62f, Screen.width, 30), Loc.T("Press F to get in the car", "F pour monter dans la voiture"), centerStyle);

            if (showHelp && !paused)
            {
                bool onFoot = PlayerFocus.OnFoot;
                string help = Loc.IsFrench
                    ? (onFoot
                        ? "Z / ↑  avancer · S / ↓  reculer\nQ D / ← →  tourner\nMaj  courir · Espace  sauter\nF  remonter dans la voiture\n"
                        : "Z / ↑  accélérer\nS / ↓  freiner, reculer\nQ D / ← →  tourner\nEspace  frein à main\nR  remettre sur les roues\nRetour arrière  revenir au départ\nF  descendre de la voiture\n") +
                      "Clic droit + souris  regarder autour · molette  zoom\nTab  missions · Échap  pause\nL  phares · M  grande carte\nT  accélérer le temps · N  jour / nuit\nH  masquer l'aide"
                    : (onFoot
                        ? "W / ↑  walk · S / ↓  back\nA D / ← →  turn\nShift  run · Space  jump\nF  get back in the car\n"
                        : "W / ↑  accelerate\nS / ↓  brake, reverse\nA D / ← →  steer\nSpace  handbrake\nR  flip the car back\nBackspace  back to start\nF  get out of the car\n") +
                      "Right click + mouse  look around · wheel  zoom\nTab  missions · Esc  pause\nL  headlights · M  big map\nT  speed up time · N  day / night\nH  hide help";
                UiKit.Shadowed(new Rect(16, 12, 460, 270), help, textStyle);
            }

            UiKit.Shadowed(new Rect(12, Screen.height - 26, 760, 22),
                Attribution(), smallStyle);

            if (paused) DrawPause();
        }

        public static string Attribution()
        {
            var city = CityInfo.Current;
            bool france = city == null || city.inFrance;
            return Loc.T("Data: © OpenStreetMap contributors (ODbL)", "Données : © contributeurs OpenStreetMap (ODbL)") +
                   (france ? Loc.T(" · © IGN BD TOPO and RGE ALTI (Licence Ouverte)", " · © IGN BD TOPO et RGE ALTI (Licence Ouverte)")
                           : Loc.T(" · Elevation: Mapzen Terrain Tiles (AWS Open Data)", " · Relief : Mapzen Terrain Tiles (AWS Open Data)"));
        }

        void DrawPause()
        {
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), UiKit.White, ScaleMode.StretchToFill, true, 0,
                new Color(0f, 0f, 0f, 0.55f), 0, 0);
            float w = 420, h = 380;
            var r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.Box(r, GUIContent.none, UiKit.Panel);
            var city = CityInfo.Current;
            UiKit.Shadowed(new Rect(r.x, r.y + 18, w, 50), "Pause", UiKit.Subtitle);
            if (city != null) GUI.Label(new Rect(r.x, r.y + 60, w, 24), $"{city.cityName} · {city.districtName}", UiKit.Small);

            float bx = r.x + 50, bw = w - 100, by = r.y + 100;
            if (GUI.Button(new Rect(bx, by, bw, 46), Loc.T("Resume", "Reprendre"), UiKit.Button)) SetPaused(false);
            if (GUI.Button(new Rect(bx, by + 56, bw, 46), Loc.ToggleLabel, UiKit.Button)) Loc.Toggle();
            if (GUI.Button(new Rect(bx, by + 112, bw, 46), Loc.T("Main menu", "Menu principal"), UiKit.Button))
            {
                SetPaused(false);
                SceneManager.LoadScene(MainMenuScene);
            }
            if (GUI.Button(new Rect(bx, by + 168, bw, 46), Loc.T("Quit game", "Quitter le jeu"), UiKit.Button))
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
