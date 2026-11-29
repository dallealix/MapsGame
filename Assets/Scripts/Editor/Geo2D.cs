using System.Collections.Generic;
using UnityEngine;

namespace MapsGame.EditorTools
{
    /// <summary>Outils de géométrie 2D (plan XZ) : anneaux, aires, triangulation avec trous.</summary>
    public static class Geo2D
    {
        public static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        public static float SignedArea(List<Vector2> ring)
        {
            float a = 0f;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                a += (ring[j].x * ring[i].y) - (ring[i].x * ring[j].y);
            return a * 0.5f;
        }

        public static Rect BoundsOf(List<List<Vector2>> rings)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var r in rings)
            foreach (var p in r) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public static bool PointInPolygon(Vector2 p, List<Vector2> ring)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var a = ring[i]; var b = ring[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>Supprime le point de fermeture et les doublons consécutifs.</summary>
        public static List<Vector2> CleanRing(List<Vector2> ring)
        {
            var res = new List<Vector2>(ring.Count);
            foreach (var p in ring)
                if (res.Count == 0 || (res[res.Count - 1] - p).sqrMagnitude > 1e-6f) res.Add(p);
            while (res.Count > 1 && (res[0] - res[res.Count - 1]).sqrMagnitude <= 1e-6f) res.RemoveAt(res.Count - 1);
            // retire les points alignés
            for (int i = res.Count - 1; i >= 0 && res.Count > 3; i--)
            {
                var a = res[(i - 1 + res.Count) % res.Count];
                var b = res[i];
                var c = res[(i + 1) % res.Count];
                if (Mathf.Abs(Cross(b - a, c - b)) < 1e-5f) res.RemoveAt(i);
            }
            return res;
        }

        /// <summary>Assemble des morceaux de lignes en anneaux fermés (membres de relations).</summary>
        public static List<List<Vector2>> AssembleRings(List<List<Vector2>> parts)
        {
            const float tol = 0.05f * 0.05f;
            var open = new List<List<Vector2>>();
            foreach (var p in parts) if (p.Count >= 2) open.Add(new List<Vector2>(p));
            var rings = new List<List<Vector2>>();

            bool Near(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < tol;
            bool Closed(List<Vector2> r) => r.Count >= 4 && Near(r[0], r[r.Count - 1]);

            while (open.Count > 0)
            {
                var cur = open[0];
                open.RemoveAt(0);
                bool progress = true;
                while (!Closed(cur) && progress)
                {
                    progress = false;
                    for (int j = 0; j < open.Count; j++)
                    {
                        var p = open[j];
                        if (Near(cur[cur.Count - 1], p[0])) { cur.AddRange(p.GetRange(1, p.Count - 1)); }
                        else if (Near(cur[cur.Count - 1], p[p.Count - 1])) { p.Reverse(); cur.AddRange(p.GetRange(1, p.Count - 1)); }
                        else if (Near(cur[0], p[p.Count - 1])) { cur.InsertRange(0, p.GetRange(0, p.Count - 1)); }
                        else if (Near(cur[0], p[0])) { p.Reverse(); cur.InsertRange(0, p.GetRange(0, p.Count - 1)); }
                        else continue;
                        open.RemoveAt(j);
                        progress = true;
                        break;
                    }
                }
                if (Closed(cur)) rings.Add(cur);
            }
            return rings;
        }

        /// <summary>
        /// Triangule un polygone avec trous (découpage d'oreilles + ponts vers les trous).
        /// Renvoie les sommets utilisés et des triangles orientés dans le sens antihoraire (plan XZ).
        /// </summary>
        public static bool Triangulate(List<Vector2> outerRaw, List<List<Vector2>> holesRaw,
            List<Vector2> verts, List<int> tris)
        {
            verts.Clear();
            tris.Clear();
            var outer = CleanRing(outerRaw);
            if (outer.Count < 3) return false;
            if (SignedArea(outer) < 0f) outer.Reverse();

            var poly = new List<Vector2>(outer);
            if (holesRaw != null && holesRaw.Count > 0)
            {
                var holes = new List<List<Vector2>>();
                foreach (var h in holesRaw)
                {
                    var c = CleanRing(h);
                    if (c.Count < 3) continue;
                    if (SignedArea(c) > 0f) c.Reverse();
                    holes.Add(c);
                }
                holes.Sort((a, b) => MaxX(b).CompareTo(MaxX(a)));
                foreach (var h in holes) BridgeHole(poly, h);
            }

            verts.AddRange(poly);
            EarClip(poly, tris);
            return tris.Count > 0;
        }

        static float MaxX(List<Vector2> r)
        {
            float m = float.MinValue;
            foreach (var p in r) m = Mathf.Max(m, p.x);
            return m;
        }

        static void BridgeHole(List<Vector2> poly, List<Vector2> hole)
        {
            int mi = 0;
            for (int i = 1; i < hole.Count; i++) if (hole[i].x > hole[mi].x) mi = i;
            var m = hole[mi];

            // Rayon vers +X : arête du polygone la plus proche
            float bestX = float.MaxValue;
            int bestEdge = -1;
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Count];
                if ((a.y > m.y) == (b.y > m.y)) continue;
                float x = a.x + (m.y - a.y) * (b.x - a.x) / (b.y - a.y);
                if (x >= m.x && x < bestX) { bestX = x; bestEdge = i; }
            }
            if (bestEdge < 0) return; // trou hors du polygone : ignoré

            int pi = poly[bestEdge].x > poly[(bestEdge + 1) % poly.Count].x ? bestEdge : (bestEdge + 1) % poly.Count;
            var ip = new Vector2(bestX, m.y);
            var pp = poly[pi];

            // Un sommet réflexe dans le triangle (m, ip, pp) masquerait pp : on prend le plus proche en angle
            float bestAngle = float.MaxValue;
            for (int i = 0; i < poly.Count; i++)
            {
                var v = poly[i];
                if (v.x < m.x || i == pi) continue;
                if (!PointInTriangle(v, m, ip, pp) && !PointInTriangle(v, m, pp, ip)) continue;
                var prev = poly[(i - 1 + poly.Count) % poly.Count];
                var next = poly[(i + 1) % poly.Count];
                if (Cross(v - prev, next - v) > 0f) continue; // convexe
                float angle = Mathf.Abs(Mathf.Atan2(v.y - m.y, v.x - m.x));
                if (angle < bestAngle) { bestAngle = angle; pi = i; }
            }

            var insert = new List<Vector2>(hole.Count + 2);
            for (int k = 0; k <= hole.Count; k++) insert.Add(hole[(mi + k) % hole.Count]);
            insert.Add(poly[pi]);
            poly.InsertRange(pi + 1, insert);
        }

        static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            const float eps = -1e-6f;
            return Cross(b - a, p - a) >= eps && Cross(c - b, p - b) >= eps && Cross(a - c, p - c) >= eps;
        }

        static void EarClip(List<Vector2> pts, List<int> tris)
        {
            int n = pts.Count;
            if (n < 3) return;
            var prev = new int[n];
            var next = new int[n];
            for (int i = 0; i < n; i++) { prev[i] = (i - 1 + n) % n; next[i] = (i + 1) % n; }

            bool Same(int i, int j) => (pts[i] - pts[j]).sqrMagnitude < 1e-10f;
            bool Reflex(int i) => Cross(pts[i] - pts[prev[i]], pts[next[i]] - pts[i]) <= 0f;

            bool IsEar(int b)
            {
                int a = prev[b], c = next[b];
                var pa = pts[a]; var pb = pts[b]; var pc = pts[c];
                if (Cross(pb - pa, pc - pa) <= 1e-8f) return false;
                for (int p = next[c]; p != a; p = next[p])
                {
                    if (Same(p, a) || Same(p, b) || Same(p, c)) continue;
                    if (!Reflex(p)) continue;
                    if (PointInTriangle(pts[p], pa, pb, pc)) return false;
                }
                return true;
            }

            int remaining = n;
            int ear = 0;
            int stall = 0;
            while (remaining > 3)
            {
                int a = prev[ear], c = next[ear];
                if (IsEar(ear))
                {
                    tris.Add(a); tris.Add(ear); tris.Add(c);
                    next[a] = c; prev[c] = a;
                    remaining--;
                    ear = c;
                    stall = 0;
                }
                else
                {
                    ear = c;
                    if (++stall > remaining)
                    {
                        // Polygone dégénéré : on force le découpage pour ne pas bloquer
                        if (Cross(pts[ear] - pts[prev[ear]], pts[next[ear]] - pts[prev[ear]]) > 0f)
                        { tris.Add(prev[ear]); tris.Add(ear); tris.Add(next[ear]); }
                        int pa = prev[ear], nc = next[ear];
                        next[pa] = nc; prev[nc] = pa;
                        remaining--;
                        ear = nc;
                        stall = 0;
                    }
                }
            }
            if (Cross(pts[ear] - pts[prev[ear]], pts[next[ear]] - pts[prev[ear]]) > 0f)
            { tris.Add(prev[ear]); tris.Add(ear); tris.Add(next[ear]); }
        }
    }
}
