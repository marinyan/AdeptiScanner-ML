using AdeptiScanner_GI;
using Newtonsoft.Json.Linq;
using Tesseract;
using System.Drawing;

static void Check(bool value, string name)
{
    if (!value) throw new Exception("FAILED: " + name);
    Console.WriteLine("PASS " + name);
}

static Artifact MakeArtifact(int level, bool fourth, bool unactivated)
{
    var db = Database.rarityData[4];
    ArtifactMainStatData main = db.MainStats.First(x => x.StatKey == "hp" && x.Level == level);
    var keys = new[] { "critRate_", "critDMG_", "atk_", "def_" };
    int rolls = level == 0 ? 1 : 2;
    var subs = keys.Take(fourth ? 4 : 3).Select(key =>
        db.Substats.First(x => x.StatKey == key && !x.IsUnactivated && x.MinRolls == rolls && x.MaxRolls == rolls)).ToList();
    if (unactivated)
        subs.Add(db.Substats.First(x => x.StatKey == "def_" && x.IsUnactivated));
    return new Artifact
    {
        rarity = 5, piece = Database.Pieces.First(x => x.StatKey == "flower"),
        main = main, level = Database.ArtifactLevels.First(x => x.Key == level),
        set = db.Sets.First(x => x.Key == "GladiatorsFinale"), subs = subs,
        character = Database.Characters.First(x => x.Key == "Jean"), locked = true
    };
}

string scannerRoot = Path.GetFullPath(args.Length > 0 ? args[0] : "AdeptiScanner GI/ScannerFiles");
Database.appDir = scannerRoot;
LanguagePack.Activate(scannerRoot, "en");
Database.GenerateFilters();
Check(Database.Pieces.Count == 5 && Database.WeaponNames.Count == 232, "English dictionary regression");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "GladiatorsFinale" && x.Text == "Gladiator's Finale"), "English set name");
Check(Database.ArtifactNames.Count == 289 && Database.ArtifactNames.Any(x => x.SetKey == "GladiatorsFinale" && x.SlotKey == "flower" && x.Text == "Gladiator's Nostalgia"), "English artifact piece names");
Check(LanguagePack.Current.Normalize("ＨＰ＋１，２３４．５％") == LanguagePack.Current.Normalize("HP+1,234.5%"), "Unicode and full-width numeric normalization");
Check(LanguagePack.Current.Normalize("ｶﾀｶﾅ") == LanguagePack.Current.Normalize("カタカナ"), "Half-width katakana normalization");
Check(LanguagePack.Current.Normalize("HP1O.5%") == LanguagePack.Current.Normalize("HP10.5%"), "Numeric OCR confusion");
Check(LanguagePack.Current.Normalize("HP12.3%") != LanguagePack.Current.Normalize("HP123%"), "Decimal point is significant");
var ambiguous = new List<SimpleParsable> { new("ABC"), new("ABD") };
Database.FindClosestMatch("ABX", ambiguous, out SimpleParsable? guess, out _);
Check(!guess.HasValue, "Ambiguous OCR rejected");
Artifact enThree = MakeArtifact(0, false, false);
Check(!enThree.IsInvalid(), "Unenhanced three-substat artifact");
JObject enGood = enThree.toGOODArtifact();
Check(enGood.Value<bool>("lock") && enGood.Value<string>("location") == "Jean", "Lock and equipped state");
Artifact enFour = MakeArtifact(0, true, false);
Check(!enFour.IsInvalid(), "Unenhanced four-substat artifact");
Artifact enInactive = MakeArtifact(0, false, true);
Check(!enInactive.IsInvalid() && ((JArray)enInactive.toGOODArtifact()["unactivatedSubstats"]).Count == 1, "Unactivated substat retained");
Artifact enEnhanced = MakeArtifact(20, true, false);
Check(!enEnhanced.IsInvalid(), "Enhanced artifact roll validation");
Artifact invalid = MakeArtifact(0, false, false);
invalid.main = Database.rarityData[4].MainStats.First(x => x.StatKey == "atk" && x.Level == 0);
Check(invalid.IsInvalid(), "Illegal slot-main-stat rejected");
Check(Artifact.fromGOODArtifact(new JObject { ["rarity"] = 0 }) == null, "Invalid rarity rejected without exception");
LanguagePack.Activate(scannerRoot, "ja");
Database.GenerateFilters();
UiLocalization.Initialize(scannerRoot, "ja");
Check(UiLocalization.Current.Controls["btn_OCR"] == "読み取る", "Japanese scanner UI resource");
Check(UiLocalization.Available(scannerRoot).First(x => x.Id == "en").Controls.Keys.All(UiLocalization.Current.Controls.ContainsKey), "Japanese UI resource coverage");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "GladiatorsFinale" && x.Text == "剣闘士のフィナーレ"), "Japanese set dictionary");
Check(Database.ArtifactNames.Count == 289 && Database.ArtifactNames.Any(x => x.SetKey == "GladiatorsFinale" && x.SlotKey == "flower" && x.Text == "剣闘士の未練"), "Japanese artifact piece names");
Check(Database.WeaponNames.Any(x => x.Key == "AlleyHunter" && x.Text == "ダークアレイの狩人"), "Japanese weapon dictionary");
Check(Database.rarityData[4].MainStats.Any(x => x.StatKey == "critRate_" && x.Level == 20 && x.Text.Contains("%")), "Japanese decimal percentage");
Check(JToken.DeepEquals(enGood, MakeArtifact(0, false, false).toGOODArtifact()), "English and Japanese GOOD equivalence");
using (var engine = new TesseractEngine(Path.Combine(scannerRoot, "tessdata"), LanguagePack.Current.OcrModel))
{
    Check(engine != null, "Japanese OCR model loads");
    using var bitmap = new Bitmap(700, 90);
    using (var graphics = Graphics.FromImage(bitmap))
    {
        graphics.Clear(Color.White);
        using var font = new Font("Yu Gothic", 32, FontStyle.Regular, GraphicsUnit.Pixel);
        graphics.DrawString("剣闘士のフィナーレ", font, Brushes.Black, 12, 8);
    }
    using var page = engine.Process(bitmap, PageSegMode.SingleLine);
    string ocrText = page.GetText().Trim();
    Check(ocrText.Length > 0, "Japanese synthetic OCR returns text");
    Database.FindClosestMatch(ocrText, Database.rarityData[4].Sets, out ArtifactSetData? ocrSet, out int ocrDistance);
    Check(ocrSet.HasValue && ocrSet.Value.Key == "GladiatorsFinale" &&
        LanguagePack.Current.AcceptMatch(ocrText, ocrSet.Value.Text, ocrDistance, 5),
        "Japanese synthetic set OCR matches GOOD key");
}
string fixtureRoot = Path.Combine(Path.GetTempPath(), "adepti-lang-test-" + Guid.NewGuid().ToString("N"));
try
{
    Directory.CreateDirectory(Path.Combine(fixtureRoot, "languages"));
    Directory.CreateDirectory(Path.Combine(fixtureRoot, "tessdata"));
    File.Copy(Path.Combine(scannerRoot, "languages", "en.json"), Path.Combine(fixtureRoot, "languages", "en.json"));
    File.Copy(Path.Combine(scannerRoot, "languages", "ja.json"), Path.Combine(fixtureRoot, "languages", "ja.json"));
    File.Copy(Path.Combine(scannerRoot, "tessdata", "genshin.traineddata"), Path.Combine(fixtureRoot, "tessdata", "genshin.traineddata"));
    File.Copy(Path.Combine(scannerRoot, "tessdata", "jpn.traineddata"), Path.Combine(fixtureRoot, "tessdata", "jpn.traineddata"));
    File.WriteAllText(Path.Combine(fixtureRoot, "settings.json"), "{}");
    LanguagePack.Initialize(fixtureRoot);
    Check(LanguagePack.Current.Id == "en", "Old settings default to English");
    File.WriteAllText(Path.Combine(fixtureRoot, "settings.json"), "{\"GameLanguage\":\"ja\",\"UiLanguage\":\"en\"}");
    LanguagePack.Initialize(fixtureRoot);
    Check(LanguagePack.Current.Id == "ja" && LanguagePack.UiLanguageId == "en", "Game and scanner language settings are independent");
    JObject extra = JObject.Parse(File.ReadAllText(Path.Combine(fixtureRoot, "languages", "ja.json")));
    extra["id"] = "xx";
    File.WriteAllText(Path.Combine(fixtureRoot, "languages", "xx.json"), extra.ToString());
    LanguagePack.Activate(fixtureRoot, "xx");
    Check(LanguagePack.Current.Id == "xx", "New language pack loads without core changes");
}
finally
{
    if (fixtureRoot.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) && Directory.Exists(fixtureRoot))
        Directory.Delete(fixtureRoot, true);
}
Console.WriteLine("All language pack tests passed.");
