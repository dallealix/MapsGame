using UnityEngine;
using UnityEngine.InputSystem;

namespace MapsGame
{
    /// <summary>
    /// Minicarte orientée nord, à partir d'une vue aérienne précalculée de la ville.
    /// M : agrandir / réduire.
    /// </summary>
    public class Minimap : MonoBehaviour
    {
        public Texture2D mapTexture;
        [Tooltip("Coin sud-ouest de la carte (x, z) en mètres.")]
        public Vector2 worldMin;
        [Tooltip("Côté de la carte en mètres.")]
        public float worldSize = 1500f;
        public CarController car;
        public MissionManager missions;
        public float viewRadius = 160f;
        public float sizePixels = 230f;

        Texture2D arrow, dot, frame;
        bool large;

        void Start()
        {
            arrow = MakeArrow(48);
            dot = MakeDot(24, new Color(1f, 0.82f, 0.1f));
            frame = new Texture2D(1, 1);
            frame.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.55f));
            frame.Apply();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame) large = !large;
        }

        void OnGUI()
        {
            if (mapTexture == null || car == null) return;
            float size = large ? Mathf.Min(Screen.height - 120f, 620f) : sizePixels;
            float radius = large ? viewRadius * 2.6f : viewRadius;
            var rect = new Rect(16f, Screen.height - size - 40f, size, size);
            GUI.DrawTexture(new Rect(rect.x - 3, rect.y - 3, rect.width + 6, rect.height + 6), frame);

            var player = PlayerFocus.Current(car);
            var p = player.position;
            var center = new Vector2((p.x - worldMin.x) / worldSize, (p.z - worldMin.y) / worldSize);
            float r = radius / worldSize;
            GUI.DrawTextureWithTexCoords(rect, mapTexture, new Rect(center.x - r, center.y - r, 2 * r, 2 * r));

            // Objectif de mission
            if (missions != null && missions.CurrentTarget.HasValue)
            {
                var t = missions.CurrentTarget.Value;
                var rel = new Vector2(t.x - p.x, t.z - p.z) / radius; // -1..1
                if (rel.magnitude > 0.92f) rel = rel.normalized * 0.92f;
                var pos = rect.center + new Vector2(rel.x, -rel.y) * (size * 0.5f);
                GUI.DrawTexture(new Rect(pos.x - 9, pos.y - 9, 18, 18), dot);
            }

            // Voiture (flèche tournée selon le cap)
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(player.eulerAngles.y, rect.center);
            GUI.DrawTexture(new Rect(rect.center.x - 11, rect.center.y - 11, 22, 22), arrow);
            GUI.matrix = m;
        }

        static Texture2D MakeArrow(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                // triangle pointant vers le haut de l'écran (ligne 0 = bas de la texture)
                float v = y / (float)(s - 1), u = Mathf.Abs(x / (float)(s - 1) - 0.5f) * 2f;
                bool inside = u <= v * 0.9f && v > 0.05f && !(v < 0.35f && u < (0.35f - v) * 1.6f);
                bool edge = inside && (u > v * 0.9f - 0.12f || v < 0.12f);
                t.SetPixel(x, s - 1 - y, inside ? (edge ? Color.white : new Color(0.9f, 0.1f, 0.1f)) : Color.clear);
            }
            t.Apply();
            return t;
        }

        static Texture2D MakeDot(int s, Color c)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false);
            float r = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                t.SetPixel(x, y, d < r - 3 ? c : d < r - 1 ? Color.black : Color.clear);
            }
            t.Apply();
            return t;
        }
    }
}
