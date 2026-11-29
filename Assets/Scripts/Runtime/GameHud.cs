using UnityEngine;
using UnityEngine.InputSystem;

namespace MapsGame
{
    /// <summary>Affichage minimal : vitesse, aide des touches et mentions des sources de données.</summary>
    public class GameHud : MonoBehaviour
    {
        public CarController car;
        bool showHelp = true;
        GUIStyle speedStyle, textStyle, smallStyle;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame) showHelp = !showHelp;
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
                Shadowed(r, $"{car.SpeedKmh:0} km/h", speedStyle);
            }

            if (showHelp)
            {
                const string help =
                    "Z / ↑  accélérer\n" +
                    "S / ↓  freiner, reculer\n" +
                    "Q D / ← →  tourner\n" +
                    "Espace  frein à main\n" +
                    "R  remettre sur les roues\n" +
                    "Retour arrière  revenir au départ\n" +
                    "Tab  missions\n" +
                    "L  phares · M  grande carte\n" +
                    "T  accélérer le temps · N  jour / nuit\n" +
                    "H  masquer l'aide";
                Shadowed(new Rect(16, 12, 360, 230), help, textStyle);
            }

            Shadowed(new Rect(12, Screen.height - 26, 700, 22),
                "Données : © contributeurs OpenStreetMap (ODbL) · © IGN BD TOPO (Licence Ouverte)", smallStyle);
        }

        static void Shadowed(Rect r, string text, GUIStyle style)
        {
            var c = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
            style.normal.textColor = c;
            GUI.Label(r, text, style);
        }
    }
}
