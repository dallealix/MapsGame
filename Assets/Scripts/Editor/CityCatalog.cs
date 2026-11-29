namespace MapsGame.EditorTools
{
    /// <summary>Lieu remarquable : trouvé par son nom OSM, ou à défaut par ses coordonnées.</summary>
    public struct Landmark
    {
        public string Label, OsmName;
        public double Lat, Lon;

        public Landmark(string label, string osmName) { Label = label; OsmName = osmName; Lat = Lon = 0; }
        public Landmark(string label, double lat, double lon) { Label = label; OsmName = null; Lat = lat; Lon = lon; }
    }

    /// <summary>Description complète d'une ville jouable : zone, données, lieux, missions, palette.</summary>
    public class CityDefinition
    {
        public string Id, CityName, DistrictName, DistrictLabel, Description;
        public double South, West, North, East, OriginLat, OriginLon;
        public double DemSouth, DemWest, DemNorth, DemEast;
        public int DemWidth, DemHeight;
        public string OriginLabel;
        public Landmark[] Landmarks;
        public MissionDefinition[] Missions;
        /// <summary>Poids des façades : brique rouge, brique sombre, crème, ocre, pierre, pierre de Paris.</summary>
        public float[] WallWeights;
        /// <summary>Poids des toits : ardoise, tuiles, zinc.</summary>
        public float[] RoofWeights;
        public int ReligiousWall;
        /// <summary>Hautes églises : dôme (Paris, Sacré-Cœur) ou flèche (Lille).</summary>
        public bool DomedChurches;
        /// <summary>Point de vue de l'aperçu du menu, relatif à l'origine (m).</summary>
        public UnityEngine.Vector3 PreviewOffset = new UnityEngine.Vector3(-330f, 300f, -380f);

        public string ScenePath => $"Assets/Scenes/{Id}.unity";
        public string DataFolder => $"Assets/MapData/{Id}";
        public string GeneratedFolder => $"Assets/Generated/{Id}";

        public void Apply()
        {
            GeoProjection.Configure(South, West, North, East, OriginLat, OriginLon);
            Heightmap.Configure(this);
        }
    }

    public static class CityCatalog
    {
        static MissionDefinition M(string key, string title, string description, params string[] steps) =>
            new MissionDefinition { key = key, title = title, description = description, steps = steps };

        public static readonly CityDefinition VieuxLille = new CityDefinition
        {
            Id = "VieuxLille",
            CityName = "Lille",
            DistrictName = "Vieux-Lille",
            DistrictLabel = "le Vieux-Lille",
            Description = "Rues pavées, façades de brique flamande, la Grand'Place et la Vieille Bourse. Un quartier presque plat, avec ses ponts et le parking sous la Grand'Place.",
            South = 50.6355, West = 3.0560, North = 50.6470, East = 3.0710,
            OriginLat = 50.63695, OriginLon = 3.06355,
            DemSouth = 50.6315, DemWest = 3.0500, DemNorth = 50.6510, DemEast = 3.0770,
            DemWidth = 960, DemHeight = 1100,
            OriginLabel = "Grand'Place",
            Landmarks = new[]
            {
                new Landmark("Vieille Bourse", "Vieille Bourse"),
                new Landmark("Opéra de Lille", "Opéra de Lille"),
                new Landmark("Cathédrale de la Treille", "Cathédrale Notre-Dame de la Treille"),
                new Landmark("Hospice Comtesse", "Musée de l'hospice comtesse"),
                new Landmark("Place Louise-de-Bettignies", "Place Louise de Bettignies"),
                new Landmark("Place aux Oignons", "Place aux Oignons"),
                new Landmark("Place du Concert", "Place du Concert"),
                new Landmark("Porte de Gand", "Porte de Gand"),
                new Landmark("Porte de Roubaix", "Porte de Roubaix"),
                new Landmark("Palais Rihour", "Palais Rihour"),
                new Landmark("Théâtre du Nord", "Théâtre du Nord"),
                new Landmark("Église Saint-Maurice", "Église Saint-Maurice"),
                new Landmark("Église Sainte-Catherine", "Église Sainte-Catherine"),
                new Landmark("Beffroi de la CCI", "Chambre de Commerce et d'Industrie"),
                new Landmark("Hospice général", "Hospice général"),
            },
            Missions = new[]
            {
                M("livraison_cathedrale", "Livraison à la cathédrale",
                    "Un colis urgent à porter de la Grand'Place à la cathédrale de la Treille.",
                    "Grand'Place", "Cathédrale de la Treille"),
                M("opera_gand", "De l'Opéra à la Porte de Gand",
                    "Une course à travers les rues pavées jusqu'à la vieille porte de la ville.",
                    "Opéra de Lille", "Porte de Gand"),
                M("tour_places", "Le tour des places",
                    "Grand'Place, place aux Oignons, place Louise-de-Bettignies, place du Concert, puis retour.",
                    "Grand'Place", "Place aux Oignons", "Place Louise-de-Bettignies", "Place du Concert", "Grand'Place"),
                M("portes", "Les portes de la ville",
                    "De la Porte de Roubaix à la Porte de Gand, en passant par l'Hospice Comtesse.",
                    "Porte de Roubaix", "Hospice Comtesse", "Porte de Gand"),
                M("eglises", "Le circuit des églises",
                    "Saint-Maurice, la cathédrale de la Treille puis Sainte-Catherine.",
                    "Église Saint-Maurice", "Cathédrale de la Treille", "Église Sainte-Catherine"),
                M("grand_tour", "Le grand tour du Vieux-Lille",
                    "Vieille Bourse, Opéra, Hospice Comtesse, Treille, Palais Rihour : le Vieux-Lille en une course.",
                    "Vieille Bourse", "Opéra de Lille", "Hospice Comtesse", "Place Louise-de-Bettignies",
                    "Cathédrale de la Treille", "Palais Rihour", "Grand'Place"),
            },
            WallWeights = new[] { 0.38f, 0.17f, 0.18f, 0.14f, 0.13f, 0f },
            RoofWeights = new[] { 0.55f, 0.45f, 0f },
            ReligiousWall = 4,
        };

        public static readonly CityDefinition Montmartre = new CityDefinition
        {
            Id = "Montmartre",
            CityName = "Paris",
            DistrictName = "Montmartre",
            DistrictLabel = "Montmartre",
            Description = "La Butte et ses rues en pente, le Sacré-Cœur, la place du Tertre, les moulins et Pigalle. 90 m de dénivelé et des escaliers à contourner.",
            South = 48.8815, West = 2.3300, North = 48.8915, East = 2.3470,
            OriginLat = 48.88650, OriginLon = 2.34070,
            DemSouth = 48.8775, DemWest = 2.3240, DemNorth = 48.8955, DemEast = 2.3530,
            DemWidth = 1062, DemHeight = 1002,
            OriginLabel = "Place du Tertre",
            Landmarks = new[]
            {
                new Landmark("Sacré-Cœur", "Basilique du Sacré-Cœur"),
                new Landmark("Place des Abbesses", "Place des Abbesses"),
                new Landmark("Moulin de la Galette", "Moulin de la Galette"),
                new Landmark("Moulin Rouge", 48.88411, 2.33233),
                new Landmark("Bateau-Lavoir", "Le Bateau-Lavoir"),
                new Landmark("Musée de Montmartre", 48.88792, 2.34012),
                new Landmark("Lapin Agile", "Au Lapin Agile"),
                new Landmark("Place Dalida", "Place Dalida"),
                new Landmark("Halle Saint-Pierre", "Halle Saint-Pierre"),
                new Landmark("Église Saint-Pierre", "Église Saint-Pierre de Montmartre"),
                new Landmark("Place Pigalle", "Place Pigalle"),
                new Landmark("Place Blanche", "Place Blanche"),
                new Landmark("Vigne du Clos Montmartre", "Vigne du Clos Montmartre"),
                new Landmark("Place Émile-Goudeau", "Place Émile Goudeau"),
                new Landmark("Square Louise-Michel", "Square Louise Michel"),
            },
            Missions = new[]
            {
                M("montee_sacre_coeur", "La montée au Sacré-Cœur",
                    "De la place Pigalle jusqu'au sommet de la Butte, au pied de la basilique.",
                    "Place Pigalle", "Sacré-Cœur"),
                M("descente_abbesses", "La descente vers les Abbesses",
                    "De la place du Tertre aux Abbesses par les rues en pente.",
                    "Place du Tertre", "Place des Abbesses"),
                M("moulins", "Le tour des moulins",
                    "Du Moulin Rouge au Moulin de la Galette, puis la place du Tertre.",
                    "Moulin Rouge", "Moulin de la Galette", "Place du Tertre"),
                M("peintres", "Sur les pas des peintres",
                    "Le Bateau-Lavoir, le musée de Montmartre puis le Lapin Agile.",
                    "Bateau-Lavoir", "Musée de Montmartre", "Lapin Agile"),
                M("blanche_pigalle", "De Blanche à Pigalle par la Butte",
                    "Place Blanche, place Dalida, l'église Saint-Pierre puis la place Pigalle.",
                    "Place Blanche", "Place Dalida", "Église Saint-Pierre", "Place Pigalle"),
                M("grand_tour", "Le grand tour de la Butte",
                    "Pigalle, les Abbesses, le Tertre, le Lapin Agile, le Moulin de la Galette et le Moulin Rouge.",
                    "Place Pigalle", "Place des Abbesses", "Place du Tertre", "Lapin Agile", "Moulin de la Galette", "Moulin Rouge"),
            },
            WallWeights = new[] { 0.06f, 0.03f, 0.30f, 0.10f, 0.11f, 0.40f },
            RoofWeights = new[] { 0.2f, 0.1f, 0.7f },
            ReligiousWall = 5,
            DomedChurches = true,
            PreviewOffset = new UnityEngine.Vector3(-260f, 170f, -480f),
        };

        public static readonly CityDefinition[] All = { VieuxLille, Montmartre };

        public static CityDefinition Get(string id)
        {
            foreach (var c in All) if (c.Id == id) return c;
            return null;
        }
    }
}
