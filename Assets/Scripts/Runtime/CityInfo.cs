using UnityEngine;

namespace MapsGame
{
    /// <summary>Identité de la ville chargée (nom, emprise, origine). Configure la projection au chargement de la scène.</summary>
    [DefaultExecutionOrder(-1000)]
    public class CityInfo : MonoBehaviour
    {
        public string cityId = "VieuxLille";
        public string cityName = "Lille";
        public string districtName = "Vieux-Lille";
        [Tooltip("Données IGN (France) ou mondiales, pour les mentions des sources.")]
        public bool inFrance = true;
        public double south, west, north, east, originLat, originLon;

        public static CityInfo Current { get; private set; }

        void Awake()
        {
            Current = this;
            GeoProjection.Configure(south, west, north, east, originLat, originLon);
        }
    }
}
