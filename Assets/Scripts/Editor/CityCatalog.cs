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
        public string Id, CityName, DistrictName, DistrictLabel, DistrictLabelEn, Description, DescriptionEn;
        public double South, West, North, East, OriginLat, OriginLon;
        public double DemSouth, DemWest, DemNorth, DemEast;
        public int DemWidth, DemHeight;
        public string OriginLabel;
        public Landmark[] Landmarks;
        public MissionDefinition[] Missions;

        /// <summary>
        /// Poids des façades : brique rouge, brique sombre, crème, ocre, pierre, pierre de Paris,
        /// verre (mur-rideau), stuc bleu pâle, stuc blanc, brique brune.
        /// </summary>
        public float[] WallWeights;
        /// <summary>Façades des bâtiments de 40 m et plus (sinon WallWeights).</summary>
        public float[] TallWallWeights;
        /// <summary>Poids des toits : ardoise, tuiles, zinc.</summary>
        public float[] RoofWeights;
        public int ReligiousWall;
        /// <summary>Hautes églises : dôme (Paris, Sacré-Cœur) ou flèche (Lille).</summary>
        public bool DomedChurches;

        /// <summary>France : bâtiments et relief IGN. Ailleurs : hauteurs OSM et relief Mapzen (AWS).</summary>
        public bool InFrance = true;
        /// <summary>Toits plats par défaut (villes américaines).</summary>
        public bool FlatRoofs;
        /// <summary>Gratte-ciel décrits par parties (building:part) : on les dessine à la place du contour.</summary>
        public bool UseBuildingParts;
        public float DefaultBuildingHeight = 9f;
        public float MaxBuildingHeight = 120f;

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
        static MissionDefinition M(string key, string title, string description, string titleEn, string descriptionEn, params string[] steps) =>
            new MissionDefinition { key = key, title = title, description = description, titleEn = titleEn, descriptionEn = descriptionEn, steps = steps };

        public static readonly CityDefinition VieuxLille = new CityDefinition
        {
            Id = "VieuxLille",
            CityName = "Lille",
            DistrictName = "Vieux-Lille",
            DistrictLabel = "le Vieux-Lille",
            DistrictLabelEn = "Vieux-Lille",
            Description = "Rues pavées, façades de brique flamande, la Grand'Place et la Vieille Bourse. Un quartier presque plat, avec ses ponts et le parking sous la Grand'Place.",
            DescriptionEn = "Cobbled streets, Flemish brick facades, the Grand'Place and the Vieille Bourse. A mostly flat old town, with its bridges and the car park under the Grand'Place.",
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
                    "Cathedral delivery", "An urgent parcel to take from the Grand'Place to the Treille cathedral.",
                    "Grand'Place", "Cathédrale de la Treille"),
                M("opera_gand", "De l'Opéra à la Porte de Gand",
                    "Une course à travers les rues pavées jusqu'à la vieille porte de la ville.",
                    "From the Opera to the Ghent Gate", "A race through the cobbled streets to the old city gate.",
                    "Opéra de Lille", "Porte de Gand"),
                M("tour_places", "Le tour des places",
                    "Grand'Place, place aux Oignons, place Louise-de-Bettignies, place du Concert, puis retour.",
                    "Tour of the squares", "Grand'Place, place aux Oignons, place Louise-de-Bettignies, place du Concert, then back.",
                    "Grand'Place", "Place aux Oignons", "Place Louise-de-Bettignies", "Place du Concert", "Grand'Place"),
                M("portes", "Les portes de la ville",
                    "De la Porte de Roubaix à la Porte de Gand, en passant par l'Hospice Comtesse.",
                    "The city gates", "From the Roubaix Gate to the Ghent Gate, via the Hospice Comtesse.",
                    "Porte de Roubaix", "Hospice Comtesse", "Porte de Gand"),
                M("eglises", "Le circuit des églises",
                    "Saint-Maurice, la cathédrale de la Treille puis Sainte-Catherine.",
                    "Church circuit", "Saint-Maurice, the Treille cathedral, then Sainte-Catherine.",
                    "Église Saint-Maurice", "Cathédrale de la Treille", "Église Sainte-Catherine"),
                M("grand_tour", "Le grand tour du Vieux-Lille",
                    "Vieille Bourse, Opéra, Hospice Comtesse, Treille, Palais Rihour : le Vieux-Lille en une course.",
                    "Grand tour of Vieux-Lille", "Vieille Bourse, Opera, Hospice Comtesse, Treille, Palais Rihour: the old town in one run.",
                    "Vieille Bourse", "Opéra de Lille", "Hospice Comtesse", "Place Louise-de-Bettignies",
                    "Cathédrale de la Treille", "Palais Rihour", "Grand'Place"),
            },
            WallWeights = new[] { 0.38f, 0.17f, 0.18f, 0.14f, 0.13f, 0f, 0f, 0f, 0f, 0f },
            RoofWeights = new[] { 0.55f, 0.45f, 0f },
            ReligiousWall = 4,
        };

        public static readonly CityDefinition Montmartre = new CityDefinition
        {
            Id = "Montmartre",
            CityName = "Paris",
            DistrictName = "Montmartre",
            DistrictLabel = "Montmartre",
            DistrictLabelEn = "Montmartre",
            Description = "La Butte et ses rues en pente, le Sacré-Cœur, la place du Tertre, les moulins et Pigalle. 90 m de dénivelé et des escaliers à contourner.",
            DescriptionEn = "The hill and its steep streets, the Sacré-Cœur, place du Tertre, the windmills and Pigalle. 90 m of climb and stairways to drive around.",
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
                    "Up to the Sacré-Cœur", "From place Pigalle to the top of the hill, at the foot of the basilica.",
                    "Place Pigalle", "Sacré-Cœur"),
                M("descente_abbesses", "La descente vers les Abbesses",
                    "De la place du Tertre aux Abbesses par les rues en pente.",
                    "Down to the Abbesses", "From place du Tertre to the Abbesses through the steep streets.",
                    "Place du Tertre", "Place des Abbesses"),
                M("moulins", "Le tour des moulins",
                    "Du Moulin Rouge au Moulin de la Galette, puis la place du Tertre.",
                    "The windmill tour", "From the Moulin Rouge to the Moulin de la Galette, then place du Tertre.",
                    "Moulin Rouge", "Moulin de la Galette", "Place du Tertre"),
                M("peintres", "Sur les pas des peintres",
                    "Le Bateau-Lavoir, le musée de Montmartre puis le Lapin Agile.",
                    "In the painters' footsteps", "The Bateau-Lavoir, the Montmartre museum, then the Lapin Agile.",
                    "Bateau-Lavoir", "Musée de Montmartre", "Lapin Agile"),
                M("blanche_pigalle", "De Blanche à Pigalle par la Butte",
                    "Place Blanche, place Dalida, l'église Saint-Pierre puis la place Pigalle.",
                    "Blanche to Pigalle over the hill", "Place Blanche, place Dalida, Saint-Pierre church, then place Pigalle.",
                    "Place Blanche", "Place Dalida", "Église Saint-Pierre", "Place Pigalle"),
                M("grand_tour", "Le grand tour de la Butte",
                    "Pigalle, les Abbesses, le Tertre, le Lapin Agile, le Moulin de la Galette et le Moulin Rouge.",
                    "Grand tour of the hill", "Pigalle, the Abbesses, the Tertre, the Lapin Agile, the Moulin de la Galette and the Moulin Rouge.",
                    "Place Pigalle", "Place des Abbesses", "Place du Tertre", "Lapin Agile", "Moulin de la Galette", "Moulin Rouge"),
            },
            WallWeights = new[] { 0.06f, 0.03f, 0.30f, 0.10f, 0.11f, 0.40f, 0f, 0f, 0f, 0f },
            RoofWeights = new[] { 0.2f, 0.1f, 0.7f },
            ReligiousWall = 5,
            DomedChurches = true,
            PreviewOffset = new UnityEngine.Vector3(-260f, 170f, -480f),
        };

        public static readonly CityDefinition Manhattan = new CityDefinition
        {
            Id = "Manhattan",
            CityName = "New York",
            DistrictName = "Manhattan · Midtown",
            DistrictLabel = "Midtown Manhattan",
            DistrictLabelEn = "Midtown Manhattan",
            Description = "Le quadrillage de Midtown entre les gratte-ciel : Times Square, l'Empire State Building, Bryant Park, Grand Central et le Chrysler Building.",
            DescriptionEn = "The Midtown grid between the skyscrapers: Times Square, the Empire State Building, Bryant Park, Grand Central and the Chrysler Building.",
            South = 40.7475, West = -73.9930, North = 40.7600, East = -73.9740,
            OriginLat = 40.75360, OriginLon = -73.98320,
            DemSouth = 40.7439, DemWest = -73.9978, DemNorth = 40.7636, DemEast = -73.9692,
            DemWidth = 1197, DemHeight = 1095,
            OriginLabel = "Bryant Park",
            Landmarks = new[]
            {
                new Landmark("Times Square", 40.75800, -73.98550),
                new Landmark("Empire State Building", "Empire State Building"),
                new Landmark("Grand Central Terminal", "Grand Central Terminal"),
                new Landmark("Chrysler Building", "Chrysler Building"),
                new Landmark("Herald Square", 40.75050, -73.98780),
                new Landmark("Madison Square Garden", 40.75050, -73.99150),
                new Landmark("Macy's", "Macy's"),
                new Landmark("Rockefeller Center", "The Rink at Rockefeller Center"),
                new Landmark("Radio City Music Hall", "Radio City Music Hall"),
                new Landmark("Port Authority Bus Terminal", "Port Authority Bus Terminal"),
                new Landmark("One Vanderbilt", "One Vanderbilt"),
                new Landmark("Bank of America Tower", "Bank of America Tower"),
                new Landmark("Chanin Building", "Chanin Building"),
                new Landmark("New York Public Library", 40.75320, -73.98220),
            },
            Missions = new[]
            {
                M("empire_rush", "Direction l'Empire State",
                    "De Times Square au pied de l'Empire State Building, à travers les avenues.",
                    "Empire State rush", "From Times Square to the foot of the Empire State Building, across the avenues.",
                    "Times Square", "Empire State Building"),
                M("grand_central", "Correspondance à Grand Central",
                    "Un passager à déposer de la gare routière de Port Authority à Grand Central.",
                    "Grand Central pickup", "Drop a passenger from the Port Authority Bus Terminal at Grand Central.",
                    "Port Authority Bus Terminal", "Grand Central Terminal"),
                M("skyline", "Les monuments de Midtown",
                    "Empire State, Chrysler Building, Rockefeller Center puis Times Square.",
                    "Midtown skyline", "Empire State, Chrysler Building, Rockefeller Center, then Times Square.",
                    "Empire State Building", "Chrysler Building", "Rockefeller Center", "Times Square"),
                M("showtime", "Le spectacle commence",
                    "Du Madison Square Garden au Radio City Music Hall avant le lever de rideau.",
                    "Showtime", "From Madison Square Garden to Radio City Music Hall before curtain up.",
                    "Madison Square Garden", "Radio City Music Hall"),
                M("shopping", "Courses à Midtown",
                    "Macy's, One Vanderbilt puis Bryant Park.",
                    "Midtown shopping run", "Macy's, One Vanderbilt, then Bryant Park.",
                    "Macy's", "One Vanderbilt", "Bryant Park"),
                M("grand_tour", "Le grand tour de Midtown",
                    "Bryant Park, Herald Square, Empire State, Grand Central, Chrysler, Rockefeller Center et Times Square.",
                    "Grand tour of Midtown", "Bryant Park, Herald Square, Empire State, Grand Central, Chrysler, Rockefeller Center and Times Square.",
                    "Bryant Park", "Herald Square", "Empire State Building", "Grand Central Terminal", "Chrysler Building", "Rockefeller Center", "Times Square"),
            },
            WallWeights = new[] { 0.05f, 0.10f, 0.10f, 0f, 0.20f, 0.15f, 0.05f, 0f, 0.05f, 0.30f },
            TallWallWeights = new[] { 0f, 0f, 0f, 0f, 0.25f, 0.15f, 0.55f, 0f, 0f, 0.05f },
            RoofWeights = new[] { 1f, 0f, 0f },
            ReligiousWall = 4,
            InFrance = false,
            FlatRoofs = true,
            UseBuildingParts = true,
            DefaultBuildingHeight = 20f,
            MaxBuildingHeight = 460f,
            PreviewOffset = new UnityEngine.Vector3(-520f, 330f, -620f),
        };

        public static readonly CityDefinition SanFrancisco = new CityDefinition
        {
            Id = "SanFrancisco",
            CityName = "San Francisco",
            DistrictName = "Russian Hill · Nob Hill",
            DistrictLabel = "Russian Hill et Nob Hill",
            DistrictLabelEn = "Russian Hill and Nob Hill",
            Description = "Deux collines voisines aux rues très raides : la célèbre rue en lacets de Lombard Street, Grace Cathedral, les grands hôtels de Nob Hill et le tunnel de Broadway.",
            DescriptionEn = "Two neighbouring hills with very steep streets: the famous crooked Lombard Street, Grace Cathedral, the grand Nob Hill hotels and the Broadway Tunnel.",
            South = 37.7885, West = -122.4230, North = 37.8045, East = -122.4085,
            OriginLat = 37.79240, OriginLon = -122.41210,
            DemSouth = 37.7849, DemWest = -122.42755, DemNorth = 37.8081, DemEast = -122.40395,
            DemWidth = 1038, DemHeight = 1291,
            OriginLabel = "Huntington Park",
            Landmarks = new[]
            {
                new Landmark("Lombard Street (top)", 37.80215, -122.41900),
                new Landmark("Lombard Street (bottom)", 37.80175, -122.41760),
                new Landmark("Grace Cathedral", "Grace Cathedral"),
                new Landmark("Fairmont Hotel", "The Fairmont San Francisco Hotel"),
                new Landmark("Mark Hopkins", "InterContinental Mark Hopkins"),
                new Landmark("Cable Car Museum", "Cable Car Powerhouse and Barn"),
                new Landmark("Ina Coolbrith Park", "Ina Coolbrith Park"),
                new Landmark("George Sterling Park", "George Sterling Park"),
                new Landmark("Macondray Lane", 37.79905, -122.41760),
                new Landmark("Washington Square", "Washington Square Park"),
                new Landmark("Saints Peter and Paul", "Saints Peter and Paul Church"),
                new Landmark("Alice Marble Courts", "Alice Marble Tennis Courts"),
                new Landmark("The Masonic", "The Masonic"),
                new Landmark("Russian Hill summit", 37.79870, -122.41520),
            },
            Missions = new[]
            {
                M("lombard", "La rue la plus tortueuse",
                    "Descendre les lacets de Lombard Street, du haut jusqu'en bas.",
                    "The crookedest street", "Drive down the hairpins of Lombard Street, from top to bottom.",
                    "Lombard Street (top)", "Lombard Street (bottom)"),
                M("nob_hill_climb", "L'ascension de Nob Hill",
                    "De Washington Square jusqu'à Grace Cathedral, au sommet de Nob Hill.",
                    "Nob Hill climb", "From Washington Square up to Grace Cathedral, on top of Nob Hill.",
                    "Washington Square", "Grace Cathedral"),
                M("hotels", "La navette des grands hôtels",
                    "Mark Hopkins, musée du Cable Car puis le Fairmont.",
                    "Grand hotel shuttle", "Mark Hopkins, the Cable Car Museum, then the Fairmont.",
                    "Mark Hopkins", "Cable Car Museum", "Fairmont Hotel"),
                M("parcs", "Les jardins de Russian Hill",
                    "Ina Coolbrith Park, Macondray Lane, George Sterling Park et les courts Alice Marble.",
                    "Russian Hill gardens", "Ina Coolbrith Park, Macondray Lane, George Sterling Park and the Alice Marble courts.",
                    "Ina Coolbrith Park", "Macondray Lane", "George Sterling Park", "Alice Marble Courts"),
                M("cable_car", "Sur la ligne du cable car",
                    "Du musée du Cable Car jusqu'en haut de Lombard Street.",
                    "Cable car line", "From the Cable Car Museum to the top of Lombard Street.",
                    "Cable Car Museum", "Lombard Street (top)"),
                M("grand_tour", "Le grand tour des deux collines",
                    "Huntington Park, Grace Cathedral, le sommet de Russian Hill, Lombard Street, Washington Square et Saints-Pierre-et-Paul.",
                    "Grand tour of the two hills", "Huntington Park, Grace Cathedral, Russian Hill summit, Lombard Street, Washington Square and Saints Peter and Paul.",
                    "Huntington Park", "Grace Cathedral", "Russian Hill summit", "Lombard Street (top)", "Lombard Street (bottom)", "Washington Square", "Saints Peter and Paul"),
            },
            WallWeights = new[] { 0.08f, 0f, 0.20f, 0.07f, 0.05f, 0.05f, 0.03f, 0.20f, 0.30f, 0.02f },
            TallWallWeights = new[] { 0f, 0f, 0.20f, 0f, 0.30f, 0.20f, 0.30f, 0f, 0f, 0f },
            RoofWeights = new[] { 1f, 0f, 0f },
            ReligiousWall = 4,
            InFrance = false,
            FlatRoofs = true,
            UseBuildingParts = true,
            DefaultBuildingHeight = 10f,
            MaxBuildingHeight = 200f,
            PreviewOffset = new UnityEngine.Vector3(-420f, 300f, -520f),
        };

        public static readonly CityDefinition[] All = { VieuxLille, Montmartre, Manhattan, SanFrancisco };

        public static CityDefinition Get(string id)
        {
            foreach (var c in All) if (c.Id == id) return c;
            return null;
        }
    }
}
