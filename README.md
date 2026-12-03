<p align="center"><img src="assets/logo-leonida-1024.png" alt="Leonida Studio" width="320"></p>

# Leonida Studio (ex GTA VI Clip Namer)

Logiciel de **montage automatique et de gestion de médias par IA** pour GTA VI : renommage des clips et captures, shorts, vidéos YouTube, montage auto de rushs jusqu'à 3 heures. Compatible **PC / OBS Studio en direct** (surveillance des dossiers) et **PS5 sans boîtier** (clé USB, glisser-déposer).

Renomme automatiquement tes **clips vidéo et captures d'écran PS5 de GTA VI** selon le véhicule remarquable (*Standout Vehicle*, icône jaune) qu'ils montrent :

```
Grand Theft Auto VI_20261201220151.mp4   →   [Set DEMOLITION DERBY][SEDAN] Willard Thirsty Grouse.mp4
Grand Theft Auto VI_20261201221530.jpg   →   [Set ULTRA-LUXE][SUPER] Progen Royal Ruby Emerus.jpg
```

**Nouveau (v2) : atelier de montage** — à partir des mêmes clips, le logiciel fabrique les **shorts / TikTok de 1:01** (un par véhicule) et la **vidéo YouTube de toute une région** de Leonida, avec carte du jeu et repère posé au curseur, textes et **voix off en français et/ou en anglais**, musique, chapitres et miniature.

Fini le renommage à la main des 280 véhicules à collectionner : tu glisses tes fichiers dans la fenêtre et **tout se fait tout seul**. Le logiciel lit le nom du véhicule affiché à l'écran quand tu montes dedans, retrouve son **set** et son **type** dans sa base, et renomme. Le nom final est toujours en anglais ; le jeu peut être en français ou en anglais.

## ⬇️ Télécharger

👉 **[Dernière version (Releases)](https://github.com/xavedu71/gta6-clip-namer/releases/latest)**

- `GtaClipNamer-Setup-x.y.z.exe` : **installateur** (raccourcis menu Démarrer et bureau, désinstallation propre). Recommandé.
- `GtaClipNamer-portable-x.y.z.exe` : version sans installation.

Rien d'autre à installer (.NET inclus, interface affichée par Microsoft Edge WebView2, présent sur Windows 10/11 à jour ; l'installateur l'ajoute s'il manque), Windows 10/11 64 bits. Le programme n'est pas signé : si Windows affiche « Windows a protégé votre ordinateur », clique sur **Informations complémentaires → Exécuter quand même**.

## Fonctionnalités

- **Tout automatique** (case ⚡ cochée par défaut) : l'analyse démarre dès le dépôt des fichiers et ceux reconnus avec certitude sont renommés tout seuls.
- **Glisser-déposer** de clips (`.mp4`, `.webm`), de captures (`.jpg`, `.png`) ou d'un dossier entier (ex. le dossier `PS5` de la clé USB).
- **Lecture du texte à l'écran (OCR)** avec le moteur intégré à Windows : gratuit, hors ligne, sans IA payante, jeu en français ou en anglais.
  - Clips : une image par seconde, image entière + coin bas-droite agrandi (nom du véhicule quand on monte dedans).
  - Captures : image entière + 4 zones agrandies pour les petits textes du HUD.
- **Reconnaissance tolérante** : nom complet, ou mot par mot (mots dans le désordre, sur plusieurs lignes, collés, mal lus : 0/O, 1/l/I, lettres manquantes, `&` / `and`…).
- **Base intégrée de 281 véhicules remarquables** avec set, type anglais et français (`data/vehicules.csv`), modifiable dans Excel ou le Bloc-notes.
- **Vérification en un clic** pour les cas douteux : le véhicule proposé s'affiche en gros avec le nom final ; bouton **« C'est bon »** (renomme et passe au suivant) ou **suggestions** cliquables, ou recherche. Le texte lu est masqué (case « Voir le texte lu »).
- Alerte si le même véhicule apparaît sur plusieurs clips (ou plusieurs captures).
- Historique des renommages dans `journal.txt`.
- **Interface « Vice City 2026 × iOS 26 Liquid Glass »** (HTML/CSS dans WebView2) : vrai flou d'arrière-plan (`backdrop-filter`), panneaux translucides à reflets, transitions fluides entre onglets, deux ambiances (Sunset / Ocean Drive Day), fenêtre sans bordure avec sa propre barre de titre.
- **Sources & automatisation** : surveillance des dossiers d'enregistrements et de captures d'OBS (un fichier n'est traité qu'une fois complètement écrit), renommage automatique en fin d'enregistrement, détection d'une clé USB PS5 (`PS5\CREATE`) avec import des nouveautés.
- **Captures miniatures** : une capture d'écran est reconnue par l'IA à l'image (carrosserie, calandre, feux) même sans texte, ou associée au clip pris moins de 2 minutes avant / après ; nom `… [MINIATURE].png` (ou `- Miniature`), `_01`, `_02`… si plusieurs ; aperçu HD zoomable et export vers un dossier Miniatures.
- **IA résiliente** : en cas de saturation (503 / 429), 3 nouveaux essais (1,5 s, 3 s, 6 s) puis modèle de secours, sans bloquer l'appli. Sur un lot de rushs, l'IA trouve d'abord le fil conducteur (chasse aux véhicules d'un set, easter egg, exploration…).
- **Rushs jusqu'à 3 heures** : analyse par fenêtres de 12 minutes (mémoire constante), frise interactive (verrouiller / supprimer chaque passage).
- **Sublimer l'image** (netteté adaptative `cas`, couleurs, courbe douce) et **encodage par la carte graphique** (NVIDIA NVENC, AMD AMF, Intel Quick Sync, sinon processeur).
- **Montage véhicules** : shorts verticaux de 1:01 pile et vidéos YouTube par région, carte du jeu avec repère au curseur, voix off FR et/ou EN, musique, pseudos YouTube et TikTok.
- **Montage auto** : un rush de gameplay entier devient une vidéo YouTube + des shorts. Temps morts, menus et écrans noirs coupés, lumière corrigée, meilleurs moments gardés (frise modifiable d'un double-clic).
- **IA de vision (option)** : Gemini (clé gratuite) ou Claude (clé payante) regarde les images pour écrire une voix off variée qui décrit ce qu'on voit au moment où on le voit.
- **Musique libre de droits intégrée** (Openverse : CC0, domaine public, CC BY) avec crédit ajouté tout seul aux descriptions.
- **Mises à jour automatiques** : le logiciel te prévient dès qu'une nouvelle version sort (fenêtre au lancement et, en option, notification Windows au démarrage du PC) et l'installe en un clic.
- Vidéos au look **Leonida** : couleurs Vice City, polices Bebas Neue / Barlow.
- **🚀 Production complète IA** : rushs → analyse → vidéo YouTube + Shorts → 3 meilleures images → miniatures CTR A/B (16:9 et 9:16).
- **Base Leonida** (`data/leonida_catalog.json`, 9 catégories, 746 fiches avec leur source ; régénérée par `tools/build_catalog.py`).
- **IA intégrée sans clé** : relais Cloudflare (`cloudflare-worker/`, guide `DEPLOY.md`) ; adresse lue dans `relay.json` sur GitHub.
- **Mini-Maker (miniatures)** : détourage automatique hors ligne d'une image GTA 6 (modèle ISNet via ONNX Runtime), retouche gomme / restaurer, miniatures YouTube 16:9 et Shorts 9:16 dans 6 styles « GTA 6 », idées de titres par l'IA, export JPEG < 2 Mo.

## Compiler soi-même (optionnel)

Inutile si tu utilises l'installateur ci-dessus. Prérequis : Windows 10/11 et le [SDK .NET](https://dotnet.microsoft.com/download) (8 ou plus récent).

1. Télécharge le dépôt (**Code → Download ZIP**) et dézippe-le.
2. Double-clique **`COMPILER.cmd`** : le programme est créé dans le dossier `Programme\GtaClipNamer.exe`.

Ou en ligne de commande :

```bat
dotnet publish GtaClipNamer.csproj -c Release -o Programme
```

## Utilisation

1. Lance `GtaClipNamer.exe`.
2. Glisse tes clips et captures (ou tout le dossier PS5 de la clé) dans la fenêtre.
3. C'est tout : l'analyse démarre et les fichiers sûrs (vert) sont renommés automatiquement.
4. S'il reste des fichiers orange/rouge, le logiciel se place dessus : clique **« C'est bon »** ou sur le bon véhicule dans les suggestions.

> ⚠️ Le logiciel reconnaît le véhicule **grâce à son nom affiché à l'écran quand tu montes dedans** (l'icône jaune n'est pas toujours affichée). Garde ce moment dans tes clips, ou prends la capture à cet instant. Il n'analyse pas l'apparence de la voiture : beaucoup de véhicules remarquables sont le même modèle avec une peinture différente.

## La base des véhicules

`data/vehicules.csv` (copiée à côté de l'exe au premier lancement) :

| Colonne | Contenu |
|---|---|
| `Nom` | Nom du véhicule remarquable (en anglais, comme dans le jeu) |
| `Marque` | Constructeur (ex. `Progen`, `Western`) |
| `Set` | Collection (ex. `Ultra-Luxe`, `All-Terrain`, `Leonida Man`) |
| `Type` | Classe / style en anglais, utilisé dans le nom (ex. `Super`, `Sedan`, `Chopper`) |
| `TypeFR` | Le même en français, pour l'affichage (ex. `Berline`) |
| `AVerifier` | `type`, `set` ou `marque` quand l'info est déduite et non confirmée |

- Les **sets** proviennent de guides communautaires publics.
- Les **types** ne sont confirmés que pour une partie des véhicules ; les autres sont déduits du modèle de base (colonne `AVerifier`).
- Les 8 véhicules de l'Ultimate Edition ont un set provisoire `Ultimate Edition`.

Corrections bienvenues via *issues* ou *pull requests*. Après modification du CSV : bouton **Base des véhicules… → Non** pour recharger.

`tools/build_db.py` régénère le CSV à partir de `tools/raw.txt` (liste `Nom|Set`).

## Visuels et polices

- Visuels (bannière, enseigne néon, panorama, icône) créés pour le projet avec Nano Banana, dans le dossier `assets/`.
- Pictos YouTube et TikTok (`assets/logo-youtube.png`, `assets/logo-tiktok.png`) : picto designed by [get-picto.com](https://www.get-picto.com).
- Polices intégrées au logiciel : [Bebas Neue](https://fonts.google.com/specimen/Bebas+Neue), [Barlow](https://fonts.google.com/specimen/Barlow) et [Anton](https://fonts.google.com/specimen/Anton), sous licence SIL Open Font License (`fonts/OFL-*.txt`).
- Typo « GTA » des miniatures : la police **Pricedown** (Typodermic Fonts) n'est **pas** incluse, sa licence gratuite n'autorise pas de l'intégrer à un logiciel. Si elle est installée sur le PC, le Mini-Maker l'utilise ; sinon il prend Anton.
- Détourage : modèle [IS-Net « general use »](https://github.com/xuebinqin/DIS) (licence Apache 2.0) au format ONNX publié par [rembg](https://github.com/danielgatis/rembg), téléchargé au premier usage.

## Structure

```
src/Matcher.cs        Normalisation du texte, correspondance exacte/approchée, vote par clip
src/ClipAnalyzer.cs   Extraction d'images (Windows.Media.Editing) + OCR (Windows.Media.Ocr)
src/MainForm.cs       Interface WinForms (glisser-déposer, liste, aperçu, renommage)
src/Theme.cs          Charte Leonida : couleurs, polices intégrées, écran d'accueil
src/Updater.cs        Mises à jour (GitHub Releases), fenêtre et notification Windows
src/Video/            Montage : détection de la carte, plan 1:01, commandes ffmpeg, incrustations, onglet Montage
assets/, fonts/       Visuels, icône et polices libres
data/vehicules.csv    Base des véhicules remarquables
tests/                Tests de la reconnaissance des noms (dotnet run, multiplateforme)
tests/VideoTests/     Tests du moteur de montage avec ffmpeg (rendu réel, durée 61,000 s, chapitres)
tools/                Génération de la base
installer/            Script de l'installateur (Inno Setup)
.github/workflows/    Compilation + installateur + publication automatiques (nouvelle release quand <Version> change)
```

## Statut

Version 3.0 : montage automatique de rushs (YouTube + shorts), IA de vision (Gemini / Claude) pour une voix off qui décrit l'image, musique libre de droits intégrée, TikTok. Historique complet dans [CHANGELOG.md](CHANGELOG.md). La reconnaissance des noms est testée ; la partie Windows (extraction d'images, OCR) est encore à éprouver sur de vrais clips.

---

Projet de fan, non affilié à Rockstar Games ni à Take-Two Interactive. *Grand Theft Auto* et *GTA* sont des marques de Take-Two Interactive.
