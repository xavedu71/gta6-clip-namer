# Nouveautés

## 4.5.0 — Brief CTR, véhicules par marque, banque d'assets, extension navigateur
- **Brief CTR** : image + contexte + 🔥 pour aller vite, ou 4 questions (sujet, émotion, mise en scène, texte) avec 2 à 3 réponses tirées de l'analyse + « Autre… » pour tout expliquer, plus un champ de précisions.
- **Véhicules de la miniature** : menu en cascade par marque (A → Z, puis modèle), versions « ★ Remarquable » rangées sous leur marque, filtre Tous / Base / ★, recherche, jusqu'à 5 véhicules (compteur), sous-menu qui s'ouvre à droite ou à gauche selon la place.
- **Rendu** : rim light du côté et de la couleur de la lumière de la photo, ombre de contact au sol.
- **Banque d'assets partagée** (MiniaMaker) : véhicules, personnages, armes, items, HUD, effets / badges ; lecture publique, cache local, bouton ↻ ; un clic pour l'utiliser en sujet ou en fond. S'active dès que la banque Supabase est configurée.
- **Extension navigateur** (Chrome, Edge, Brave, Opera) téléchargeable depuis l'appli : image en haute qualité + nom exact nettoyé + catégorie. Mode Standard (sur ton PC) par défaut ; Mode Créateur avec une clé créateur pour publier dans la banque partagée (via l'appli et l'Edge Function Supabase « publish-asset », aucune clé service_role dans l'appli ni l'extension).

## 4.4.0 — CTR branché sur l'analyse, 10 miniatures notées, détourage au pixel
- CTR-Optimizer et Production complète : l'IA part de l'analyse du clip (véhicule, région, carte) ou du rush sélectionné (but, fil conducteur, moments clés avec leurs instants, textes du jeu).
- 10 types de miniatures (mystère, rareté, record, avant/après, duel, danger, lieu, question, secret, réaction), chacun noté de 7 à 10 (lisibilité mobile, contraste, synergie titre, hook), triés du meilleur au moins bon, avec aperçu 16:9 ou 9:16. L'A/B exporte les 3 meilleures.
- Détourage : bord resserré au pixel près (frange de l'ancien fond supprimée) et anneau du contour reteinté avec la couleur du sujet.

## 4.3.9
- Images fixes des clips et rushs (Montage véhicules, Montage auto, « Ajuster en grand ») : instant borné à la durée du clip, 2e essai si FFmpeg ne sort rien, servies depuis l'appli (plus jamais bloquées). Si une image échoue, l'erreur FFmpeg exacte est notée au journal au lieu d'un écran noir.
- Une image n'apparaît qu'une fois chargée ; vidéo illisible → image fixe à la place.
- Montage véhicules : panneau de droite vidé quand aucun clip n'est sélectionné, état « analysé » mis à jour dès la fin de l'analyse.

## 4.3.8
- MiniaMaker : Pricedown est détectée même installée « pour moi seul » (dossier Polices de l'utilisateur). Nouveau bouton « J'ai le fichier… » pour l'utiliser sans l'installer.

## 4.3.7
- MiniaMaker : la flèche (ou le cercle) se sélectionne seule — clic dessus ou « ✥ Modifier » — et se déplace librement (elle ne suit plus le sujet), taille, rotation à 360°, « ⇄ Retourner » et couleur à part. « Recentrer » la remet en place automatique.

## 4.3.6
- Aperçus noirs corrigés (« Ajuster en grand » carte / véhicule, Montage auto) : à l'arrêt, l'image exacte du clip est extraite par FFmpeg, même quand Windows n'arrive pas à afficher la vidéo (clips HEVC / HDR de la PS5).
- Fenêtres qui tremblaient : corrigé.
- Montage véhicules : « Retirer » met bien la liste à jour ; message clair si les clips ajoutés sont déjà dans la liste.

## 4.3.5
- Au démarrage, une fenêtre propose d'ajouter ta clé Google AI Studio (gratuite) : elle sert de secours si l'IA intégrée OpenRouter est saturée. « Plus tard » ne la réaffiche plus.

## 4.3.4
- Mise à jour depuis l'appli : l'installateur ne s'arrête plus lui-même à 100 % ; la mise à jour s'installe et l'appli redémarre.

## 4.3.3 — IA gratuite en cascade (OpenRouter → Gemini), sans clé
- **IA intégrée par défaut** : l'appli utilise le relais gratuit Leonida Studio, sans aucune clé à saisir. Tant que le relais n'est pas en ligne, l'appli passe toute seule à tes clés perso, sinon au mode hors ligne (lecture du texte du jeu, base Leonida, FFmpeg) — plus d'erreurs en boucle.
- **Cascade anti-503** : OpenRouter gratuit (`qwen2.5-vl-72b-instruct:free` → `llama-4-scout:free` → autres modèles « :free » qui voient les images → `openrouter/free`), puis Google Gemini (2.5 Flash-Lite → 2.5 Flash → 2.0 Flash-Lite), puis hors ligne. Un modèle saturé (503), limité (429) ou qui ne lit pas les images passe la main tout seul.
- **Clés perso en secours** : si tu as une clé OpenRouter et une clé Gemini, les deux s'enchaînent automatiquement.
- **Réglages** : bouton « ✨ Activer l'IA intégrée (Gratuit) », voyant vert « Connecté : OpenRouter Vision Free (modèle) », bouton « Tester l'IA », clés perso rangées dans « Mode avancé ».
- **Relais Cloudflare 1.1** : plusieurs clés de secours possibles (`OPENROUTER_KEYS`, `GEMINI_KEYS`, séparées par des virgules), toujours stockées uniquement dans les secrets Cloudflare.
- Correctif : la 4.3.2 (installateur qui ferme l'appli avant la mise à jour) n'avait pas pu être publiée — elle est incluse ici.

## 4.3.2
- Installation / mise à jour : l'installateur ferme lui-même l'appli et sa vérification des mises à jour en arrière-plan (fini « DeleteFile a échoué ; code 5 — Accès refusé »).

## 4.3.1
- La base Leonida vérifie toute seule sa mise à jour sur GitHub à chaque démarrage (en arrière-plan ; tes ajouts perso ne sont jamais effacés).

## 4.3.0 — Production complète IA, MiniaMaker-CTR, base Leonida, IA intégrée
- **🚀 Production complète IA** (onglet Montage auto) : à partir des rushs importés (OBS ou clé USB PS5), l'appli enchaîne tout : analyse, vidéo YouTube 16:9, Shorts 9:16, extraction des 3 meilleures images HD (sans menus), puis miniatures CTR prêtes à publier (principale + 2 variantes A/B, en 16:9 et 9:16).
- **MiniaMaker-CTR × CTR-Optimizer** : 3 combos « titre + concept » (curiosité, contraste, choc) dont le texte (0 à 4 mots en 16:9, 0 à 3 en 9:16) ne répète jamais le titre ; règle des 3 éléments (sujet + 1 élément d'attention + texte) ; flèche 3D ou cercle de focus déplaçables ; rim-light sur le sujet ; fond bokeh ; contraste.
- **Audit CTR /10** en direct (lisibilité mobile en 1 s, contraste, synergie titre / miniature, force du hook), **zones mortes** (durée en bas à droite en 16:9 ; bas 20 % et boutons en 9:16) avec correctifs en 1 clic, et **simulateur** du fil YouTube PC et de la grille Shorts.
- **Styles infinis** : décris un style en une phrase ou donne une miniature de référence, l'IA crée le style ; **6 variations** en 1 clic ; **pipette** ; **Ctrl+Z / Ctrl+Y** ; **Décliner 16:9 ↔ 9:16** ; **export A/B (3 versions)** pour YouTube Studio.
- **Base Leonida** (746 fiches, sources citées) : véhicules, collectibles, easter eggs, animaux, lieux, personnages, armes, activités, radios. Elle sert au renommage (« [EASTER EGG][GRASSRIVERS] Skunk Ape »), aux consignes de l'IA, au bonus d'intérêt du montage (easter egg, animal rare…) et aux vrais noms de lieux dans la voix off. Explorateur dans Réglages : compteurs, recherche, ajout, import / export CSV, mise à jour depuis GitHub ; l'IA apprend les éléments nouveaux (« à vérifier »).
- **✨ IA intégrée (sans clé)** via un relais Cloudflare (OpenRouter « :free » puis Gemini, bascule automatique si saturé) — à mettre en ligne une fois (cloudflare-worker/DEPLOY.md). Clé perso Gemini / **OpenRouter** / Claude dans « Mode avancé ».
- **Dock de progression liquide** sous les onglets : vraie progression du moteur, et pendant un montage les 4 étapes réelles (voix off, netteté & couleurs, rendu GPU, mixage audio), puis « Ouvrir la vidéo » / « Dossier ». Pages qui entrent en cascade au changement d'onglet.

## 4.2.2 — Aperçus qui disparaissaient / fenêtre qui clignotait
- **Corrigé : aperçus vides et fenêtre qui clignote** (surtout en agrandissant la fenêtre ou en zoomant dans le Mini-Maker). Le Mini-Maker créait beaucoup de grandes images de travail sans rendre la mémoire de la carte graphique ; une fois pleine, l'affichage effaçait tous les aperçus. Les images de travail sont maintenant libérées tout de suite, la mémoire gardée est plafonnée, et si l'affichage plante quand même il est relancé tout seul.
- **Mini-Maker beaucoup plus fluide** : le fond, les textes et le contour du sujet sont calculés une fois puis réutilisés (≈ 30 ms par image au lieu de 0,6 à 2 s) ; pendant un glisser, un zoom ou un agrandissement de la fenêtre, l'aperçu reste affiché et s'affine à l'arrêt.
- Les erreurs de l'interface sont écrites dans le journal de l'appli, pour pouvoir diagnostiquer un problème à distance.

## 4.2.1 — Détourage précis, éléments libres, fonds
- **Détourage bien plus précis** : deux modèles d'IA travaillent ensemble (le modèle général pour les contours fins + un modèle spécialisé « personnes » qui voit les cheveux et les vêtements en entier). Plus de cheveux ou de haut à moitié transparents ; sujet petit dans l'image = 2e passage zoomé sur lui ; bords calés sur les vrais contours de la photo (filtre guidé) au lieu d'un bord flou. Choix « Type de sujet » : automatique, personnage, véhicule / objet. (≈ 176 Mo de plus à télécharger une fois.)
- **Halo et contour corrigés** : ils ne passent plus à travers le sujet (fini les cheveux « blanchis ») ; pas de trait le long d'un sujet coupé par le bord de la photo (buste), posé directement en bas de la miniature.
- **Plus net** : un sujet agrandi reçoit du piqué ; avertissement si l'image source est trop petite.
- **Chaque élément se déplace librement** : sujet, ligne 1, ligne 2 et badge séparément. Clic pour choisir, glisser, molette = taille, Maj + molette = rotation, flèches du clavier, double-clic = recentrer ; réglages Taille / Rotation dans le panneau. Option **texte derrière le sujet**.
- **Fonds** : photo **sans le sujet** (il est effacé et le trou rempli, plus de « fantôme » flou), photo d'origine, **une autre image** (garder le décor d'une image et mettre le sujet d'une autre), ou décor du style seul ; réglages flou et luminosité.
- La fenêtre de retouche ne tremble plus (fond figé pendant qu'elle est ouverte).

## 4.2.0 — Mini-Maker, mises à jour dans l'appli, clés « AQ. »
- **Nouvel onglet 🖼 Miniatures (Mini-Maker)** : glisse une image de GTA 6 (personnage, véhicule…) et le sujet est **détouré tout seul sur ton PC** (modèle d'IA ISNet, rien n'est envoyé sur Internet ; ≈ 170 Mo téléchargés une seule fois). Bords affinés, petits morceaux parasites supprimés, liseré de l'ancien fond nettoyé.
- **Retouche du détourage** : gomme et pinceau « restaurer » (taille, douceur), image d'origine en transparence, annuler.
- **Miniatures YouTube (1920×1080) et Shorts (1080×1920)** prêtes à publier, en JPEG de moins de 2 Mo : 6 styles « univers GTA 6 » (Néon Vice City, Ocean Drive, Wanted, Écran de chargement, Clean Pro, Mystère) avec contour et halo autour du sujet, rayons, trame, palmiers, soleil rétro, étoiles de recherche, flèche, titre en relief et badge. Sujet et texte se déplacent à la souris, molette pour agrandir.
- **Vraie typo GTA** : si la police **Pricedown** est installée sur le PC, elle est utilisée automatiquement ; sinon **Anton** (incluse).
- **Idées de titres par l'IA** : l'IA regarde l'image et propose 6 titres courts et percutants.
- **Mises à jour sans écran d'installation** : la nouvelle version se télécharge et s'installe en silence depuis l'appli (barre de progression), puis l'appli redémarre toute seule.
- **Clés Gemini « AQ. »** (nouveau format de Google AI Studio) acceptées ; si Google refuse la clé dans l'en-tête, nouvel essai automatique avec la clé dans l'adresse.
- **Nouveau logo partout** : les anciens raccourcis (GTA VI Clip Namer) sont supprimés, les raccourcis Leonida Studio reçoivent le nouveau logo et le cache d'icônes de Windows est rafraîchi.

## 4.1.0 — Intro, verre liquide vivant, nouveau logo
- **Vidéo d'intro au lancement** (avec sa musique) en plein écran, fermeture en fondu à la fin (8,5 s maximum). Boutons en verre en bas à droite : **🔊 Son activé / 🔇 Muet** (retenu d'une fois à l'autre) et **Passer ⏭** (ou Échap / Entrée). Si le son est bloqué, l'intro repart en muet.
- **Verre clair et brillant** : flou léger (8 px), fonds bien plus transparents, bordures fines lumineuses, reflet net en haut ; ombres de texte pour garder un contraste parfait en Sunset comme en Ocean Drive Day.
- **Fond vivant** : travelling lent du décor (effet Ken Burns), parallaxe qui suit la souris, reflets qui ondulent sur l'eau, particules et taches de lumière flottantes (animations GPU, en pause quand la fenêtre est cachée).
- **Liquide** : éclat spéculaire qui fait le tour des bordures des panneaux, caustiques qui dérivent, onde au clic sur les boutons, cartes et segments de la frise, effet ressort au survol ; la pastille d'onglet s'étire comme une goutte d'un onglet à l'autre ; ouverture et fermeture « liquides » des fenêtres.
- **Nouveau logo Leonida Studio** : icône du programme, de la fenêtre, de la barre de titre et visuels de l'installateur.

## 4.0.1
- **Tester l'IA** : teste directement la clé collée dans le champ (plus besoin d'enregistrer avant), affiche chaque étape (connexion, réponse de Google / Anthropic, modèles trouvés, modèle essayé) et le message exact en cas de refus. La clé et le choix d'IA ne sont enregistrés que si le test réussit.
- Clé collée alors que l'IA est sur « Aucune » : l'appli choisit Gemini ou Claude toute seule.
- Une clé enregistrée n'« disparaît » plus : le champ indique « ✔ enregistrée : AIza…1a2B ».
- Avertissement si ce qui est collé ne ressemble pas à une clé (Gemini : « AIza… » ; identifiant OAuth Google Cloud ; espaces ou retour à la ligne).
- Clic droit → Coller fonctionne dans les champs de saisie.

## 4.0.0 — Leonida Studio
- **Nouveau nom : Leonida Studio.** Mise à jour en place depuis GTA VI Clip Namer (mêmes réglages, mêmes dossiers).
- **Nouvelle interface en HTML / CSS affichée par Microsoft Edge WebView2**, « Vice City 2026 × iOS 26 Liquid Glass » : vrai flou d'arrière-plan, reflets spéculaires, transitions fluides entre les onglets (la pastille de l'onglet « coule » de l'un à l'autre), boutons en pilule avec reflet au survol, fenêtre sans bordure avec barre de titre maison (réduire, agrandir, fermer ; aimantation Windows conservée). Ambiances Sunset et Ocean Drive Day instantanées. Vidéos lues directement dans l'appli, captures en HD zoomables, glisser-déposer partout.
- **Sources & Automatisation** (Réglages) : dossiers d'enregistrements et de captures OBS surveillés ; un fichier n'est traité que lorsque sa taille est stable 3 s et qu'OBS l'a libéré ; renommage automatique en fin de rec / screen avec petite notification, ou simple ajout à la file. Indicateur « Surveillance OBS active ».
- **PS5 direct** : import d'une clé USB entière (`PS5\CREATE\Video Clips` et `Screenshots`) ; quand une clé PS5 est branchée, une bannière propose d'importer les nouveaux fichiers seulement.
- **Captures miniatures** : badge SCREEN / MINIATURE, reconnaissance du véhicule à l'image par l'IA (même sans texte du jeu), association automatique avec le clip pris moins de 2 minutes avant / après, nom `… [MINIATURE]` (ou `- Miniature`) avec `_01`, `_02`…, bouton « Copier vers Miniatures ». Horodatage lu dans le nom PS5, l'EXIF ou la date du fichier (OBS).
- **IA plus robuste** : erreurs 503 / 429 = 3 nouveaux essais (1,5 s, 3 s, 6 s) avec un message discret, puis bascule sur un modèle de secours.
- **Fil conducteur** : sur plusieurs rushs, l'IA regarde d'abord tout le lot (chasse aux véhicules d'un set, easter egg, exploration d'une zone…) avant de juger et décrire chaque passage. La voix off reçoit les images clés des passages retenus et explique quoi faire ensuite (lieu, indice, étape suivante).
- **Rushs jusqu'à 3 heures** : analyse par fenêtres de 12 minutes lues au fil de l'eau (mémoire constante), progression détaillée ; frise interactive : verrouiller, supprimer ou laisser le choix automatique pour chaque passage.
- **Sublimer l'image** : netteté douce sur la luminance (`unsharp=5:5:0.65:5:5:0.0`, rapide) ou netteté adaptative CAS (`cas=0.45`, plus fine mais ~2,5× plus lente, en option), contraste / luminosité / saturation (`eq=contrast=1.06:brightness=0.015:saturation=1.14`) et courbe douce, réglables. **Encodeur détecté au démarrage** : NVIDIA (NVENC), AMD (AMF), Intel (Quick Sync), sinon processeur.
- Formats ajoutés : captures WebP, clips MKV / MOV (OBS).

## 3.2.0 — Nouvelle interface « Vice City 2026 × verre fluide »
- **Toute l'interface refaite**, plus lumineuse : décor de coucher de soleil Vice City (dégradé rose / violet / orange / cyan, soleil, palmiers floutés) derrière des **panneaux en verre** (fond flouté, teinte, liseré clair, reflet en haut, ombre douce). Onglets, barres d'outils, tableaux, cartes, frise : tout est en verre.
- **Deux ambiances** : **Sunset** (crépuscule) et **Ocean Drive Day** (turquoise, ciel rose pastel, sable). Bouton en haut à droite ou Réglages → APPARENCE (l'appli redémarre).
- **Boutons en pilule** : rose → corail lumineux pour les actions principales (Créer les shorts, Créer la vidéo YouTube, C'est bon : renommer…, Enregistrer), bleu électrique → cyan pour le cadrage (Ajuster en grand, Re-détecter la carte, Short de ce véhicule), verre pour le reste. Survol animé (250 ms) : léger soulèvement et reflet qui glisse.
- **Titres façon GTA** (CLIP NAMER, noms des véhicules, titres des rushs, onglets) : majuscules, contour et ombre. Onglet actif en or avec liseré lumineux. Texte en Segoe UI blanc, bien contrasté.
- **Frise du montage auto** : segments en verre lumineux — Action rose néon, Calme bleu électrique, Trajet orange doré, Temps mort violet clair.
- **Logos YouTube et TikTok intégrés** : ils s'affichent à côté de tes pseudos en fin de vidéo sans rien choisir (tu peux toujours mettre ta propre image). Pictos : *picto designed by [get-picto.com](https://www.get-picto.com)*.
- Les vidéos produites gardent exactement leur style (couleurs Leonida) : seule l'interface change.

## 3.1.0 — Montage auto plus intelligent
- **« Ce que tu fais dans ce rush »** : une phrase (ex. « easter egg : fragment de météorite + arme unique ») qui guide le choix des moments, l'avis de l'IA, le titre et la voix off.
- **Moments clés ★** : l'appli lit les textes du jeu à l'écran (OCR Windows, sans IA) ; un objet ramassé, une arme obtenue, une récompense ou un mot de ton but devient un moment clé, toujours gardé avec le passage qui y mène, jamais accéléré, et mis en tête des shorts.
- **Trajets** (taxi, conduite pour se rendre quelque part : mouvement régulier sans rien de nouveau) reconnus, en orange sur la frise, gardés en dernier et accélérés si tu les gardes.
- **Coupes propres** : les morceaux sont recollés quand ils se suivent, un petit trou entre deux moments gardés est gardé, et chaque coupe tombe sur un instant calme (pas au milieu d'un bruit ou d'un mouvement brusque).
- **Son décalé corrigé** : les morceaux sont assemblés avec un son sans compression (PCM) puis encodés une seule fois à la fin ; avant, chaque morceau ajoutait ~2 centièmes de silence et le son prenait du retard sur les longues vidéos (aussi corrigé pour les vidéos YouTube par région).
- **IA** : 2 images par long passage, barème clair (objet ramassé / découverte = 9-10, trajet = 0-2), elle peut marquer un moment clé ; durée automatique = tout ce qui est intéressant, sans remplissage.
## 3.0.2
- **Tester l'IA** ne reste plus bloqué sur « Test en cours » : compteur de secondes, réponse ou message d'erreur clair en 45 s maximum.
- Gemini : si le quota gratuit d'un modèle est épuisé (ou s'il n'existe pas pour ta clé), l'appli passe toute seule au modèle suivant (Flash, Flash-Lite…) et retient celui qui marche. Plus de longues attentes inutiles.
## 3.0.1
- **Musique libre de droits** : la recherche renvoyait « 401 Unauthorized ». Openverse refuse plus de 20 résultats par page sans compte : l'appli en demande 20 (bouton « Plus de résultats » pour la suite). Message clair si la limite de recherches (20/min, 200/jour) est atteinte.
## 3.0.0
- **Nouvel onglet « Montage auto »** : dépose un rush de gameplay GTA 6 (même long). L'appli mesure l'image et le son toutes les 0,5 s, découpe en passages (action, calme, temps mort, menu / carte, écran noir), coupe les temps morts et les menus, garde les meilleurs moments, **corrige la lumière** des passages sombres, accélère les longs passages calmes, puis sort une **vidéo YouTube** (titre, description, chapitres, miniature) et **des shorts 1:01 pile** (fond flou ou recadrés) avec voix off, musique et pseudos. Frise colorée du rush : double-clic pour garder / couper un passage.
- **IA qui regarde les images** (Réglages → IA) : **Gemini** (clé gratuite) ou **Claude** (clé payante). Pour les véhicules, elle regarde l'arrivée, la carte et le véhicule et dit précisément où il est (« sous le porche derrière la maison rose ») ; ses phrases changent d'un véhicule à l'autre et collent à ce qu'on voit à l'écran ; leur longueur suit la durée de chaque moment. Sans IA : phrases intégrées variées (plus jamais la même annonce à chaque véhicule).
- **Musique libre de droits** intégrée (Réglages → « Musique libre de droits… ») : recherche par style, écoute, ajout au dossier musique. Uniquement CC0 / domaine public / CC BY (vidéos monétisables) ; le crédit est ajouté tout seul aux descriptions.
- Musique : **WAV**, FLAC, OGG, Opus, AIFF… et sous-dossiers pris en compte.
- **TikTok** : nouveau champ à côté de la chaîne YouTube ; les deux pseudos s'affichent en fin de vidéo **avec leur icône** (générique, ou ton image du logo officiel).
- Voix off : **la dernière phrase n'est plus coupée** par la fin de la vidéo (les phrases sont avancées si besoin).
- Interface : listes déroulantes, champs et barres de défilement sombres, nouvelle fenêtre de réglages en sections, en-tête compact et barres de défilement quand la fenêtre est petite (plus rien de caché).
## 2.1.0
- **Repère sur la carte** : le cercle + la flèche sont maintenant posés **sur la carte du jeu, au curseur** (dans GTA VI le curseur reste au centre de l'écran), pendant tout le passage de la carte. Plus de repère sur le véhicule.
- **Cadrage corrigé** : dans le short, la carte est centrée sur le curseur ; la partie véhicule est cadrée là où tu cliques sur le véhicule.
- **Grand éditeur de cadrage** (bouton « 🔍 Ajuster en grand » ou double-clic sur un aperçu) : image en grand, barre pour parcourir le clip, clic sur la carte = repère, clic sur le véhicule = cadrage, boutons « la carte commence / finit ici ».
- **Détection de la carte bien plus précise** : reconnue à ses couleurs (4 images/s), les zooms ne la coupent plus en deux. Les onglets « Jason et Lucia / Carte / Infos / Progression » sont aussi reconnus.
- **Voix off** (Réglages) : cases **Voix française** et **Voix anglaise**, avec choix de la voix et bouton « ▶ Écouter ». Rien de coché = pas de voix ; les deux = **deux vidéos** (FR et EN). Voix gratuites de Microsoft Edge (edge-tts), installées une fois (~30 Mo). La musique et le son du jeu baissent tout seuls quand la voix parle.
- Vidéos en français : textes à l'écran, description et texte à publier en français ; nouveau champ **Indice (FR)**.
## 2.0.1
- **Vélos** mieux reconnus : marques ajoutées (Tuff BMX, Walter Cruiser, Del Perro Scorcher/Erode). Si le jeu n'affiche que le modèle (« Tuff BMX », « Erode »), l'appli propose maintenant les vélos uniques de ce modèle à vérifier au lieu de ne rien trouver.
- **Avions et bateaux** complétés : les 4 Lapwing Mallard (Blazing, Kyle's, Silver Bullet, Black Dragon), le Lapwing 300-H, le Calder Ambergris Torlan et le Lure Predator Cold Case L35P ont maintenant leur marque et leur type (ils sortaient sans type dans le nom).
- Base : 6 vélos, 13 bateaux, 2 jet-skis, 12 avions, 6 hélicoptères.

## 2.0.0
- Nouvel onglet **Montage vidéo** : transforme tes clips de véhicules en tutos prêts à publier.
- **Shorts / TikTok** verticaux de **1:01 pile** (monétisation), un par véhicule, ou 2–3 véhicules dans un même short : accroche avec le nom du véhicule et son set, carte du jeu en grand, repère animé sur le véhicule + ton indice, fin « Follow » ; textes en anglais, musique.
- **Vidéo YouTube par région** (16:9) : intro, un chapitre par véhicule, rappel du nom en bas de l'écran, fin « Subscribe », musique ; description avec **chapitres** + **miniature** générées.
- Détection automatique du passage de la carte dans chaque clip (menu carte lu à l'écran + changements d'image) et de la région (Vice City, Leonida Keys, Grassrivers, Port Gellhorn, Ambrosia, Mount Kalaga) ; réglage à la main en un clic si besoin.
- Clip trop court pour 1:01 : léger ralenti sur le véhicule et replay de la carte au lieu d'une image figée.
- Moteur vidéo ffmpeg téléchargé automatiquement au premier montage ; accélération NVIDIA (NVENC) si ta carte graphique le permet.
- Bouton « Envoyer au montage » dans l'onglet Renommer.

## 1.2.0
- Nouveau look « Leonida » : couleurs Vice City, polices Bebas Neue et Barlow, bandeau coucher de soleil.
- Écran d'accueil avec le panorama de Vice City et l'enseigne néon Clip Namer.
- Nouvelle icône du logiciel (exe, installateur, menu Démarrer).
- Mises à jour automatiques : le logiciel te prévient quand une nouvelle version sort et l'installe en un clic.
- Option dans l'installateur : notification Windows au démarrage du PC quand une mise à jour est dispo.

## 1.1.0
- Tout automatique : analyse dès le dépôt des fichiers, renommage auto des véhicules reconnus avec certitude.
- Nom final en anglais : `[Set DEMOLITION DERBY][SEDAN] Willard Thirsty Grouse`.
- Reconnaissance mot par mot, jeu en français ou en anglais, suggestions en un clic.

## 1.0.0
- Première version : lecture du nom du véhicule à l'écran (OCR Windows), base de 281 véhicules remarquables, clips et captures.
