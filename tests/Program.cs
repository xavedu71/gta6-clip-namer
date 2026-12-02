using GtaClipNamer;
var dbPath = new[] { "data/vehicules.csv", "../data/vehicules.csv", "../../data/vehicules.csv" }.First(File.Exists);
var db = VehicleDb.Parse(File.ReadAllText(dbPath));
var m = new Matcher(db);
int fails = 0;
void T(string label, string[] lines, string? expect){
  var hits = m.MatchFrame(lines);
  var words = m.WordScores(lines);
  var v = new ClipVote(); v.Add(hits, words); var r = v.Result();
  string got = r.Vehicle == null ? "(rien)" : $"{r.Vehicle.Display} [{(r.Sure ? "sûr" : "à vérifier")}]";
  string sug = string.Join(", ", r.Suggestions.Take(3).Select(s => s.Name));
  bool ok = expect==null ? r.Vehicle==null || !r.Sure : r.Vehicle?.Name==expect;
  if(!ok) fails++;
  Console.WriteLine($"{(ok?"OK  ":"FAIL")} {label,-34} -> {got,-45} | sugg: {sug}");
}
Console.WriteLine($"Base: {db.Count} vehicules");
var g = db.First(x => x.Name == "Thirsty Grouse");
Console.WriteLine($"Nom fichier exemple : [Set {g.Set.ToUpperInvariant()}][{g.TypeEn.ToUpperInvariant()}] {g.Display}  | type FR: {g.TypeBoth}");
T("exact court", new[]{"Dirt Rocket Zombie Bobber"}, "Dirt Rocket Zombie Bobber");
T("en montant (FR) marque+nom", new[]{"Willard Thirsty Grouse","Berline","Vice City"}, "Thirsty Grouse");
T("emerus variante", new[]{"Royal Ruby Emerus"}, "Royal Ruby Emerus");
T("sur 2 lignes", new[]{"Purple Drank","Emerus"}, "Purple Drank Emerus");
T("OCR 0/O et l/I", new[]{"R0YAL RUBY EMERUS"}, "Royal Ruby Emerus");
T("OCR faute", new[]{"Tactica1 Cadfy"}, "Tactical Caddy");
T("mots séparés + bruit", new[]{"THIRSTY", "Mission en cours", "GROUSE"}, "Thirsty Grouse");
T("mots abîmés", new[]{"Thlrsty Gr0vse"}, "Thirsty Grouse");
T("mots collés", new[]{"WillardThirstyGrouse"}, "Thirsty Grouse");
T("& vs and", new[]{"Shrimp & Save Shifter"}, "Shrimp and Save Shifter");
T("apostrophe", new[]{"Andrew Nodes Thrax"}, "Andrew Node's Thrax");
T("nom seul du modèle", new[]{"Emerus"}, null);
T("texte sans voiture", new[]{"Appuyez sur Triangle pour entrer","Vice City","Leonida Keys"}, null);
T("bruit HUD", new[]{"Hold L1 for vehicle controls","Speed 120 mph","$12,450"}, null);
var sw = System.Diagnostics.Stopwatch.StartNew();
var noise = new[]{"Press X to enter vehicle","Hold L1 for quick options","Vice City Beach","Leonida Keys","$12,450","Mission complete","Lucia","Jason","Some random long text appearing on screen here"};
for(int i=0;i<20;i++){ m.MatchFrame(noise); m.WordScores(noise);} 
Console.WriteLine($"Temps moyen par zone d'image (pire cas) : {sw.ElapsedMilliseconds/20.0} ms");
Console.WriteLine(fails==0?"TOUS LES TESTS OK":$"{fails} ECHEC(S)");
return fails == 0 ? 0 : 1;
