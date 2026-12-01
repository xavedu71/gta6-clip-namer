# GTA VI Clip Namer

Renomme automatiquement tes **clips vidéo et captures d'écran PS5 de GTA VI** selon le véhicule remarquable (*Standout Vehicle*, icône jaune) qu'ils montrent :

```
Grand Theft Auto VI_20261201220151.mp4   →   [All-Terrain][Chopper] Western Dirt Rocket Zombie Bobber.mp4
Grand Theft Auto VI_20261201221530.jpg   →   [Ultra-Luxe][Super] Progen Royal Ruby Emerus.jpg
```

Fini le renommage à la main des 280 véhicules à collectionner : tu glisses tes fichiers dans la fenêtre, le logiciel lit le nom du véhicule affiché à l'écran, retrouve son **set** et son **type** dans sa base, et renomme.

## Fonctionnalités

- **Glisser-déposer** de clips (`.mp4`, `.webm`), de captures (`.jpg`, `.png`) ou d'un dossier entier (ex. le dossier `PS5` de la clé USB).
- **Lecture du texte à l'écran (OCR)** avec le moteur intégré à Windows : gratuit, hors ligne, sans IA payante.
  - Clips : images extraites toutes les secondes au début, puis toutes les 2 s.
  - Captures : image entière + 4 zones agrandies pour les petits textes du HUD.
- **Correspondance tolérante aux erreurs de lecture** (0/O, 1/l/I, lettres manquantes, nom sur deux lignes, `&` / `and`…).
- **Base intégrée de 281 véhicules remarquables** avec leur set (`data/vehicules.csv`), modifiable dans Excel ou le Bloc-notes.
- **Contrôle avant renommage** : vert = trouvé avec certitude, orange = probable, rouge = non trouvé. Choix manuel par recherche (3 lettres + Entrée), aperçu de l'image et texte lu affichés.
- Alerte si le même véhicule apparaît sur plusieurs clips (ou plusieurs captures).
- Historique des renommages dans `journal.txt`.

## Installation

Prérequis : Windows 10/11 et le [SDK .NET](https://dotnet.microsoft.com/download) (8 ou plus récent).

1. Télécharge le dépôt (**Code → Download ZIP**) et dézippe-le.
2. Double-clique **`COMPILER.cmd`** : le programme est créé dans le dossier `Programme\GtaClipNamer.exe`.

Ou en ligne de commande :

```bat
dotnet publish GtaClipNamer.csproj -c Release -o Programme
```

## Utilisation

1. Lance `GtaClipNamer.exe`.
2. Glisse tes clips et captures dans la fenêtre.
3. Clique **Analyser**.
4. Vérifie les lignes orange/rouge : clique dessus et choisis le véhicule en bas.
5. Clique **Renommer les fichiers cochés**.

> ⚠️ Le logiciel reconnaît le véhicule **grâce à son nom affiché à l'écran** (notification, nom en montant dedans, menu…). Garde ce moment dans tes clips, ou prends la capture à cet instant. Il n'analyse pas l'apparence de la voiture : beaucoup de véhicules remarquables sont le même modèle avec une peinture différente.

## La base des véhicules

`data/vehicules.csv` (copiée à côté de l'exe au premier lancement) :

| Colonne | Contenu |
|---|---|
| `Nom` | Nom du véhicule remarquable (en anglais, comme dans le jeu) |
| `Marque` | Constructeur (ex. `Progen`, `Western`) |
| `Set` | Collection (ex. `Ultra-Luxe`, `All-Terrain`, `Leonida Man`) |
| `Type` | Classe / style (ex. `Super`, `Muscle`, `Chopper`) |
| `AVerifier` | `type`, `set` ou `marque` quand l'info est déduite et non confirmée |

- Les **sets** proviennent de guides communautaires publics.
- Les **types** ne sont confirmés que pour une partie des véhicules ; les autres sont déduits du modèle de base (colonne `AVerifier`).
- Les 8 véhicules de l'Ultimate Edition ont un set provisoire `Ultimate Edition`.

Corrections bienvenues via *issues* ou *pull requests*. Après modification du CSV : bouton **Base des véhicules… → Non** pour recharger.

`tools/build_db.py` régénère le CSV à partir de `tools/raw.txt` (liste `Nom|Set`).

## Structure

```
src/Matcher.cs        Normalisation du texte, correspondance exacte/approchée, vote par clip
src/ClipAnalyzer.cs   Extraction d'images (Windows.Media.Editing) + OCR (Windows.Media.Ocr)
src/MainForm.cs       Interface WinForms (glisser-déposer, liste, aperçu, renommage)
data/vehicules.csv    Base des véhicules remarquables
tests/                Tests de la reconnaissance des noms (dotnet run, multiplateforme)
tools/                Génération de la base
```

## Statut

Première version (v1.0). La reconnaissance des noms est testée ; la partie Windows (extraction d'images, OCR) est encore à éprouver sur de vrais clips.

---

Projet de fan, non affilié à Rockstar Games ni à Take-Two Interactive. *Grand Theft Auto* et *GTA* sont des marques de Take-Two Interactive.
