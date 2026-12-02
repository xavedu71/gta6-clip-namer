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
T("vélo nom complet", new[]{"Tuff Immortal BMX"}, "Immortal BMX");
T("vélo nom seul", new[]{"Candyman Scorcher"}, "Candyman Scorcher");
T("vélo OCR abîmé", new[]{"Mldsummer Er0de"}, "Midsummer Erode");
T("vélo modèle seul (Tuff BMX)", new[]{"Tuff BMX"}, null);
T("vélo modèle seul (Cruiser)", new[]{"Walter Cruiser"}, null);
T("bateau", new[]{"Calder Ambergris Torlan"}, "Ambergris Torlan");
T("bateau L35P", new[]{"Cold Case L35P"}, "Cold Case L35P");
T("airboat", new[]{"Naughty Boy Airboat"}, "Naughty Boy Airboat");
T("jet-ski", new[]{"Seashark Westbound Azure"}, "Westbound Azure");
T("avion", new[]{"Lapwing Kyle's Mallard"}, "Kyle's Mallard");
T("avion 300-H", new[]{"Stolen Valor 300-H"}, "Stolen Valor 300-H");
T("hélico", new[]{"Bogskimmer Sea Sparrow"}, "Bogskimmer Sea Sparrow");
T("texte sans voiture", new[]{"Appuyez sur Triangle pour entrer","Vice City","Leonida Keys"}, null);
T("bruit HUD", new[]{"Hold L1 for vehicle controls","Speed 120 mph","$12,450"}, null);
foreach (var (txt, want) in new[]{("Tuff BMX", new[]{"Immortal BMX","Millionaire BMX"}), ("Erode", new[]{"Glacier Erode","Midsummer Erode"}), ("Walter Cruiser", new[]{"Ghost Cruiser"})})
{
  var vv = new ClipVote(); vv.Add(m.MatchFrame(new[]{txt}), m.WordScores(new[]{txt})); var rr = vv.Result();
  bool ok2 = rr.Vehicle != null && !rr.Sure && want.All(w => rr.Suggestions.Any(x => x.Name == w));
  if (!ok2) fails++;
  Console.WriteLine($"{(ok2?"OK  ":"FAIL")} modèle seul « {txt} » -> proposé à vérifier : {string.Join(", ", rr.Suggestions.Take(3).Select(x => x.Name))}");
}
var sw = System.Diagnostics.Stopwatch.StartNew();
var noise = new[]{"Press X to enter vehicle","Hold L1 for quick options","Vice City Beach","Leonida Keys","$12,450","Mission complete","Lucia","Jason","Some random long text appearing on screen here"};
for(int i=0;i<20;i++){ m.MatchFrame(noise); m.WordScores(noise);} 
Console.WriteLine($"Temps moyen par zone d'image (pire cas) : {sw.ElapsedMilliseconds/20.0} ms");
Console.WriteLine(fails==0?"TOUS LES TESTS OK":$"{fails} ECHEC(S)");
return fails == 0 ? 0 : 1;
