using System;
using UnityEngine;

namespace MapsGame
{
    /// <summary>
    /// Éclairage public : un petit groupe de vraies lumières est déplacé
    /// sur les lampadaires les plus proches de la caméra (les autres brillent seulement).
    /// </summary>
    public class StreetLightPool : MonoBehaviour
    {
        public Vector3[] lampPositions = Array.Empty<Vector3>();
        public int poolSize = 28;
        public float range = 22f;
        public float intensity = 28f;
        public Color color = new Color(1f, 0.78f, 0.52f);
        public float refreshInterval = 0.25f;

        [Tooltip("Toujours allumé (tunnels), sinon suit le cycle jour/nuit.")]
        public bool alwaysOn;

        [NonSerialized] public float Level;

        Light[] pool;
        Transform viewer;
        float timer;
        int[] order;
        float[] dist;

        void Start()
        {
            pool = new Light[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                var go = new GameObject("Lumière " + i);
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = range;
                l.color = color;
                l.shadows = LightShadows.None;
                l.enabled = false;
                pool[i] = l;
            }
            order = new int[lampPositions.Length];
            dist = new float[lampPositions.Length];
        }

        void Update()
        {
            if (viewer == null && Camera.main != null) viewer = Camera.main.transform;
            if (alwaysOn) Level = 1f;
            bool on = Level > 0.02f && viewer != null && lampPositions.Length > 0;
            if (!on)
            {
                foreach (var l in pool) if (l.enabled) l.enabled = false;
                return;
            }

            timer -= Time.deltaTime;
            if (timer <= 0f)
            {
                timer = refreshInterval;
                var p = viewer.position;
                for (int i = 0; i < lampPositions.Length; i++)
                {
                    order[i] = i;
                    dist[i] = (lampPositions[i] - p).sqrMagnitude;
                }
                Array.Sort(dist, order);
                for (int i = 0; i < pool.Length; i++)
                {
                    if (i < order.Length) pool[i].transform.position = lampPositions[order[i]];
                    pool[i].enabled = i < order.Length;
                }
            }
            foreach (var l in pool) l.intensity = intensity * Level;
        }
    }
}
