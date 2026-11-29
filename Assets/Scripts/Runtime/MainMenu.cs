using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MapsGame
{
    /// <summary>
    /// Menu principal : choix de la ville. Souris, ou ← → / Q D puis Entrée.
    /// L'aperçu de la ville sélectionnée remplit le fond de l'écran.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        [Serializable]
        public class CityEntry
        {
            public string cityName;     // Lille
            public string districtName; // Vieux-Lille
            [TextArea] public string description;
            public string sceneName;
            public Texture2D preview;
        }

        public string gameTitle = "MapsGame";
        public string tagline = "Conduire dans les vrais quartiers de France";
        public CityEntry[] cities = Array.Empty<CityEntry>();

        int selected;
        float fade = 1f;
        int shownBackground;
        bool loading;

        void Start()
        {
            Time.timeScale = 1f;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || cities.Length == 0 || loading) return;
            if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) Select((selected + cities.Length - 1) % cities.Length);
            if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) Select((selected + 1) % cities.Length);
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) Launch(selected);
            for (int i = 0; i < cities.Length && i < 9; i++)
                if (kb[Key.Digit1 + i].wasPressedThisFrame) Launch(i);
            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime * 2.5f);
        }

        void Select(int i)
        {
            if (i == selected) return;
            shownBackground = selected;
            selected = i;
            fade = 0f;
        }

        void Launch(int i)
        {
            if (loading || i < 0 || i >= cities.Length) return;
            loading = true;
            selected = i;
            SceneManager.LoadScene(cities[i].sceneName);
        }

        void OnGUI()
        {
            float W = Screen.width, H = Screen.height;
            GUI.DrawTexture(new Rect(0, 0, W, H), UiKit.White, ScaleMode.StretchToFill, true, 0, new Color(0.05f, 0.05f, 0.07f), 0, 0);
            if (cities.Length == 0) return;

            // Fond : aperçu de la ville sélectionnée (fondu enchaîné)
            var full = new Rect(0, 0, W, H);
            UiKit.DrawCover(full, cities[shownBackground].preview, 1f);
            UiKit.DrawCover(full, cities[selected].preview, fade);
            GUI.DrawTexture(full, UiKit.White, ScaleMode.StretchToFill, true, 0, new Color(0f, 0f, 0f, 0.35f), 0, 0);
            GUI.DrawTexture(new Rect(0, 0, W, H * 0.32f), UiKit.White, ScaleMode.StretchToFill, true, 0, new Color(0f, 0f, 0f, 0.35f), 0, 0);

            UiKit.Shadowed(new Rect(0, H * 0.06f, W, 70), gameTitle, UiKit.Title);
            UiKit.Shadowed(new Rect(0, H * 0.06f + 72, W, 32), tagline, UiKit.Subtitle);

            // Cartes des villes (taille adaptée à la fenêtre)
            float cw = Mathf.Min(460f, (W - 120f) / cities.Length - 30f), ch = Mathf.Clamp(H * 0.52f, 330f, 400f);
            float total = cities.Length * cw + (cities.Length - 1) * 40f;
            float x0 = (W - total) / 2f, y0 = Mathf.Max(H * 0.06f + 120f, (H - ch) * 0.55f);
            float imgH = ch - 200f;
            for (int i = 0; i < cities.Length; i++)
            {
                var c = cities[i];
                var r = new Rect(x0 + i * (cw + 40f), y0, cw, ch);
                bool hover = r.Contains(Event.current.mousePosition);
                if (hover && Event.current.type == EventType.MouseMove) Select(i);
                bool sel = i == selected;
                if (sel) GUI.Box(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), GUIContent.none, UiKit.Selected);
                GUI.Box(r, GUIContent.none, UiKit.Panel);
                UiKit.DrawCover(new Rect(r.x, r.y, r.width, imgH), c.preview, 1f);
                UiKit.Shadowed(new Rect(r.x + 20, r.y + imgH + 8, r.width - 40, 40), $"<b>{c.cityName}</b>  ·  {c.districtName}", Big());
                GUI.Label(new Rect(r.x + 20, r.y + imgH + 50, r.width - 40, 80), c.description, UiKit.Body);
                if (GUI.Button(new Rect(r.x + 20, r.y + ch - 64, r.width - 40, 48), loading && sel ? "Chargement…" : "Jouer", UiKit.Button))
                    Launch(i);
            }

            GUI.Label(new Rect(0, Mathf.Min(y0 + ch + 18, H - 56), W, 24), "← → pour choisir · Entrée pour jouer · Échap en jeu pour revenir ici", UiKit.Small);
            if (GUI.Button(new Rect(W - 170, 20, 150, 42), "Quitter", UiKit.Button))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
            GUI.Label(new Rect(0, H - 30, W, 22), "Données : © contributeurs OpenStreetMap (ODbL) · © IGN BD TOPO et RGE ALTI (Licence Ouverte)", UiKit.Small);
        }

        static GUIStyle big;
        static GUIStyle Big()
        {
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { fontSize = 26, richText = true };
                big.normal.textColor = Color.white;
            }
            return big;
        }
    }
}
