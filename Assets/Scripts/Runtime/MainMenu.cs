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
            [TextArea] public string description;   // français
            [TextArea] public string descriptionEn;
            public string sceneName;
            public Texture2D preview;
        }

        public string gameTitle = "MapsGame";
        public string tagline = "Conduire dans de vrais quartiers";
        public string taglineEn = "Drive through real neighbourhoods";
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
            UiKit.Shadowed(new Rect(0, H * 0.06f + 72, W, 32), Loc.T(taglineEn, tagline), UiKit.Subtitle);
            if (GUI.Button(new Rect(20, 20, 230, 42), Loc.ToggleLabel, UiKit.Button)) Loc.Toggle();

            // Cartes des villes : une rangée, taille adaptée à la fenêtre et au nombre de villes
            int n = cities.Length;
            float gap = n > 3 ? 22f : 40f;
            float cw = Mathf.Min(460f, (W - 80f - gap * (n - 1)) / n), ch = Mathf.Clamp(H * 0.56f, 330f, 430f);
            float total = n * cw + (n - 1) * gap;
            float x0 = (W - total) / 2f, y0 = Mathf.Max(H * 0.06f + 120f, (H - ch) * 0.55f);
            float imgH = ch * 0.42f;
            var bigStyle = Big(cw < 380f ? 20 : 26);
            var descStyle = Desc(cw < 380f ? 14 : 17);
            for (int i = 0; i < n; i++)
            {
                var c = cities[i];
                var r = new Rect(x0 + i * (cw + gap), y0, cw, ch);
                bool hover = r.Contains(Event.current.mousePosition);
                if (hover && Event.current.type == EventType.MouseMove) Select(i);
                bool sel = i == selected;
                if (sel) GUI.Box(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), GUIContent.none, UiKit.Selected);
                GUI.Box(r, GUIContent.none, UiKit.Panel);
                UiKit.DrawCover(new Rect(r.x, r.y, r.width, imgH), c.preview, 1f);
                UiKit.Shadowed(new Rect(r.x + 16, r.y + imgH + 6, r.width - 32, 30), $"<b>{c.cityName}</b>", bigStyle);
                GUI.Label(new Rect(r.x + 16, r.y + imgH + 34, r.width - 32, 22), c.districtName, descStyle);
                GUI.Label(new Rect(r.x + 16, r.y + imgH + 60, r.width - 32, ch - imgH - 130), Loc.T(c.descriptionEn, c.description), descStyle);
                if (GUI.Button(new Rect(r.x + 16, r.y + ch - 60, r.width - 32, 46), loading && sel ? Loc.T("Loading…", "Chargement…") : Loc.T("Play", "Jouer"), UiKit.Button))
                    Launch(i);
            }

            GUI.Label(new Rect(0, Mathf.Min(y0 + ch + 18, H - 56), W, 24), Loc.T("← → to choose · Enter to play · Esc in game to come back here", "← → pour choisir · Entrée pour jouer · Échap en jeu pour revenir ici"), UiKit.Small);
            if (GUI.Button(new Rect(W - 170, 20, 150, 42), Loc.T("Quit", "Quitter"), UiKit.Button))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
            GUI.Label(new Rect(0, H - 30, W, 22), Loc.T("Data: © OpenStreetMap contributors (ODbL) · © IGN BD TOPO and RGE ALTI · Mapzen Terrain Tiles",
                "Données : © contributeurs OpenStreetMap (ODbL) · © IGN BD TOPO et RGE ALTI · Mapzen Terrain Tiles"), UiKit.Small);
        }

        static GUIStyle big, desc;
        static GUIStyle Big(int size)
        {
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { richText = true };
                big.normal.textColor = Color.white;
            }
            big.fontSize = size;
            return big;
        }

        static GUIStyle Desc(int size)
        {
            if (desc == null)
            {
                desc = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true, alignment = TextAnchor.UpperLeft };
                desc.normal.textColor = new Color(1f, 1f, 1f, 0.88f);
            }
            desc.fontSize = size;
            return desc;
        }
    }
}
