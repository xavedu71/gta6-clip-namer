"""Construit data/leonida_catalog.json (9 catégories) à partir de data/vehicules.csv et de listes vérifiées.

Règle : uniquement des éléments cités par des sources publiques après la sortie du jeu (19/11/2026) ou par Rockstar.
Les nombres de collectibles viennent de la communauté (non officiels) : ils sont indiqués comme tels.
Relancer :  python tools/build_catalog.py
"""
import csv, json, re, unicodedata, datetime, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = {
    "dexerto_animaux": "https://www.dexerto.com/wikis/gta-6/animals/",
    "dexerto_armes": "https://www.dexerto.com/wikis/gta-6/weapons/",
    "dexerto_ee": "https://www.dexerto.com/wikis/gta-6/easter-egg-locations/",
    "gtm_ee": "https://gamertagmythras.com/blog/gta-6/gta-6-easter-eggs-secrets",
    "eklipse": "https://blog.eklipse.gg/?p=43114",
    "vgc_radio": "https://www.videogameschronicle.com/guide/gta-6-all-radio-stations-genres-grand-theft-auto/",
    "allthings_map": "https://allthings.how/gta-6-map-locations-every-confirmed-region-in-leonida/",
    "rockstar_perso": "https://www.escapistmagazine.com/all-gta-6-characters-revealed-so-far/",
    "gameleap_act": "https://www.gameleap.com/articles/gta-6-side-activities-businesses",
    "gtabase_act": "https://www.gtabase.com/side-missions/gta-6/",
    "vgc_trailer": "https://videogameschronicle.com/features/gta-6-trailer-easter-eggs-heres-everything-weve-found-so-far",
    "vehicules_csv": "data/vehicules.csv",
}

def slug(s):
    s = unicodedata.normalize("NFD", s).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", "-", s).strip("-")

items = []
def add(cat, tag, nom_en, nom_fr=None, region="", sous_zone="", rarete="commun", mots=None, indice_fr="", indice_en="", source="", extra=None):
    e = {
        "id": f"{cat[:3]}-{slug(nom_en)}", "categorie": cat, "nom_fr": nom_fr or nom_en, "nom_en": nom_en,
        "region": region, "sous_zone": sous_zone, "rarete": rarete, "mots_cles_visuels": mots or [],
        "indice_fr": indice_fr, "indice_en": indice_en, "tag_fichier": tag, "source": SRC.get(source, source),
    }
    if extra: e.update(extra)
    items.append(e)

# ---------------------------------------------------------------- 1) véhicules (base existante, enrichie)
with open(os.path.join(ROOT, "data/vehicules.csv"), encoding="utf-8-sig") as f:
    for r in csv.DictReader(f, delimiter=";"):
        name, make, sset, typ, typfr = r["Nom"].strip(), r["Marque"].strip(), r["Set"].strip(), r["Type"].strip(), r["TypeFR"].strip()
        if not name: continue
        base = name.split()[-1] if name else ""
        add("vehicules", "VEHICULE", name, region="", rarete="unique",
            mots=[w for w in [typ.lower(), typfr.lower(), make.lower(), base.lower()] if w],
            indice_fr=f"{typfr or typ} {make} de la série « {sset} »".strip(), indice_en=f"{typ} by {make}, '{sset}' set".strip(),
            source="vehicules_csv", extra={"fabricant": make, "modele": base, "classe": typ, "classe_fr": typfr, "variante": name, "serie": sset})

# ---------------------------------------------------------------- 2) collectibles (types ; nombres = communauté)
for nom_en, nom_fr, n, desc_fr, mots in [
    ("Collectible Cards", "Cartes à collectionner", "480 (18 séries)", "Cartes à ramasser, revendables chez les prêteurs sur gages", ["carte", "card"]),
    ("Cocaine Flamingos", "Flamants à cocaïne", "125", "Flamants roses en plastique cachés", ["flamant", "flamingo", "rose"]),
    ("WAiNK Scans", "Scans WAiNK", "100 requis", "Photos de lieux, curiosités, sculptures, panneaux Peewees et tags No Flushers avec l'appli WAiNK", ["waink", "scan", "téléphone"]),
    ("Meditation Spots", "Lieux de méditation", "18 (10 lieux)", "Méditations de Jason, de Lucia et à deux", ["méditation", "meditation"]),
    ("Shipwreck Treasures", "Trésors d'épaves", "12 (2 épaves)", "Reliques sous-marines dans deux épaves", ["épave", "trésor", "sous-marin"]),
    ("Underwater Discoveries", "Découvertes sous-marines", "33", "Objets trouvés en plongée", ["plongée", "sous-marin"]),
    ("Book Swaps", "Échanges de livres", "7", "Boîtes d'échange de livres", ["livre", "boîte"]),
    ("Magazines, Books & Comics", "Magazines, livres et BD", "27", "Lectures à collectionner", ["magazine", "livre", "bd"]),
    ("Animal Records", "Fiches d'animaux", "255", "Animaux à étudier pour les decks de cibles", ["animal"]),
    ("Vehicle Discoveries", "Découvertes de véhicules", "277 modèles", "Modèles de véhicules découverts", ["véhicule"]),
    ("Stunts", "Cascades", "397", "Sauts, passages sous les ponts, vols au ras du sol, sauts en parachute", ["cascade", "saut", "stunt"]),
]:
    add("collectibles", "COLLECTIBLE", nom_en, nom_fr, rarete="collection", mots=mots, indice_fr=f"{desc_fr} — nombre : {n} (communauté, non officiel)", indice_en=f"Count: {n} (community-sourced)", source="eklipse")

# ---------------------------------------------------------------- 3) easter eggs
for nom_en, nom_fr, ref, region, zone, mots in [
    ("Literal Easter Egg Nest", "Le vrai œuf de Pâques", "le mot lui-même", "Vice City", "Tour radio au nord de Hamlet, Vice-Dale County", ["nid", "œuf", "tour radio"]),
    ("UFO Abduction & Alien Base", "Enlèvement OVNI et base alien", "mythe des enlèvements extraterrestres", "Port Gellhorn", "Route au nord-ouest du Starlet Motel, Kelly County (la nuit, chapitre 2)", ["ovni", "ufo", "lumière", "alien"]),
    ("Skunk Ape (Bigfoot)", "Skunk Ape (Bigfoot)", "le Bigfoot de Floride", "Grassrivers", "Marais autour de Cottonmouth Lake, Mariana County", ["bigfoot", "singe", "marais", "créature"]),
    ("Giant Crab", "Crabe géant", "expériences de l'avant-poste", "Grassrivers", "Avant-poste de recherche de Pelican Valley (en bateau)", ["crabe", "géant"]),
    ("Cool Dog (Jet Ski Dog)", "Cool Dog, le chien en jet-ski", "un vrai chien en jet-ski de Floride", "Leonida Keys", "Gambit Bay, quand on est perdu en mer", ["chien", "jet-ski", "mer"]),
    ("Michael's Boat", "Le bateau de Michael", "GTA V", "Leonida Keys", "À côté de la maison de Jason à Key Lento", ["bateau", "gta v"]),
    ("Arthur Morgan's Hat", "Le chapeau d'Arthur Morgan", "Red Dead Redemption 2", "Port Gellhorn", "Vide-grenier au sud de Port Gellhorn (dès le chapitre 2)", ["chapeau", "red dead"]),
    ("San Andreas Photo House", "La maison aux photos de San Andreas", "GTA San Andreas", "Vice City", "Leonard County (Belville)", ["photo", "san andreas"]),
    ("Dexter's Apartment", "L'appartement de Dexter", "série Dexter", "Vice City", "Trinity Apartments, Washington Island", ["appartement", "dexter"]),
    ("Brian O'Conner's Eclipse", "L'Eclipse de Brian O'Conner", "Fast and Furious", "Vice City", "Garage d'une villa sur Vespucci Island", ["voiture", "fast and furious"]),
    ("SpongeBob's Pineapple", "L'ananas de Bob l'éponge", "Bob l'éponge", "Grassrivers", "Arrêt de bus de Cicada Avenue, près de Bluegrass", ["ananas", "bob"]),
    ("Marbelle Hotel", "Hôtel Marbelle", "Silent Hill", "Vice City", "Sud de Crosstown", ["hôtel", "silent hill", "brouillard"]),
    ("No Flushers", "No Flushers", "parodie de complotistes", "", "Affiches « Stop! Don't Flush », dont les toilettes du Nine1Nine", ["affiche", "toilettes", "qr code"]),
]:
    add("easter_eggs", "EASTER EGG", nom_en, nom_fr, region=region, sous_zone=zone, rarete="secret", mots=mots, indice_fr=f"Clin d'œil : {ref}", indice_en=f"Reference: {ref}", source="gtm_ee")
for n in ["Christine (Stephen King)", "Dominic Toretto", "Driscoll Tower", "Final Fantasy 7 Shoes", "Ghost Ship", "Hyde Island Hunt (Manhunt / Saw)", "Immortal Man",
          "Kraken", "Looney Tunes", "Merman", "Mushroom", "Pennywise Killer Clown", "Pet Sematery", "Red Hulk", "Robot Doll Warehouse"]:
    add("easter_eggs", "EASTER EGG", n, rarete="secret", mots=[w.lower() for w in re.findall(r"[A-Za-z]{4,}", n)][:4], indice_fr="Easter egg signalé (emplacement à préciser)", source="dexerto_ee")

# ---------------------------------------------------------------- 4) animaux
FR = {"American Alligator": "Alligator américain", "Albino American Alligator": "Alligator américain albinos", "American Crocodile": "Crocodile américain", "American Black Bear": "Ours noir",
      "American Red Fox": "Renard roux", "Gray Fox": "Renard gris", "Black Fox": "Renard noir", "Golden Fox": "Renard doré", "Whitetail Deer": "Cerf de Virginie", "Piebald Whitetail Buck": "Cerf de Virginie pie",
      "Wild Boar": "Sanglier", "Spotted Wild Boar": "Sanglier tacheté", "Northern Raccoon": "Raton laveur", "Northern Albino Raccoon": "Raton laveur albinos", "Nine-Banded Armadillo": "Tatou à neuf bandes",
      "Leonida Panther": "Panthère de Leonida", "Leonida Black Panther": "Panthère noire de Leonida", "Leonida Bobcat": "Lynx roux de Leonida", "Leonida Black Bobcat": "Lynx roux noir de Leonida",
      "Northern Coyote": "Coyote", "Green Iguana": "Iguane vert", "Snapping Turtle": "Tortue serpentine", "Eastern Diamondback Rattlesnake": "Crotale diamantin", "Eastern Coral Snake": "Serpent corail",
      "Corn Snake": "Serpent des blés", "Cane Toad": "Crapaud buffle", "Canada Goose": "Bernache du Canada", "Nile Monitor": "Varan du Nil", "North American River Otter": "Loutre de rivière", "Nutria": "Ragondin",
      "Bottlenose Dolphin": "Grand dauphin", "Short-Beaked Common Dolphin": "Dauphin commun", "Leonida Manatee": "Lamantin de Leonida", "Bengal Tiger": "Tigre du Bengale", "Chimpanzee": "Chimpanzé",
      "Brown Rat": "Rat brun", "American Quarter Horse": "Cheval quarter horse", "Holstein Cattle": "Vache Holstein", "American Flamingo": "Flamant des Caraïbes", "American White Pelican": "Pélican d'Amérique",
      "Eastern Brown Pelican": "Pélican brun", "Bald Eagle": "Pygargue à tête blanche", "Golden Eagle": "Aigle royal", "Roseate Spoonbill": "Spatule rosée", "Great Blue Heron": "Grand héron",
      "Great Egret": "Grande aigrette", "American White Ibis": "Ibis blanc", "Turkey Vulture": "Urubu à tête rouge", "Black Vulture": "Urubu noir", "Scarlet Macaw": "Ara rouge", "Blue-And-Yellow Macaw": "Ara bleu et jaune",
      "Indian Peacock": "Paon bleu", "Western Osprey": "Balbuzard pêcheur", "Peregrine Falcon": "Faucon pèlerin", "Rock Pigeon": "Pigeon biset", "Laughing Gull": "Mouette atricille", "Wood Stork": "Tantale d'Amérique",
      "Tiger Shark": "Requin-tigre", "Blacktip Shark": "Requin bordé", "Moon Jellyfish": "Méduse aurélie", "Spotted Eagle Ray": "Raie léopard", "Atlantic Goliath Grouper": "Mérou géant", "Blue Land Crab": "Crabe terrestre bleu",
      "Green Sea Turtle": "Tortue verte", "Gopher Tortoise": "Tortue gaufrée", "American Bullfrog": "Ouaouaron", "Great Barracuda": "Grand barracuda", "Atlantic Tarpon": "Tarpon", "Largemouth Bass": "Achigan à grande bouche",
      "Mahi-Mahi": "Coryphène (mahi-mahi)", "Channel Catfish": "Barbue de rivière", "Polar Bear": "Ours polaire", "Dodo": "Dodo"}
def animals(group, sous, names):
    for n in names:
        rare = "unique" if n.startswith("Unique") else "rare" if any(w in n for w in ("Albino", "Black ", "Golden", "Piebald", "Super Red", "Axanthic", "Silver", "White ")) else "commun"
        add("animaux", "FAUNE", n, FR.get(n), sous_zone=sous, rarete=rare, mots=[w.lower() for w in n.replace("-", " ").split() if len(w) > 3][-2:], source="dexerto_animaux")
animals("chasse", "Animal de chasse", ["Albino American Alligator", "American Alligator", "Albino Spectacled Caiman", "American Black Bear", "American Crocodile", "American Red Fox", "Black Fox", "Blue Axanthic Iguana", "Box Turtle", "Canada Goose", "Cane Toad", "Corn Snake", "Eastern Coral Snake", "Eastern Cottontail Rabbit", "Eastern Diamondback Rattlesnake", "Eastern Gray Squirrel", "Eastern Spotted Skunk", "Gloriana Opossum", "Golden Fox", "Gray Fox", "Green Iguana", "Gulf Coast Box Turtle", "Leonida Black Bobcat", "Leonida Bobcat", "Leonida Black Panther", "Leonida Cottonmouth", "Leonida Kingsnake", "Leonida Panther", "Leonida Wild Turkey", "Leonida Wild White Tom", "Marsh Rabbit", "Mosaic Mottled Duck", "Mottled Duck", "Nile Monitor", "Nine-Banded Armadillo", "North American River Otter", "Northern Albino Raccoon", "Northern Black Coyote", "Northern Coyote", "Northern Raccoon", "Northern Silver Coyote", "Nutria", "Piebald Whitetail Buck", "Round-Tailed Muskrat", "Snapping Turtle", "Softshell Turtle", "Soot-Spotted Cottontail Rabbit", "Spectacled Caiman", "Spotted Wild Boar", "Super Red Iguana", "White River Otter", "Whitetail Deer", "Wild Boar", "Unique Swamp Alligator", "Unique Black Bear", "Unique Wild Boar", "Unique Coyote", "Unique Crocodile", "Unique Buck", "Unique White Fox", "Unique Panther"])
animals("poisson", "Poisson", ["American Eel", "Atlantic Spadefish", "Atlantic Spanish Mackerel", "Atlantic Tarpon", "Black Drum", "Bluegill", "Bluestriped Grunt", "Channel Catfish", "Cobia", "Common Snook", "Great Barracuda", "Green Moray Eel", "Lake Chubsucker", "Largemouth Bass", "Leonida Gar", "Littlehead Porgy", "Mahi-Mahi", "Northern Red Snapper", "Permit", "Redbreast Sunfish", "Redfin Pickerel", "Rock Sea Bass", "Salt Fish", "Stoplight Parrotfish", "Striped Bass", "Tiger Grouper", "Yellowtail Snapper"])
animals("mammifere", "Mammifère", ["American Quarter Horse", "Bengal Tiger", "Bottlenose Dolphin", "Brown Rat", "Chimpanzee", "Gulf Coast Sheep", "Holstein Cattle", "Leonida Manatee", "Short-Beaked Common Dolphin", "White-Headed Capuchin"])
animals("reptile", "Reptile / amphibien", ["American Bullfrog", "Gopher Tortoise", "Green Tree Frog", "Green Sea Turtle", "Southern Leopard Frog"])
animals("oiseau", "Oiseau", ["American Anhinga", "American Barn Owl", "American Crow", "American Flamingo", "American Pekin Duck", "American Robin", "American White Ibis", "American White Pelican", "Bald Eagle", "Black-Capped Chickadee", "Black Vulture", "Blue Jay", "Blue-And-Yellow Macaw", "Caspian Tern", "Common Loon", "Crested Caracara", "Cubalaya Chicken", "Double-Crested Cormorant", "Eastern Brown Pelican", "Eastern Great Horned Owl", "Glossy Ibis", "Golden Eagle", "Great Blue Heron", "Great Egret", "Herring Gull", "House Finch", "House Sparrow", "Indian Peacock", "Killdeer", "Laughing Gull", "Leghorn Chicken", "Magnificent Frigatebird", "Monk Parakeet", "New World Oriole", "Northern Mockingbird", "Peregrine Falcon", "Purple Gallinule", "Red-Bellied Woodpecker", "Red-Crowned Parrot", "Red-Shouldered Hawk", "Red-Tailed Hawk", "Rock Pigeon", "Roseate Spoonbill", "Scarlet Macaw", "Scrub Jay", "Spotted Sandpiper", "Tricolored Heron", "Trumpeter Swan", "Turkey Vulture", "Western Osprey", "Whooping Crane", "Wood Stork"])
animals("aquatique", "Animal marin", ["Atlantic Goliath Grouper", "Blacktip Shark", "Blue Land Crab", "Moon Jellyfish", "Spotted Eagle Ray", "Tiger Shark"])
animals("rare", "Animal insolite", ["Ride 'em Chihuahua", "Diva Poodle", "Dodo", "Polar Bear"])

# ---------------------------------------------------------------- 5) monuments et lieux
for n, d, mots in [("Vice City", "Grande ville façon Miami : vie nocturne, plages, gratte-ciel", ["ville", "plage", "néons", "gratte-ciel"]),
                   ("Leonida Keys", "Îles tropicales reliées par des ponts, au sud", ["îles", "pont", "mer turquoise"]),
                   ("Grassrivers", "Marais du sud-ouest : mangroves, hydroglisseurs", ["marais", "mangrove", "hydroglisseur", "alligator"]),
                   ("Port Gellhorn", "Ville portuaire décrépite : motels, centres commerciaux vides", ["port", "motel", "golfe"]),
                   ("Ambrosia", "Cœur industriel au bord du lac Leonida, raffinerie de sucre Allied Crystal", ["raffinerie", "usine", "lac"]),
                   ("Mount Kalaga National Park", "Forêts, canyons et rivières du nord", ["forêt", "montagne", "rivière", "parc"])]:
    add("monuments_lieux", "LIEU", n, region=n, sous_zone="Région", rarete="region", mots=mots, indice_fr=d, source="allthings_map")
for c, town in [("Vice-Dale County", "Vice City"), ("Leonard County", "Waning Sands"), ("Ambrosia County", "Ambrosia, Lake Leonida"), ("Kelly County", "Port Gellhorn"), ("Mariana County", "Grassrivers, Leonida Keys")]:
    add("monuments_lieux", "LIEU", c, region=town.split(",")[0], sous_zone="Comté", mots=["comté"], indice_fr=f"Comté : {town}", source="allthings_map")
for d in ["Ocean Beach", "South Beach", "Downtown Vice City", "Little Cuba", "La Perle", "Stockyard", "Vice City Port", "Vice Beach", "Venetian Islands", "Rockridge", "Washington Beach", "Vice City International Airport"]:
    add("monuments_lieux", "LIEU", d, region="Vice City", sous_zone="Quartier", mots=[w.lower() for w in d.split() if len(w) > 3], source="allthings_map")
for d in ["Hamlet", "Belville", "Catalan Key", "Dalton Island", "Gloriana Key", "Leaf Links", "Tequesta Retreat", "Starfish Island", "Lake Leonida", "Waning Sands"]:
    add("monuments_lieux", "LIEU", d, region="Vice City" if d not in ("Lake Leonida",) else "Ambrosia", sous_zone="Lieu", source="allthings_map")
for d, reg in [("Allied Crystal Sugar Refinery", "Ambrosia"), ("Vercetti Estate", "Leonida Keys"), ("Jack of Hearts", "Vice City"), ("Malibu Club", "Vice City"), ("Starlet Motel", "Port Gellhorn"),
               ("Ocean View Hotel", "Vice City"), ("Sahara Arena", "Vice City"), ("Leonida Penitentiary", ""), ("Vice City Metro Station", "Vice City"), ("Tisha-Wocka Flea Market", ""), ("Rideout Customs", "")]:
    add("monuments_lieux", "LIEU", d, region=reg, sous_zone="Monument / commerce", rarete="monument", mots=[w.lower() for w in d.split() if len(w) > 3], source="allthings_map")

# ---------------------------------------------------------------- 6) personnages (officiels Rockstar + rencontres de quêtes)
for n, role in [("Lucia Caminos", "Protagoniste"), ("Jason Duval", "Protagoniste"), ("Cal Hampton", "Ami de Jason, associé de Brian Heder"), ("Boobie Ike", "Entrepreneur (immobilier, club Jack of Hearts, Only Raw Records)"),
                ("Dre'Quan Priest", "Producteur, Only Raw Records"), ("Bae-Luxe", "Real Dimez (duo de rap)"), ("Roxy", "Real Dimez (duo de rap)"), ("Raul Bautista", "Braqueur de banques"),
                ("Brian Heder", "Ancien contrebandier"), ("Lori Heder", "Épouse de Brian Heder"), ("DWNPLY", "Rappeur de Vice City")]:
    add("personnages", "PERSO", n, rarete="principal" if role == "Protagoniste" else "secondaire", mots=[n.split()[0].lower()], indice_fr=role, source="rockstar_perso")
for n, role in [("Yago", "Pilote de rue de Little Cuba (Strangers & Freaks)"), ("Yasmani", "Braquages de bijouteries (Strangers & Freaks)"), ("Randy", "Liste de souhaits (Strangers & Freaks)"),
                ("Tyrone", "Guerre aux labos Kitty Litter (Strangers & Freaks, Jason)"), ("Dunk", "Tuyaux de braquage (Strangers & Freaks)")]:
    add("personnages", "PERSO", n, rarete="secondaire", mots=[n.lower()], indice_fr=role, source="gameleap_act")
add("personnages", "PERSO", "Real Dimez", rarete="secondaire", mots=["real dimez", "duo"], indice_fr="Duo de rap (Bae-Luxe et Roxy), Only Raw Records", source="rockstar_perso")

# ---------------------------------------------------------------- 7) armes et équipements
W = {"Pistolet": "Scorpio Nipper .38, Girardi ES9, Klose K17, Duke 1922, Girardi ES18, Klose K17 MCD, Schlamm DRX, Fairview Kalinga .50, Assassin Nipper .38, Black Eagle Import Kalinga, Caminos Signature K17, Deadringer 1992, Duval Signature ES9, Gil's Kalinga .50, Martha's 1992, Money Bag 1992, Nite Raptor K17, PTT Youngin$ K17, Rogue Alpha DRX, San4San K17, Sand Storm ES9, Stoner K17 MCD, The Patriarch DRX, The Silver 1992, Turnt Nipper .38",
     "Revolver": "Wortham WCR1, Hawk & Little .38, Duke Mustang .357, Scorpio Akulus, Cargo H&L .38, Couch Potato Mustang .357, Donnie's H&L .38, Hawk & Little Morgan, Honky Tonk Mustang .357, Iron & Oak WCR-1, Jack Sheepe H&L .38, Lyle's H&L .38, Swamp Bait Akulus",
     "Pistolet-mitrailleur": "Wortham W-10, Zhang Wu Type 9, Deever Tech DSG, BZI Vatra, Schlamm DW-9, Vom Feuer VF5, Vom Feuer VF5C, ADB PD-90, Chromium W-10, Chronic Vatra, Conspiracist Type 9, Crabshack VF5, Dazzler DW-9, Double Cross Vatra, Guardia Brothers VF5, Little Friend W-10, Marabunta Grande Type 9, Moneymaker W-10, Neon Sunset Type 9, Scrapper VF5C, Spangled Vatra",
     "Fusil à pompe": "Fortune & Son Moreland 850, Fortune & Son Gorse 425, Shrewsbury Drifter, Shrewsbury Hobo, Mason & Keen Longshot, Mason & Keen Shortstraw, Girardi AZ1200, Girardi Verro, Girardi Super400, Kozlov KVGA-12, Goodwin Comshot 12, Backdoor Hobo, Basher Gorse 425, Bruiser Super400, Darknite Drifter, Dirty Drifter, Final Chapter KVGA-12, Final Chapter Shortstraw, Gutterball Moreland 850, Hellspawn Comshot 12, Hostile Super400, Nitepower AZ1200, San4San Gorse 425, Smuggler Gorse 425, Throttler Verro, Unpacked Comshot 12, Watcher Pro Moreland 850, Woodhatch Longshot",
     "Fusil d'assaut": "Duke 556, Hillinger Heathen, Vom Feuer VF-G1, Kozlov KZ-59, Kozlov Hind, ADB FRA, Clunker 556, Cockroach Xtreme 556, Cold War 556, Drug Mule KZ-59, GRX 556, Kingpin Heathen, Kolt & Associates 556, La Polilla Negra KZ-59, La Polilla Negra VF-G1, Little Cuba Hind, Marabunta Grande KZ-59, Nightmare KZ-59, Pete's KZ-59, San4San KZ-59, Star Spangled 556",
     "Fusil tactique": "Hawk & Little Mediator, Wortham W-14, Hillinger M306, Hillinger M306 TMR, Black Eagle Import M306 TMR, Mossy Mediator",
     "Fusil de précision": "Fortune & Son Laird 350, Shrewsbury SM-69, Shrewsbury SMS-01, Fairview FF-SR, Fairview FF-50, Cruel Huntsman's SM-69, FIB SM-69, Fincredible Laird 350, Firebreak SM-69, IAA SMS-01, Internal Affairs FF-SR, Killtelligence SM-69, Kingfishers Laird 350, Twin's Laird 350",
     "Mitrailleuse": "ADB M350, Goodwin LMG 6, Mercenary LMG 6",
     "Lanceur": "Hillinger Boomer, Deever Tech GLR40, Hauners H-AT",
     "Arme blanche": "Hunting Knife, Bushcraft Knife, EDC Knife, Survival Knife, Diving Knife, Switchblade, Combat Knife, Brass Knuckles, Baton, Cursed Knife, Explorer's Knife, Shark Knife, Soldier's Combat Knife, Tallaloko Knife",
     "Carabine de petit gibier": "Kingfishers W-22, Redneck W-22"}
BASES = {"Scorpio Nipper .38", "Girardi ES9", "Klose K17", "Duke 1922", "Girardi ES18", "Klose K17 MCD", "Schlamm DRX", "Fairview Kalinga .50", "Wortham WCR1", "Hawk & Little .38", "Duke Mustang .357", "Scorpio Akulus", "Wortham W-10", "Zhang Wu Type 9", "Deever Tech DSG", "BZI Vatra", "Schlamm DW-9", "Vom Feuer VF5", "Vom Feuer VF5C", "ADB PD-90", "Duke 556", "Hillinger Heathen", "Vom Feuer VF-G1", "Kozlov KZ-59", "Kozlov Hind", "ADB FRA", "Hawk & Little Mediator", "Wortham W-14", "Hillinger M306", "Hillinger M306 TMR", "Fortune & Son Laird 350", "Shrewsbury SM-69", "Shrewsbury SMS-01", "Fairview FF-SR", "Fairview FF-50", "ADB M350", "Goodwin LMG 6", "Hillinger Boomer", "Deever Tech GLR40", "Hauners H-AT", "Kingfishers W-22"}
for cls, names in W.items():
    for n in [x.strip() for x in names.split(",")]:
        add("armes_equipements", "ARME", n, sous_zone=cls, rarete="standard" if n in BASES or cls == "Arme blanche" else "variante unique", mots=[cls.lower()], indice_fr=cls, source="dexerto_armes")

# ---------------------------------------------------------------- 8) activités et événements
for n, fr, mots in [("Strangers & Freaks", "Rencontres insolites (quêtes de personnages)", ["rencontre"]), ("Bank Jobs", "Braquages de banques", ["banque", "braquage"]),
                    ("Convenience Store Robberies", "Braquages de supérettes", ["supérette", "braquage", "caisse"]), ("Fishing", "Pêche", ["pêche", "canne"]), ("Hunting", "Chasse", ["chasse", "fusil"]),
                    ("Pool", "Billard", ["billard"]), ("Basketball", "Basket", ["basket", "panier"]), ("Drone Racing", "Courses de drones", ["drone"]), ("Car Meets", "Rassemblements de voitures", ["rassemblement", "voitures"]),
                    ("Boat Meets", "Rassemblements de bateaux", ["bateaux"]), ("Jet Skiing", "Jet-ski", ["jet-ski"]), ("Airboat Rides", "Hydroglisseur", ["hydroglisseur", "marais"]), ("Scuba Diving", "Plongée sous-marine", ["plongée"]),
                    ("Nightclubs", "Boîtes de nuit", ["boîte", "danse"]), ("Strip Clubs", "Clubs de strip-tease", ["club"]), ("Dancing", "Danse", ["danse"]), ("Weightlifting", "Musculation", ["muscu"]),
                    ("Street Racing", "Courses de rue", ["course", "voiture"]), ("Random Events", "Événements aléatoires", ["événement"]), ("Social Media", "Réseaux sociaux", ["téléphone"]), ("Video Games", "Jeux vidéo", ["arcade"]),
                    ("Stunt Jumps", "Sauts et cascades", ["saut", "rampe"]), ("Meditation", "Méditation", ["méditation"])]:
    add("activites_events", "ACTIVITE", n, fr, mots=mots, source="gameleap_act" if n in ("Pool", "Drone Racing", "Fishing", "Hunting", "Basketball") else "gtabase_act")

# ---------------------------------------------------------------- 9) culture, radios et marques
for n, g in [("Afrobank FM", "Musique africaine"), ("Back Country Radio", "Country"), ("The Chamber 106.6", "Metal"), ("Circoloco Records Radio", "Électro"), ("Cocoteo FM", "Latino"), ("Dirty South Classics", "Rap"),
             ("Emotion 98.3", "Ballades"), ("Flash FM", "Pop"), ("Gloriana Blues Radio", "Blues"), ("Honey FM", "R&B"), ("Kaleidoscope FM", "Synthpop"), ("Leonida Jazz Radio", "Jazz"), ("Radio La Ola", "Salsa"),
             ("Radio On-U", "Reggae"), ("Stockyard FM", "Party / électro"), ("Symphony FM", "Classique"), ("The Wipe", "Talk-show"), ("VCRR", "Trap"), ("Vice City FM", "Années 80"), ("V-Rock", "Rock"),
             ("WKTT", "Talk-show"), ("Worldwide FM", "House")]:
    add("culture_radios", "RADIO", n, sous_zone="Station de radio", mots=["radio", g.lower()], indice_fr=g, source="vgc_radio")
for n, d, src in [("Only Raw Records", "Label de Boobie Ike et Dre'Quan Priest", "rockstar_perso"), ("WAiNK", "Appli téléphone des scans de curiosités", "eklipse"),
                  ("Sol Sisters", "Parasols de Vice Beach", "vgc_trailer"), ("Patriot Beer", "Marque de bière", "vgc_trailer"), ("Peewees", "Panneaux publicitaires à scanner", "eklipse")]:
    add("culture_radios", "MARQUE", n, sous_zone="Marque", mots=[n.lower()], indice_fr=d, source=src)

# ---------------------------------------------------------------- sortie
seen = set(); out = []
for e in items:
    if e["id"] in seen: e["id"] += "-" + str(sum(1 for x in out if x["id"].startswith(e["id"])) + 2)
    seen.add(e["id"]); out.append(e)
cats = ["vehicules", "collectibles", "easter_eggs", "animaux", "monuments_lieux", "personnages", "armes_equipements", "activites_events", "culture_radios"]
doc = {"version": datetime.date.today().isoformat(), "jeu": "Grand Theft Auto VI (sortie le 19/11/2026)",
       "note": "Sources publiques citées pour chaque fiche. Les nombres de collectibles sont ceux de la communauté (non officiels) ; la base s'enrichit dans l'appli.",
       "categories": {c: sum(1 for e in out if e["categorie"] == c) for c in cats}, "items": out}
with open(os.path.join(ROOT, "data/leonida_catalog.json"), "w", encoding="utf-8") as f:
    json.dump(doc, f, ensure_ascii=False, indent=1)
print(json.dumps(doc["categories"], ensure_ascii=False), "total", len(out))
