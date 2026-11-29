using System;
using UnityEngine;

namespace MapsGame
{
    /// <summary>
    /// Zone de jeu et projection géographique locale.
    /// Origine du monde (0,0,0) = Grand'Place de Lille. X = Est, Z = Nord, 1 unité = 1 mètre.
    /// Sur ~1 km, une projection équirectangulaire locale est précise au centimètre.
    /// </summary>
    public static class GeoProjection
    {
        // Emprise du Vieux-Lille (WGS84)
        public const double South = 50.6355;
        public const double West = 3.0560;
        public const double North = 50.6470;
        public const double East = 3.0710;

        // Origine : Grand'Place
        public const double OriginLat = 50.63695;
        public const double OriginLon = 3.06355;

        const double EarthRadius = 6378137.0;
        const double Deg2Rad = Math.PI / 180.0;
        static readonly double CosOriginLat = Math.Cos(OriginLat * Deg2Rad);

        public static Vector2 ToLocal(double lat, double lon)
        {
            double x = (lon - OriginLon) * Deg2Rad * EarthRadius * CosOriginLat;
            double z = (lat - OriginLat) * Deg2Rad * EarthRadius;
            return new Vector2((float)x, (float)z);
        }

        /// <summary>Inverse de ToLocal : coordonnées locales (x, z) vers latitude / longitude.</summary>
        public static void ToLatLon(Vector2 p, out double lat, out double lon)
        {
            lat = OriginLat + p.y / EarthRadius / Deg2Rad;
            lon = OriginLon + p.x / (EarthRadius * CosOriginLat) / Deg2Rad;
        }

        public static Vector3 ToWorld(double lat, double lon, float y = 0f)
        {
            var p = ToLocal(lat, lon);
            return new Vector3(p.x, y, p.y);
        }

        /// <summary>Emprise de la zone en coordonnées locales (x,z).</summary>
        public static Rect LocalBounds
        {
            get
            {
                var min = ToLocal(South, West);
                var max = ToLocal(North, East);
                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
        }
    }
}
