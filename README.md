# MapsGame : conduire dans les vrais quartiers de France

Jeu de conduite sous Unity 6 (URP) dont les cartes reproduisent les vraies rues, les vrais bâtiments et le vrai relief
de deux quartiers, générés à partir d'OpenStreetMap et des données de l'IGN :

- **Lille · Vieux-Lille** : rues pavées, brique flamande, ponts et parking souterrain de la Grand'Place.
- **Paris · Montmartre** : la Butte (90 m de dénivelé), le Sacré-Cœur, la place du Tertre, les moulins, Pigalle.
- **New York · Manhattan (Midtown)** : Times Square, Empire State Building, Bryant Park, Grand Central, Chrysler Building.
- **San Francisco · Russian Hill et Nob Hill** : rues très raides, Lombard Street, Grace Cathedral, tunnel de Broadway.

Interface en anglais par défaut, français en option (bouton « Language » dans le menu principal et la pause).

## Démarrer

1. Ouvrir le projet avec Unity 6000.3.10f1.
2. Menu **MapsGame › Tout construire (villes + menu principal)** (environ 30 secondes).
   Les maillages sont recréés dans `Assets/Generated/<ville>/` (dossier non versionné).
3. Ouvrir `Assets/Scenes/MainMenu.unity`, puis Play, et choisir la ville. En jeu, **Échap** ouvre la pause
   (reprendre, revenir au menu principal, quitter).

## Commandes (clavier AZERTY ou QWERTY)

| Touche | Action |
|---|---|
| Z / ↑ | accélérer |
| S / ↓ | freiner, puis reculer |
| Q D / ← → | tourner |
| Espace | frein à main |
| R | remettre la voiture sur ses roues |
| Retour arrière | revenir au point de départ |
| Tab | liste des missions (1 à 9 pour lancer, Échap pour abandonner) |
| L | allumer ou éteindre les phares (automatiques la nuit) |
| M | agrandir la minicarte |
| T | accélérer le temps (×60) |
| N | passer au jour ou à la nuit |
| H | afficher ou masquer l'aide |
| Échap | pause et retour au menu principal |
| Clic droit maintenu + souris | tourner la caméra tout autour (et regarder en hauteur) sans changer la trajectoire ; molette : zoom |
| F | sortir de la voiture / y remonter (à pied : Maj pour courir, Espace pour sauter, clic droit + souris pour regarder) |

## Contenu

- Façades en brique, enduit ou pierre avec fenêtres, toits à deux pans (ardoise ou tuiles) calculés avec les hauteurs de toit IGN.
- Rues en pavés ou en asphalte avec marquage axial, places dallées, trottoirs, pelouses, canal, arbres, lampadaires.
- Passages couverts sous les bâtiments (rez-de-chaussée ouvert).
- Cycle jour/nuit (une journée = 24 minutes) : fenêtres et lampadaires allumés, phares et feux stop.
- Six missions chronométrées par ville entre lieux réels (Grand'Place, Vieille Bourse, cathédrale de la Treille… ;
  Sacré-Cœur, place du Tertre, Moulin Rouge, Lapin Agile…), avec records sauvegardés.
- Palette par ville : brique flamande à Lille, pierre de Paris et toits en zinc à Montmartre ; dôme pour le Sacré-Cœur.
- Escaliers fermés aux voitures par des potelets.
- Minicarte orientée nord avec l'objectif de mission.
- Relief réel (IGN RGE ALTI, lissé) : sol, rues, places, bâtiments, arbres et lampadaires posés dessus.
- Ponts (tablier, parapets, piles) d'après les voies OSM `bridge=yes`, praticables dessus et dessous.
- Souterrains d'après les voies OSM `tunnel=yes` + `layer<0` (trémies à 14 %, murs, plafond, éclairage permanent),
  dont les accès au parking sous la Grand'Place.
- Canaux et plans d'eau non roulables : la voiture est replacée sur le quai si elle tombe à l'eau.

## Données

Chaque ville a son dossier `Assets/MapData/<ville>/` :

- `osm.json` : extraction Overpass (rues, bâtiments, sols, arbres).
- `ign_batiments.json` : bâtiments BD TOPO avec hauteur mesurée.
- `relief_rgealti.bil` : relief RGE ALTI (grille float32, environ 2 m par pixel).

Hors de France, le relief vient des tuiles Mapzen Terrain (AWS Open Data) et les hauteurs des bâtiments d'OpenStreetMap
(y compris les parties de gratte-ciel `building:part`).

Les zones, lieux, missions et palettes sont définis dans `Assets/Scripts/Editor/CityCatalog.cs` ; une nouvelle ville
s'ajoute en y décrivant sa zone, puis **MapsGame › Télécharger les données**.

© contributeurs OpenStreetMap, données sous licence ODbL. © IGN BD TOPO et RGE ALTI, Licence Ouverte Etalab 2.0. Relief hors de France : Mapzen Terrain Tiles (AWS Open Data).

## Organisation du code

- `Assets/Scripts/Runtime` : voiture (`CarController`), caméra (`CarFollowCamera`), HUD, projection géographique.
- `Assets/Scripts/Runtime` : aussi le menu principal (`MainMenu`), les missions, le cycle jour/nuit, la minicarte.
- `Assets/Scripts/Editor` : catalogue des villes, lecture des données, triangulation, génération de la ville,
  construction de la voiture, des scènes et du menu (`CityBuilderMenu`).
- `Assets/Materials` : matériaux URP créés au premier lancement, modifiables à la main (ils ne sont pas écrasés).
