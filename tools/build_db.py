# base model -> (manufacturer, type)  ; type = in-game style class, best effort
BASE = {
 "Emerus":("Progen","Super"),"Tempesta":("Pegassi","Super"),"Vitello":("Pegassi","Super"),
 "Thrax":("Truffade","Super"),"Infernus":("Pegassi","Super"),"Furia":("Grotti","Super"),
 "Zorrusso":("Pegassi","Super"),"Cheetah":("Grotti","Super"),"RSX":("Grotti","Sport"),
 "Jubilee":("Enus","SUV"),"Dubsta":("Benefactor","SUV"),"Baller":("Gallivanter","SUV"),
 "Baller ST-D":("Gallivanter","SUV"),"Cavalcade":("Albany","SUV"),"Astron":("Pfister","SUV"),
 "Toros":("Pegassi","SUV"),"APOC":("Ubermacht","SUV"),"Dorado":("Bravado","SUV"),"Crawler":("","SUV"),
 "Kamacho":("Canis","Off-Road"),"Caracara":("Vapid","Off-Road"),"Sandking":("Vapid","Off-Road"),
 "Rebel":("Karin","Off-Road"),"Bandito":("BF","Off-Road"),"Outlaw":("Nagasaki","Off-Road"),
 "Injection":("BF","Off-Road"),"Marshall":("Vapid","Off-Road"),"Riata":("Vapid","Off-Road"),
 "Dominator Buggy":("Vapid","Off-Road"),"Rhode":("Rugger","Off-Road"),
 "Street Blazer":("Nagasaki","Quad Bike"),"Verus":("Dinka","Quad Bike"),
 "Rancher":("Declasse","Pickup"),"Bobcat":("Declasse","Pickup"),"Walton":("","Pickup"),
 "Reclaimer":("Vapid","Pickup"),"Bison":("Bravado","Pickup"),
 "Youga":("Bravado","Van"),"Burrito":("Declasse","Van"),"Boxville":("Brute","Van"),"Shifter":("Vapid","Van"),
 "Journey":("Zirconium","Van"),"Moocher":("Willard","Van"),"Woodland":("Schyster","Van"),
 "Phantom":("JoBuilt","Commercial"),"Grouse":("Willard","Sedan"),
 "Ganado":("Vapid","Muscle"),"Dominator":("Vapid","Muscle"),"Gauntlet":("Bravado","Muscle"),
 "Stallion":("Classique","Muscle"),"Vigero":("Declasse","Muscle"),"Picador":("Cheval","Muscle"),
 "Slamvan":("Vapid","Muscle"),"Ruiner":("Imponte","Muscle"),"Phoenix":("Imponte","Muscle"),
 "Chino":("Dundreary","Muscle"),"Buccaneer":("Albany","Muscle"),"Manana":("Albany","Muscle"),
 "Tulip":("Declasse","Muscle"),"Vamos":("Declasse","Muscle"),"Devanity":("Albany","Muscle"),
 "Hermes":("Albany","Muscle"),"Deviant":("Schyster","Muscle"),"Yosemite":("Declasse","Muscle"),
 "Hustler":("Vapid","Coupe"),"Windsor":("Buckingham","Coupe"),"Akane":("Declasse","Coupe"),
 "Stanier":("Vapid","Sedan"),"Emperor":("Albany","Sedan"),"Sungrazer":("","Sedan"),
 "Parkland":("Declasse","Sedan"),"Jugular":("Ocelot","Sedan"),"Schafter":("Benefactor","Sedan"),
 "Elegy":("Annis","Sport"),"Cypher":("Ubermacht","Sport"),"Coquette":("Invetero","Sport"),
 "Coquette Classic":("Invetero","Sport Classic"),"Comet":("Pfister","Sport"),
 "Comet Retro":("Pfister","Sport Classic"),"Growler":("Pfister","Sport"),"Penumbra":("Maibatsu","Sport"),
 "Sultan":("Karin","Sport"),"Futo":("Karin","Sport"),"Paragon":("Enus","Sport"),"Banshee":("Bravado","Sport"),
 "Mamba GT":("Declasse","Sport Classic"),"Schutzen":("","Sport"),
 "Blista":("Dinka","Compact"),"Chavos":("Dinka","Compact"),
 "Sovereign":("Western","Chopper"),"Avarus":("LCC","Chopper"),"Zombie Bobber":("Western","Chopper"),
 "Nightblade":("Western","Chopper"),
 "Sanchez":("Maibatsu","Dirtbike"),"Manchez":("Maibatsu","Dirtbike"),"Enduro":("Dinka","Dirtbike"),
 "Cliffhanger":("Western","Dirtbike"),"Esskey":("Pegassi","Dirtbike"),
 "Carbon RS":("Nagasaki","Superbike"),"Double-T":("Dinka","Superbike"),"Lectro":("Principe","Superbike"),
 "Alvino":("Principe","Superbike"),"SFB 1000":("","Superbike"),"FCR":("Pegassi","Motorcycle"),
 "FCR 1000":("Pegassi","Motorcycle"),"Transgressor":("","Motorcycle"),
 "Boomazoom":("Maibatsu","Scooter"),"Caddy":("Maibatsu","Utility"),"Golfer":("","Utility"),
 "Maverick":("Buckingham","Helicopter"),"Volatus":("Buckingham","Helicopter"),
 "Supervolito":("Buckingham","Helicopter"),"Sea Sparrow":("","Helicopter"),
 "Shamal":("Buckingham","Plane"),"Nimbus":("Buckingham","Plane"),"Mammatus":("Lapwing","Plane"),
 "300-H":("Lapwing","Plane"),"Duster":("","Plane"),"Dibnah":("","Plane"),"Mallard":("Lapwing","Plane"),
 "Squalo":("Shitzu","Boat"),"CB69":("Calder","Boat"),"Tao":("Nagasaki","Boat"),"L20S":("","Boat"),"Torlan":("Calder","Boat"),"L35P":("Lure Predator","Boat"),
 "Airboat":("","Boat"),"Azure":("Seashark","Personal Watercraft"),
 "BMX":("Tuff","Bicycle"),"Cruiser":("Walter","Bicycle"),"Scorcher":("Del Perro","Bicycle"),"Erode":("Del Perro","Bicycle"),
}
# Types confirmed by a source page (GTABase fiche / wiki class column)
CONFIRMED = {"Dirt Rocket Zombie Bobber":"Chopper","Tactical Caddy":"Utility",
 "Dr Sheehan's Airboat":"Boat","Naughty Boy Airboat":"Boat","Cousin Carlo's Akane":"Coupe",
 "Westbound Azure":"Personal Watercraft","Immortal BMX":"Bicycle","Blood Moon Bandito":"Off-Road",
 "Cherry Popper Boxville":"Van","Bugstars Burrito":"Van","Enforcer Coquette":"Sport","Ghost Cruiser":"Bicycle",
 "Stolen Valor 300-H":"Plane","Smush! Ganado":"Muscle","Brimstone Golfer":"Utility","Speedy Boomazoom":"Scooter",
 "Shrimp and Save Shifter":"Van","Rainbow Ripple L20S":"Boat","Rudolph Tao":"Boat","Valiant Tempesta":"Super",
 "Fruit Outlet Walton":"Pickup","Midnight Sun Avarus":"Chopper","Ghosts Exposed Parkland":"Sedan",
 "Beach Candy Bobcat":"Pickup","Hung Carbon RS":"Superbike","Magma Cliffhanger":"Dirtbike","Class Act Comet":"Sport",
 "Nancy's Crawler":"SUV","Midsummer Erode":"Bicycle","Copperheads Gauntlet":"Muscle","Red Hot Hustler":"Coupe",
 "Gold Rope Infernus":"Super","Bloodless Jugular":"Sedan","MyWays Manchez":"Dirtbike","Caliente Picador":"Muscle",
 "Flower Powered Rancher":"Pickup","Busted Cheater Rebel":"Pickup","Grady's Slamvan":"Muscle",
 "Emancipator Stallion":"Muscle","Holdout Sungrazer":"Sedan","Martha's Vamos":"Muscle","Mountain Yosemite":"Muscle",
 "Tropic Dawn Youga":"Van","Circles of Hell Youga":"Van","Elven Queen Youga":"Van","Tsunami Zorrusso":"Super",
 "Andrew Node's Thrax":"Super","Third Eye Youga":"Van","Truther Burrito":"Van","Red Apple Orchard Rancher":"Pickup",
 "Finns Reclaimer":"Pickup","Sludge Wraith Injection":"Off-Road","Candyman Scorcher":"Bicycle"}
FULLNAME = {"Dirt Rocket Zombie Bobber":"Western","Tactical Caddy":"Maibatsu"}
# Traduction francaise des types (affichage et recherche ; le nom de fichier reste en anglais)
TYPE_FR = {"Super":"Super","Sport":"Sport","Sport Classic":"Sport classique","Muscle":"Muscle","Coupe":"Coupé",
 "Sedan":"Berline","Compact":"Compacte","SUV":"SUV","Off-Road":"Tout-terrain","Quad Bike":"Quad","Pickup":"Pick-up",
 "Van":"Van","Commercial":"Commercial","Utility":"Utilitaire","Chopper":"Chopper","Motorcycle":"Moto",
 "Dirtbike":"Moto tout-terrain","Superbike":"Moto sportive","Scooter":"Scooter","Bicycle":"Vélo",
 "Helicopter":"Hélicoptère","Plane":"Avion","Boat":"Bateau","Personal Watercraft":"Jet-ski","":""}
# Types confirmes par l'utilisateur en jeu
CONFIRMED.update({"Thirsty Grouse":"Sedan"})
import csv
rows=[]
for line in open("tools/raw.txt",encoding="utf-8"):
    name,set_=line.strip().split("|")
    base=None
    for k in sorted(BASE,key=len,reverse=True):
        if name==k or name.endswith(" "+k): base=k;break
    manu,typ = BASE.get(base,("","")) if base else ("","")
    # vélos, bateaux, jet-skis, avions, hélicos : la classe ne fait pas de doute
    sure = name in CONFIRMED or typ in ("Bicycle","Boat","Personal Watercraft","Plane","Helicopter")
    if name in CONFIRMED: typ = CONFIRMED[name]
    check=[]
    if not sure: check.append("type")
    if set_=="Ultimate Edition": check.append("set")
    if not manu: check.append("marque")
    rows.append([name,manu,set_,typ,TYPE_FR[typ],",".join(check)])
    if not base: print("NO BASE:",name)
with open("data/vehicules.csv","w",encoding="utf-8-sig",newline="") as f:
    w=csv.writer(f,delimiter=";",lineterminator="\r\n")
    w.writerow(["Nom","Marque","Set","Type","TypeFR","AVerifier"])
    w.writerows(rows)
print(len(rows),"rows;", sum(1 for r in rows if "type" not in r[5]),"types confirmes")
