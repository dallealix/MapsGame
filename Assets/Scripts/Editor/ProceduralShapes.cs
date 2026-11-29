using System.Collections.Generic;
using UnityEngine;

namespace MapsGame.EditorTools
{
    /// <summary>Formes simples en low-poly (troncs, feuillages).</summary>
    public static class ProceduralShapes
    {
        /// <summary>Cylindre de rayon r, base à y=0, hauteur h, sans fond.</summary>
        public static Mesh Cylinder(int sides, float r, float h)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(dir * r); n.Add(dir); uv.Add(new Vector2(i / (float)sides, 0f));
                v.Add(dir * r + Vector3.up * h); n.Add(dir); uv.Add(new Vector2(i / (float)sides, 1f));
            }
            for (int i = 0; i < sides; i++)
            {
                int b0 = i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                t.Add(b0); t.Add(t0); t.Add(t1);
                t.Add(b0); t.Add(t1); t.Add(b1);
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Sphère UV centrée à l'origine.</summary>
        public static Mesh Sphere(int segments, int rings, float r)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int y = 0; y <= rings; y++)
            {
                float phi = Mathf.PI * y / rings;
                for (int x = 0; x <= segments; x++)
                {
                    float theta = 2f * Mathf.PI * x / segments;
                    var d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                    v.Add(d * r); n.Add(d); uv.Add(new Vector2(x / (float)segments, 1f - y / (float)rings));
                }
            }
            int row = segments + 1;
            for (int y = 0; y < rings; y++)
            for (int x = 0; x < segments; x++)
            {
                int a = y * row + x, b = a + 1, c = a + row, d = c + 1;
                t.Add(a); t.Add(b); t.Add(c);
                t.Add(b); t.Add(d); t.Add(c);
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
