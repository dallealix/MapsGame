using System;
using UnityEngine;

namespace MapsGame
{
    [Serializable]
    public class WaterArea
    {
        public Vector2[] points;
        public float level;
        public Rect bounds;
    }

    /// <summary>
    /// Canaux et plans d'eau non roulables : si la voiture tombe à l'eau,
    /// elle est replacée au dernier endroit sûr. Les ponts restent praticables.
    /// </summary>
    public class WaterHazard : MonoBehaviour
    {
        public CarController car;
        public WaterArea[] areas = Array.Empty<WaterArea>();
        [Tooltip("Nom de l'objet parent des ponts : rouler dessus est toujours sûr.")]
        public string bridgeRootName = "Ponts";

        Vector3 safePos;
        Quaternion safeRot;
        float safeTimer, messageTimer;
        Transform bridges;
        GUIStyle style;

        void Start()
        {
            if (car != null) { safePos = car.transform.position; safeRot = car.transform.rotation; }
            var b = GameObject.Find(bridgeRootName);
            if (b != null) bridges = b.transform;
        }

        void Update()
        {
            if (car == null) return;
            messageTimer -= Time.deltaTime;
            var p = car.transform.position;
            var area = AreaAt(p);
            bool onBridge = OnBridge(p);

            if (area != null && !onBridge && p.y < area.level + 1.2f)
            {
                car.Teleport(safePos + Vector3.up * 0.3f, safeRot);
                messageTimer = 2.5f;
                return;
            }

            safeTimer -= Time.deltaTime;
            if (safeTimer <= 0f && area == null && car.IsGrounded && car.transform.up.y > 0.9f)
            {
                safeTimer = 0.5f;
                safePos = p;
                safeRot = Quaternion.Euler(0f, car.transform.eulerAngles.y, 0f);
            }
        }

        WaterArea AreaAt(Vector3 p)
        {
            var q = new Vector2(p.x, p.z);
            foreach (var a in areas)
                if (a.bounds.Contains(q) && Inside(q, a.points)) return a;
            return null;
        }

        bool OnBridge(Vector3 p)
        {
            if (bridges == null) return false;
            if (!Physics.Raycast(p + Vector3.up, Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false;
            return hit.collider.transform.IsChildOf(bridges);
        }

        static bool Inside(Vector2 p, Vector2[] ring)
        {
            bool inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var a = ring[i]; var b = ring[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        void OnGUI()
        {
            if (messageTimer <= 0f) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = 40, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                style.normal.textColor = new Color(0.6f, 0.85f, 1f);
            }
            GUI.Label(new Rect(0, Screen.height * 0.35f, Screen.width, 60), Loc.T("Splash! Back to the quay", "Plouf ! Retour sur le quai"), style);
        }
    }
}
