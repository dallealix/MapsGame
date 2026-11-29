using UnityEngine;

namespace MapsGame
{
    /// <summary>Styles d'interface communs (menu principal, pause) : panneaux sombres, boutons, titres.</summary>
    public static class UiKit
    {
        public static readonly Color Accent = new Color(0.95f, 0.72f, 0.25f);
        static GUIStyle title, subtitle, body, small, button, panel, selected;
        static Texture2D white;

        public static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        public static Texture2D White => white != null ? white : (white = Solid(Color.white));

        static void Init()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 56, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = Color.white;
            subtitle = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            subtitle.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
            body = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true, alignment = TextAnchor.UpperLeft, richText = true };
            body.normal.textColor = new Color(1f, 1f, 1f, 0.9f);
            small = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.7f);
            button = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, border = new RectOffset(0, 0, 0, 0) };
            button.normal.background = Solid(new Color(0.12f, 0.12f, 0.14f, 0.92f));
            button.hover.background = Solid(new Color(0.95f, 0.72f, 0.25f, 0.95f));
            button.active.background = Solid(new Color(0.8f, 0.58f, 0.15f, 1f));
            button.focused.background = button.normal.background;
            button.normal.textColor = Color.white;
            button.hover.textColor = new Color(0.08f, 0.08f, 0.08f);
            button.active.textColor = new Color(0.08f, 0.08f, 0.08f);
            panel = new GUIStyle { normal = { background = Solid(new Color(0.04f, 0.04f, 0.06f, 0.82f)) } };
            selected = new GUIStyle { normal = { background = Solid(Accent) } };
        }

        public static GUIStyle Title { get { Init(); return title; } }
        public static GUIStyle Subtitle { get { Init(); return subtitle; } }
        public static GUIStyle Body { get { Init(); return body; } }
        public static GUIStyle Small { get { Init(); return small; } }
        public static GUIStyle Button { get { Init(); return button; } }
        public static GUIStyle Panel { get { Init(); return panel; } }
        public static GUIStyle Selected { get { Init(); return selected; } }

        public static void Shadowed(Rect r, string text, GUIStyle style)
        {
            var c = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
            style.normal.textColor = c;
            GUI.Label(r, text, style);
        }

        /// <summary>Dessine une image en la recadrant pour remplir le rectangle (comme « cover » en CSS).</summary>
        public static void DrawCover(Rect r, Texture tex, float alpha = 1f)
        {
            if (tex == null) return;
            float ra = r.width / r.height, ta = tex.width / (float)tex.height;
            var uv = ra > ta ? new Rect(0f, 0.5f - ta / ra * 0.5f, 1f, ta / ra) : new Rect(0.5f - ra / ta * 0.5f, 0f, ra / ta, 1f);
            var c = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, alpha);
            GUI.DrawTextureWithTexCoords(r, tex, uv);
            GUI.color = c;
        }
    }
}
