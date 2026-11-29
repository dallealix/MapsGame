# MapsGame : conduire dans le Vieux-Lille

Jeu de conduite sous Unity 6 (URP) dont la carte reproduit les vraies rues et les vrais bâtiments du Vieux-Lille,
générés à partir d'OpenStreetMap et des hauteurs de la BD TOPO de l'IGN.

## Démarrer

1. Ouvrir le projet avec Unity 6000.3.10f1.
2. Menu **MapsGame › Construire la scène Vieux-Lille** (environ 15 secondes ; la première fois, les textures
   procédurales de `Assets/Textures` sont réutilisées, ou recréées avec « régénérer aussi les textures »).
   Les maillages sont recréés dans `Assets/Generated/` (dossier non versionné).
3. Ouvrir `Assets/Scenes/VieuxLille.unity` si besoin, puis Play.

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

## Contenu

- Façades en brique, enduit ou pierre avec fenêtres, toits à deux pans (ardoise ou tuiles) calculés avec les hauteurs de toit IGN.
- Rues en pavés ou en asphalte avec marquage axial, places dallées, trottoirs, pelouses, canal, arbres, lampadaires.
- Passages couverts sous les bâtiments (rez-de-chaussée ouvert).
- Cycle jour/nuit (une journée = 24 minutes) : fenêtres et lampadaires allumés, phares et feux stop.
- Six missions chronométrées entre lieux réels (Grand'Place, Vieille Bourse, Opéra, cathédrale de la Treille, Hospice Comtesse, portes de Gand et de Roubaix…), avec records sauvegardés.
- Minicarte orientée nord avec l'objectif de mission.

## Données

- Zone : sud 50.6355, ouest 3.0560, nord 50.6470, est 3.0710 (origine du monde : Grand'Place).
- `Assets/MapData/vieux_lille_osm.json` : extraction Overpass (rues, bâtiments, sols, arbres).
- `Assets/MapData/ign_batiments.json` : bâtiments BD TOPO avec hauteur mesurée.
- Menu **MapsGame › Télécharger les données (OSM + IGN)** pour rafraîchir les deux fichiers.

© contributeurs OpenStreetMap, données sous licence ODbL. © IGN BD TOPO, Licence Ouverte Etalab 2.0.

## Organisation du code

- `Assets/Scripts/Runtime` : voiture (`CarController`), caméra (`CarFollowCamera`), HUD, projection géographique.
- `Assets/Scripts/Editor` : lecture des données, triangulation, génération de la ville, construction de la voiture et de la scène.
- `Assets/Materials` : matériaux URP créés au premier lancement, modifiables à la main (ils ne sont pas écrasés).
