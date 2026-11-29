using System.Collections.Generic;
using UnityEngine;

namespace MapsGame
{
    /// <summary>
    /// Pilote automatique simple (poursuite de points) : suit une liste de points à vitesse réduite.
    /// Sert aux essais automatiques des rampes et pourra servir à la circulation.
    /// </summary>
    public class CarAutopilot : MonoBehaviour
    {
        public CarController car;
        public List<Vector3> path = new List<Vector3>();
        public float targetSpeedKmh = 18f;
        public float lookAhead = 4.5f;

        public int Index { get; private set; }
        public bool Finished { get; private set; }
        public float StuckTime { get; private set; }
        public float MinY { get; private set; } = float.MaxValue;

        public void Begin(List<Vector3> points)
        {
            path = points;
            Index = 0;
            Finished = false;
            StuckTime = 0f;
            MinY = float.MaxValue;
        }

        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);

        void Update()
        {
            if (car == null || path == null || path.Count == 0 || Finished) return;
            var p = car.transform.position;
            MinY = Mathf.Min(MinY, p.y);
            while (Index < path.Count - 1 && (Flat(path[Index]) - Flat(p)).magnitude < lookAhead) Index++;
            var target = path[Index];
            if (Index == path.Count - 1 && (Flat(target) - Flat(p)).magnitude < 2.5f)
            {
                Finished = true;
                car.SetInput(0f, 1f, 0f, false);
                return;
            }
            var local = car.transform.InverseTransformPoint(target);
            float steer = Mathf.Clamp(Mathf.Atan2(local.x, local.z) / (car.maxSteerAngle * Mathf.Deg2Rad), -1f, 1f);
            float v = car.SpeedKmh;
            car.SetInput(v < targetSpeedKmh ? 0.55f : 0f, v > targetSpeedKmh + 6f ? 0.5f : 0f, steer, false);
            StuckTime = v < 1.5f ? StuckTime + Time.deltaTime : 0f;
        }
    }
}
