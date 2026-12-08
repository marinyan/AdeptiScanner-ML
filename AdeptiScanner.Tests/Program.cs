using AdeptiScanner_GI;
using Newtonsoft.Json.Linq;
using Tesseract;
using System.Drawing;

if ((args.Length == 3 || args.Length == 4) && args[0] == "--classify")
{
    string goodFile = args[1];
    string sidecarFile = goodFile.EndsWith(".GOOD.json", StringComparison.OrdinalIgnoreCase)
        ? goodFile[..^".GOOD.json".Length] + ".unsupported-locations.json" : "";
    JObject goodInput = JObject.Parse(File.ReadAllText(goodFile));
    JObject sidecarInput = File.Exists(sidecarFile)
        ? JObject.Parse(File.ReadAllText(sidecarFile)) : null;
    JObject rulesInput = JObject.Parse(File.ReadAllText(args[2]));
    JObject result = ArtifactClassification.Classify(goodInput, sidecarInput!, rulesInput);
    if (args.Length == 4)
    {
        string outputPrefix = Path.GetFullPath(args[3]);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPrefix)!);
        result["inputGoodFile"] = Path.GetFileName(goodFile);
        result["inputSidecarFile"] = sidecarInput == null ? null : Path.GetFileName(sidecarFile);
        result["rulesFile"] = Path.GetFileName(args[2]);
        File.WriteAllText(outputPrefix + ".classification.json", result.ToString());
        File.WriteAllText(outputPrefix + ".classification.csv",
            ArtifactClassification.ToCsv(result), new System.Text.UTF8Encoding(true));
    }
    Console.WriteLine($"GOOD={result.Value<int>("goodArtifactCount")}, " +
        $"sidecar={result.Value<int>("unsupportedLocationCount")}, " +
        $"categories={result["categoryCounts"]}");
    return;
}

static void Check(bool value, string name)
{
    if (!value) throw new Exception("FAILED: " + name);
    Console.WriteLine("PASS " + name);
}

static void ApplySavedCustomCharacterNames(string scannerRoot)
{
    string replaySettings = Path.Combine(scannerRoot, "settings.json");
    if (!File.Exists(replaySettings)) return;
    JObject settings = JObject.Parse(File.ReadAllText(replaySettings));
    foreach (var (setting, goodKey) in new[] { ("TravelerName", "Traveler"), ("WandererName", "Wanderer") })
    {
        string? customName = settings.Value<string>(setting);
        if (!string.IsNullOrWhiteSpace(customName))
            Database.SetCharacterName(customName, goodKey);
    }
    Database.SetOptionalCharacterName(settings.Value<string>("DollFemaleName"), "Manekina");
    Database.SetOptionalCharacterName(settings.Value<string>("DollMaleName"), "Manekin");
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
var classificationRules = JObject.Parse(File.ReadAllText(Path.Combine(scannerRoot, "classification-rules.json")));
JObject TestArtifact(int level, bool locked = false) => new()
{
    ["setKey"] = "GladiatorsFinale", ["rarity"] = 5, ["level"] = level,
    ["slotKey"] = "flower", ["mainStatKey"] = "hp",
    ["substats"] = new JArray(
        new JObject { ["key"] = "critRate_", ["value"] = 10.0 },
        new JObject { ["key"] = "critDMG_", ["value"] = 20.0 },
        new JObject { ["key"] = "atk_", ["value"] = 6.0 }),
    ["unactivatedSubstats"] = new JArray(), ["location"] = "",
    ["lock"] = locked, ["astralMark"] = false, ["elixirCrafted"] = false
};
var classificationGood = new JObject
{
    ["format"] = "GOOD", ["version"] = 3,
    ["artifacts"] = new JArray(TestArtifact(20), TestArtifact(0), TestArtifact(20, true))
};
var classificationSidecar = new JObject
{
    ["artifacts"] = new JArray(new JObject
    {
        ["ownerKey"] = "Manekina", ["artifact"] = TestArtifact(20)
    })
};
string goodBeforeClassification = classificationGood.ToString();
var classification = ArtifactClassification.Classify(classificationGood, classificationSidecar, classificationRules);
Check(classification.Value<int>("goodArtifactCount") == 3 &&
    classification.Value<int>("unsupportedLocationCount") == 1 &&
    ((JArray)classification["items"]!).Count == 4,
    "Classification includes GOOD and Doll sidecar without merging GOOD");
Check(classificationGood.ToString() == goodBeforeClassification,
    "Classification never mutates GOOD input");
Check(classification["items"]![0]!["category"]!.Value<string>() == "excellent" &&
    classification["items"]![1]!["category"]!.Value<string>() == "hold" &&
    classification["items"]![0]!["scores"]!["attack"]!.Value<double>() == 46,
    "Article-based high-score candidate and unenhanced hold");
var discardRules = JObject.Parse("""
{"schemaVersion":1,"rules":[{"id":"discard","category":"discardCandidate","priority":5,"reason":"test only","when":{}}]}
""");
var discarded = ArtifactClassification.Classify(classificationGood, classificationSidecar, discardRules);
Check(discarded["categoryCounts"]!["discardCandidate"]!.Value<int>() == 2 &&
    discarded["categoryCounts"]!["review"]!.Value<int>() == 2,
    "Equipped and locked artifacts cannot become discard candidates");
var conflictRules = JObject.Parse("""
{"schemaVersion":1,"rules":[{"id":"one","category":"excellent","reason":"a","when":{}},{"id":"two","category":"hold","reason":"b","when":{}}]}
""");
Check(ArtifactClassification.Classify(classificationGood, null!, conflictRules)["categoryCounts"]!["review"]!.Value<int>() == 3,
    "Conflicting equal-priority rules require review");
Check(ArtifactClassification.ToCsv(classification).Split('\n').Length == 6,
    "CSV contains one header and one row per artifact");
var characterRules = JObject.Parse("""
{"schemaVersion":1,"rules":[{"id":"for-Fischl","category":"character","reason":"test only","targetCharacters":["Fischl"],"when":{"setKeys":["GladiatorsFinale"],"scoreProfile":"attack","scoreMin":40}}]}
""");
var characterReport = ArtifactClassification.Classify(classificationGood, null!, characterRules);
Check(characterReport["items"]![0]!["category"]!.Value<string>() == "character" &&
    characterReport["items"]![0]!["targetCharacters"]![0]!.Value<string>() == "Fischl",
    "Character-specific rule and score profile are configurable");
bool invalidProfileRejected = false;
try
{
    ArtifactClassification.Classify(classificationGood, null!, JObject.Parse("""
    {"schemaVersion":1,"rules":[{"id":"bad","category":"excellent","reason":"bad","when":{"scoreProfile":"mystery","scoreMin":20}}]}
    """));
}
catch (ArgumentException) { invalidProfileRejected = true; }
Check(invalidProfileRejected, "Unknown score profile is rejected");
Check(Database.Pieces.Count == 5 && Database.WeaponNames.Count == 253, "English dictionary regression");
Check(Database.WeaponNames.Any(x => x.Key == "ExaiphanesBlade" && x.Text == "Exaiphanes Blade") &&
    Database.WeaponLevels.Any(x => x.Key.Key == "ExaiphanesBlade" &&
        x.Value.Any(level => level.Level == 90 && level.BaseAtk == "608")),
    "Current weapon data and legal level");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "GladiatorsFinale" && x.Text == "Gladiator's Finale"), "English set name");
Check(Database.Characters.Count == 123 &&
    Database.Characters.Any(x => x.Key == "Vodyanitsa" && x.Text == "Equipped: Vodyanitsa"),
    "Current English equipped-character data");
Check(Database.ArtifactNames.Count == 299 && Database.ArtifactNames.Any(x => x.SetKey == "GladiatorsFinale" && x.SlotKey == "flower" && x.Text == "Gladiator's Nostalgia"), "English artifact piece names");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "HeartOfTheFurnace" && x.Text == "Heart of the Furnace"), "Current English set name");
Check(LanguagePack.Current.Normalize("ＨＰ＋１，２３４．５％") == LanguagePack.Current.Normalize("HP+1,234.5%"), "Unicode and full-width numeric normalization");
Check(LanguagePack.Current.Normalize("ｶﾀｶﾅ") == LanguagePack.Current.Normalize("カタカナ"), "Half-width katakana normalization");
Check(LanguagePack.Current.Normalize("金珀・試作") == LanguagePack.Current.Normalize("金珀·試作"),
    "Japanese weapon middle-dot normalization");
Check(LanguagePack.Current.Normalize("HP1O.5%") == LanguagePack.Current.Normalize("HP10.5%"), "Numeric OCR confusion");
Check(LanguagePack.Current.Normalize("HP12.3%") != LanguagePack.Current.Normalize("HP123%"), "Decimal point is significant");
ArtifactMainStatData englishHpGoblet = Database.rarityData[4].MainStats.First(x =>
    x.StatKey == "hp_" && x.Level == 20);
Check(ImageProcessing.HasMainStatLabelEvidence("HP46.6%", englishHpGoblet) &&
    !ImageProcessing.HasMainStatLabelEvidence("46.6%", englishHpGoblet),
    "English main stat requires its label");
var ambiguous = new List<SimpleParsable> { new("ABC"), new("ABD") };
Database.FindClosestMatch("ABX", ambiguous, out SimpleParsable? guess, out _);
Check(!guess.HasValue, "Ambiguous OCR rejected");
var scanProgress = new ArtifactScanProgress();
Check(scanProgress.RecordPage(new[] { "A", "A", "B", "C" }) == 0 &&
    scanProgress.CapturedCount == 4, "Identical artifacts within one page remain distinct");
Check(scanProgress.RecordPage(new[] { "B", "C", "D", "E" }) == 2 &&
    scanProgress.CapturedCount == 6, "Artifact overlap continues without repeated items");
Check(scanProgress.RecordPage(new[] { "D", "E" }) == 2 && !scanProgress.ShouldStop &&
    scanProgress.RecordPage(new[] { "D", "E" }) == 2 && scanProgress.ShouldStop &&
    scanProgress.CapturedCount == 6, "Repeated final artifact page stops without extra items");
var partialGrid = ImageProcessing.equalizeGrid(new List<Point>
{
    new(10, 10), new(20, 10), new(30, 10), new(40, 10),
    new(10, 20), new(30, 20), new(40, 20),
    new(10, 30), new(20, 30)
}, 5, 5);
Check(partialGrid.Count == 10 && partialGrid.Contains(new Point(20, 20)) &&
    !partialGrid.Contains(new Point(30, 30)) && !partialGrid.Contains(new Point(40, 30)),
    "Grid fills internal gaps but does not click empty final-row cells");
using (var fingerprintImage = new Bitmap(360, 640))
{
    using (Graphics graphics = Graphics.FromImage(fingerprintImage))
    {
        graphics.Clear(Color.FromArgb(235, 226, 210));
        graphics.FillRectangle(Brushes.White, 20, 24, 110, 12);
        graphics.FillRectangle(Brushes.DarkSlateBlue, 20, 275, 110, 12);
        graphics.FillRectangle(Brushes.DarkSlateBlue, 20, 605, 110, 12);
    }
    string original = ArtifactScanProgress.Fingerprint(fingerprintImage);
    using (Graphics graphics = Graphics.FromImage(fingerprintImage))
        graphics.FillRectangle(Brushes.Gold, 280, 70, 50, 100);
    Check(ArtifactScanProgress.Fingerprint(fingerprintImage) == original,
        "Animated artwork does not alter artifact fingerprint");
    using (Graphics graphics = Graphics.FromImage(fingerprintImage))
        graphics.FillRectangle(Brushes.White, 20, 605, 110, 12);
    Check(ArtifactScanProgress.Fingerprint(fingerprintImage) == original,
        "Delayed owner footer does not duplicate an artifact position");
    using (Graphics graphics = Graphics.FromImage(fingerprintImage))
        graphics.FillRectangle(Brushes.DarkSlateBlue, 20, 305, 110, 12);
    Check(ArtifactScanProgress.Fingerprint(fingerprintImage) != original,
        "Different substats alter artifact fingerprint");
}
var weaponProgress = new WeaponScanProgress();
Check(weaponProgress.RecordPage(new[] { "A", "B", "B", "C" }) == 0 && weaponProgress.CapturedCount == 4,
    "Identical weapons within one page remain distinct");
Check(weaponProgress.RecordPage(new[] { "B", "C", "D", "E" }) == 2 && weaponProgress.CapturedCount == 6,
    "Weapon page overlap does not duplicate captured items");
Check(weaponProgress.RecordPage(new[] { "D", "E" }) == 2 && !weaponProgress.ShouldStop &&
    weaponProgress.RecordPage(new[] { "D", "E" }) == 2 && weaponProgress.ShouldStop,
    "Weapon traversal stops after two unchanged pages");
Artifact enThree = MakeArtifact(0, false, false);
Check(!enThree.IsInvalid(), "Unenhanced three-substat artifact");
JObject enGood = enThree.toGOODArtifact();
Weapon englishWeapon = new Weapon
{
    name = Database.WeaponNames.First(x => x.Key == "ExaiphanesBlade"),
    level = Database.WeaponLevels.First(x => x.Key.Key == "ExaiphanesBlade").Value.First(x => x.Level == 90),
    refinement = 3, character = Database.Characters.First(x => x.Key == "Jean"), locked = true
};
Check(!englishWeapon.IsInvalid(), "Current weapon legal values");
JObject enWeaponGood = englishWeapon.toGOODWeapon();
englishWeapon.refinement = 6;
Check(englishWeapon.IsInvalid(), "Impossible weapon refinement rejected");
englishWeapon.refinement = 3;
enThree.unresolvedSubstat = true;
Check(enThree.IsInvalid(), "Unreadable fourth substat is rejected");
enThree.unresolvedSubstat = false;
enThree.unresolvedCharacter = true;
Check(enThree.IsInvalid(), "Visible equipped footer without character is rejected");
enThree.unresolvedCharacter = false;
Check(enGood.Value<bool>("lock") && enGood.Value<string>("location") == "Jean", "Lock and equipped state");
Artifact unequipped = MakeArtifact(0, false, false);
unequipped.character = null;
unequipped.locked = false;
Artifact incompleteOriginal = MakeArtifact(0, false, false);
incompleteOriginal.character = null;
incompleteOriginal.locked = false;
incompleteOriginal.set = null;
Check(ImageProcessing.CanAcceptRedactedArtifact(incompleteOriginal, unequipped, Rectangle.Empty),
    "Footer-redacted retry may recover a consistent unequipped item");
Check(!ImageProcessing.CanAcceptRedactedArtifact(incompleteOriginal, unequipped,
    new Rectangle(0, 580, 373, 47)), "Footer-redacted retry rejects a visible equipment area");
incompleteOriginal.locked = true;
Check(!ImageProcessing.CanAcceptRedactedArtifact(incompleteOriginal, unequipped, Rectangle.Empty),
    "Footer-redacted retry rejects a changed lock state");
Artifact enFour = MakeArtifact(0, true, false);
Check(!enFour.IsInvalid(), "Unenhanced four-substat artifact");
Artifact enInactive = MakeArtifact(0, false, true);
Check(!enInactive.IsInvalid() && ((JArray)enInactive.toGOODArtifact()["unactivatedSubstats"]).Count == 1, "Unactivated substat retained");
foreach (int lowLevel in new[] { 2, 3 })
{
    Artifact partlyEnhanced = MakeArtifact(0, false, true);
    partlyEnhanced.main = Database.rarityData[4].MainStats.First(x => x.StatKey == "hp" && x.Level == lowLevel);
    partlyEnhanced.level = Database.ArtifactLevels.First(x => x.Key == lowLevel);
    Check(!partlyEnhanced.IsInvalid(), "Unactivated substat below +4: " + lowLevel);
}
Artifact activatedLevel = MakeArtifact(0, false, true);
activatedLevel.main = Database.rarityData[4].MainStats.First(x => x.StatKey == "hp" && x.Level == 4);
activatedLevel.level = Database.ArtifactLevels.First(x => x.Key == 4);
Check(activatedLevel.IsInvalid(), "Unactivated substat at +4 is rejected");
Artifact enEnhanced = MakeArtifact(20, true, false);
Check(!enEnhanced.IsInvalid(), "Enhanced artifact roll validation");
Artifact impossibleGoblet = MakeArtifact(20, true, false);
impossibleGoblet.piece = Database.Pieces.First(x => x.StatKey == "goblet");
impossibleGoblet.main = Database.rarityData[4].MainStats.First(x => x.StatKey == "hp_" && x.Level == 20);
impossibleGoblet.subs[3] = Database.rarityData[4].Substats.First(x =>
    x.StatKey == "hp_" && !x.IsUnactivated && x.MinRolls == 2 && x.MaxRolls == 2);
Check(impossibleGoblet.IsInvalid(), "Main stat cannot also be an active substat");
Artifact impossibleUnactivated = MakeArtifact(0, false, true);
impossibleUnactivated.piece = Database.Pieces.First(x => x.StatKey == "sands");
impossibleUnactivated.main = Database.rarityData[4].MainStats.First(x => x.StatKey == "hp_" && x.Level == 0);
impossibleUnactivated.subs[^1] = Database.rarityData[4].Substats.First(x =>
    x.StatKey == "hp_" && x.IsUnactivated);
Check(impossibleUnactivated.IsInvalid(), "Main stat cannot also be an unactivated substat");
Artifact enCurrent = MakeArtifact(20, true, false);
enCurrent.set = Database.rarityData[4].Sets.First(x => x.Key == "HeartOfTheFurnace");
enCurrent.character = Database.Characters.First(x => x.Key == "Odette");
JObject enCurrentGood = enCurrent.toGOODArtifact();
Artifact invalid = MakeArtifact(0, false, false);
invalid.main = Database.rarityData[4].MainStats.First(x => x.StatKey == "atk" && x.Level == 0);
Check(invalid.IsInvalid(), "Illegal slot-main-stat rejected");
Check(Artifact.fromGOODArtifact(new JObject { ["rarity"] = 0 }) == null, "Invalid rarity rejected without exception");
using (var sampleFooter = new Bitmap(20, 100))
{
    using (var graphics = Graphics.FromImage(sampleFooter)) graphics.Clear(Color.White);
    using var redacted = ImageProcessing.RedactArtifactFooter(sampleFooter);
    Check(redacted.GetPixel(10, 89).ToArgb() == Color.White.ToArgb() &&
        redacted.GetPixel(10, 90).ToArgb() == Color.Black.ToArgb() &&
        sampleFooter.GetPixel(10, 95).ToArgb() == Color.White.ToArgb(),
        "Saved failure crop hides only the footer");
}
using (var equippedPanel = new Bitmap(100, 100))
{
    using (var graphics = Graphics.FromImage(equippedPanel))
    {
        graphics.Clear(Color.Red);
        graphics.FillRectangle(Brushes.Blue, 65, 90, 35, 10);
    }
    using var ownerStrip = ImageProcessing.GetArtifactOwnerDiagnosticCrop(equippedPanel,
        new Rectangle(0, 90, 100, 10));
    Check(ownerStrip != null && ownerStrip.Width == 55 && ownerStrip.Height == 10
        && ownerStrip.GetPixel(0, 0).ToArgb() == Color.Red.ToArgb()
        && ownerStrip.GetPixel(54, 9).ToArgb() == Color.Red.ToArgb()
        && ImageProcessing.GetArtifactOwnerDiagnosticCrop(equippedPanel, Rectangle.Empty) == null,
        "Owner diagnostic strip excludes the bottom-right UID region");
}
LanguagePack.Activate(scannerRoot, "ja");
Database.GenerateFilters();
UiLocalization.Initialize(scannerRoot, "ja");
Check(UiLocalization.Current.Controls["btn_OCR"] == "読み取る", "Japanese scanner UI resource");
Check(UiLocalization.Current.Controls["label_full"] == "詳細ログ", "Japanese detailed-log label");
Check(UiLocalization.Available(scannerRoot).First(x => x.Id == "en").Controls.Keys.All(UiLocalization.Current.Controls.ContainsKey), "Japanese UI resource coverage");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "GladiatorsFinale" && x.Text == "剣闘士のフィナーレ"), "Japanese set dictionary");
Check(Database.ArtifactNames.Count == 299 && Database.ArtifactNames.Any(x => x.SetKey == "GladiatorsFinale" && x.SlotKey == "flower" && x.Text == "剣闘士の未練"), "Japanese artifact piece names");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "HeartOfTheFurnace" && x.Text == "炉炎溶錬の心"), "Current Japanese set name");
Database.FindClosestMatch("岩元素ダメージ46.6%", Database.rarityData[4].MainStats,
    out ArtifactMainStatData? geoGoblet, out int geoDistance);
Check(geoGoblet.HasValue && geoGoblet.Value.StatKey == "geo_dmg_" &&
    geoGoblet.Value.Level == 20 && geoDistance == 0,
    "Japanese Geo damage main stat is in the dictionary");
ArtifactMainStatData hpGoblet = Database.rarityData[4].MainStats.First(x =>
    x.StatKey == "hp_" && x.Level == 20);
Check(!ImageProcessing.HasMainStatLabelEvidence("46.6%", hpGoblet) &&
    !ImageProcessing.HasMainStatLabelEvidence("大元まダメージ46.6%", hpGoblet) &&
    ImageProcessing.HasMainStatLabelEvidence("ＨＰ４６．６％", hpGoblet) &&
    ImageProcessing.HasMainStatLabelEvidence("岩元素ダメージ46.6%", geoGoblet.Value),
    "Numeric-only or unrelated main-stat label cannot become HP");
foreach (var (raw, key) in new (string Raw, string Key)[]
{
    ("店年奇直の断点>", "FragmentOfHarmonicWhimsy"),
    ("生年大電の断点:", "FragmentOfHarmonicWhimsy"),
    ("氷財を利う紀士:", "BlizzardStrayer"),
    ("灰域の部に立つ甘胡の絵肖:", "ScrollOfTheHeroOfCinderCity"),
    ("千五宇回:", "TenacityOfTheMillelith"),
    ("千石宇回:", "TenacityOfTheMillelith"),
    ("千岩定回:", "TenacityOfTheMillelith"),
    ("絶縁の上放印:", "EmblemOfSeveredFate"),
    ("花海日縮の光:", "VourukashasGlow"),
    ("※林の記悦:", "DeepwoodMemories"),
    ("多癌の交で只かれる夜。:", "NighttimeWhispersInTheEchoingWoods"),
    ("明の中と月の誤:", "AubadeOfMorningstarAndMoon"),
    ("旧金の劇時:", "GoldenTroupe"),
    ("家財の絶花:", "FlowerOfParadiseLost"),
    ("重館肛醒形角記:", "HuskOfOpulentDreams"),
    ("重館腕醒形骨記:", "HuskOfOpulentDreams"),
    ("灰域の部に立つ甘在の絵当:", "ScrollOfTheHeroOfCinderCity"),
    ("多癌の森で内かれる夜。:", "NighttimeWhispersInTheEchoingWoods")
})
{
    string match = Database.FindClosestMatch(raw, Database.rarityData[4].Sets,
        out ArtifactSetData? candidate, out int distance);
    Check(candidate.HasValue && candidate.Value.Key == key &&
        LanguagePack.Current.AcceptMatch(raw, match, distance, 5),
        "Japanese observed set OCR: " + key + "/" + raw);
}
Check(Database.ArtifactNames.Any(x => x.SetKey == "HeartOfTheFurnace" && x.SlotKey == "flower" && x.Text == "鋳造者の推察"), "Current Japanese artifact name");
Check(Database.Characters.Any(x => x.Key == "Odette" && x.Text == "オデット 装備済"), "Japanese equipped-character suffix");
Check(Database.Characters.Any(x => x.Key == "Sandrone" && x.Text == "サンドローネ 装備済"), "Current Japanese equipped character");
Check(Database.Characters.Count == 123 &&
    Database.Characters.Any(x => x.Key == "Vodyanitsa" && x.Text == "ヴォジャニーツァ 装備済") &&
    Database.Characters.Any(x => x.Key == "Gaming" && x.Text == "嘉明 装備済"),
    "Japanese equipped-character data for replay");
Check(LanguagePack.Current.Normalize("・会ダメージ+14.8%%") ==
    LanguagePack.Current.Normalize("会心ダメージ+14.8%"), "Japanese OCR label and percent correction");
Check(LanguagePack.Current.Normalize("・了基御力+32") ==
    LanguagePack.Current.Normalize("防御力+32"), "Japanese defense OCR correction");
Check(LanguagePack.Current.Normalize("理の守") == LanguagePack.Current.Normalize("理の冠"),
    "Japanese artifact slot OCR correction");
Database.FindClosestMatch("宝の杯", Database.Pieces, out PieceData? correctedGoblet, out int gobletDistance);
Check(correctedGoblet.HasValue && correctedGoblet.Value.StatKey == "goblet" && gobletDistance == 0,
    "Japanese goblet OCR correction");
Database.FindClosestMatch("企の杯", Database.Pieces, out PieceData? observedGoblet, out int observedGobletDistance);
Check(observedGoblet.HasValue && observedGoblet.Value.StatKey == "goblet" && observedGobletDistance == 0,
    "Observed Japanese goblet OCR correction");
Database.FindClosestMatch("震元ダメージ7.0%", Database.rarityData[4].MainStats,
    out ArtifactMainStatData? correctedCryo, out int cryoDistance);
Check(correctedCryo.HasValue && correctedCryo.Value.StatKey == "cryo_dmg_" &&
    correctedCryo.Value.Level == 0 && cryoDistance == 0,
    "Japanese elemental main-stat OCR correction");
Database.FindClosestMatch("・会ダメージ+14.8%%", Database.rarityData[4].Substats,
    out ArtifactSubStatData? correctedCrit, out int correctedCritDistance);
Check(correctedCrit.HasValue && correctedCrit.Value.StatKey == "critDMG_" &&
    correctedCrit.Value.StatValue == 14.8 && correctedCritDistance == 0,
    "Corrected Japanese OCR resolves a legal substat");
Database.FindClosestMatch("会心率+3.19%", Database.rarityData[4].Substats,
    out ArtifactSubStatData? ambiguousCrit, out _);
Check(!ambiguousCrit.HasValue, "Ambiguous Japanese percentage is rejected");
Check(LanguagePack.Current.Normalize("アクティナブ化待ち") == LanguagePack.Current.Normalize("未開放"),
    "Split Japanese unactivated suffix OCR correction");
Database.FindClosestMatch("・会心率*+2.79%%(アクティブ化待ち)", Database.rarityData[4].Substats,
    out ArtifactSubStatData? inactiveCrit, out int inactiveCritDistance);
Check(inactiveCrit.HasValue && inactiveCrit.Value.StatKey == "critRate_" &&
    inactiveCrit.Value.StatValue == 2.7 && inactiveCrit.Value.IsUnactivated &&
    LanguagePack.Current.AcceptMatch("・会心率*+2.79%%(アクティブ化待ち)",
        inactiveCrit.Value.Text, inactiveCritDistance, 6),
    "Japanese unactivated substat OCR label and value");
Check(Database.WeaponNames.Any(x => x.Key == "AlleyHunter" && x.Text == "ダークアレイの狩人"), "Japanese weapon dictionary");
Check(Database.WeaponNames.Any(x => x.Key == "ExaiphanesBlade" && x.Text == "星鋒の剣"),
    "Current Japanese weapon dictionary");
Database.SetCharacterName("ScannerHero", "Traveler");
Check(Database.Characters.Any(x => x.Key == "Traveler" && x.Text == "ScannerHero 装備済"),
    "Custom Traveler name maps to GOOD location");
Database.SetCharacterName("旅人", "Traveler");
Check(LanguagePack.Current.WeaponAliases.Count == 20 &&
    LanguagePack.Current.WeaponAliases.Values.All(key => Database.WeaponNames.Any(x => x.Key == key)) &&
    LanguagePack.Current.WeaponAlias("下中滅能") == "DragonsBane" &&
    LanguagePack.Current.WeaponAlias("雨坊") == "Rainslasher" &&
    LanguagePack.Current.WeaponAlias("天空の要") == "SkywardHarp",
    "Observed Japanese weapon OCR aliases resolve to current GOOD keys");
Check(Database.rarityData[4].MainStats.Any(x => x.StatKey == "critRate_" && x.Level == 20 && x.Text.Contains("%")), "Japanese decimal percentage");
Check(JToken.DeepEquals(enGood, MakeArtifact(0, false, false).toGOODArtifact()), "English and Japanese GOOD equivalence");
Weapon japaneseWeapon = new Weapon
{
    name = Database.WeaponNames.First(x => x.Key == "ExaiphanesBlade"),
    level = Database.WeaponLevels.First(x => x.Key.Key == "ExaiphanesBlade").Value.First(x => x.Level == 90),
    refinement = 3, character = Database.Characters.First(x => x.Key == "Jean"), locked = true
};
Check(JToken.DeepEquals(enWeaponGood, japaneseWeapon.toGOODWeapon()),
    "English and Japanese weapon GOOD equivalence");
Database.SetOptionalCharacterName("瑠珈", "Manekina");
Check(Database.Characters.Any(x => x.Key == "Manekina" && x.Text == "瑠珈 装備済")
    && !Database.IsGoodCharacterKey("Manekina"), "Custom female Doll name is recognized without claiming GOOD support");
Database.FindClosestMatch("瑠珈装備済", Database.Characters,
    out CharacterNameData? dollOwner, out int dollDistance);
Check(dollOwner?.Key == "Manekina" && dollDistance == 0, "Female Doll equipped footer dictionary match");
Artifact dollArtifact = MakeArtifact(20, true, false);
dollArtifact.character = dollOwner;
Check(dollArtifact.IsInvalid() && !dollArtifact.IsInvalid(true),
    "Doll equipped artifact cannot enter standard GOOD");
bool unsupportedGoodThrows = false;
try { dollArtifact.toGOODArtifact(); }
catch (InvalidOperationException) { unsupportedGoodThrows = true; }
Check(unsupportedGoodThrows, "Doll location cannot be serialized as GOOD");
japaneseWeapon.character = dollOwner;
Check(japaneseWeapon.IsInvalid() && !japaneseWeapon.IsInvalid(true),
    "Doll equipped weapon cannot enter standard GOOD");
JObject dollReport = UnsupportedLocationReport.Create(new[] { dollArtifact }, new[] { japaneseWeapon });
Check(dollReport["format"] == null && dollReport["artifacts"]?.Count() == 1
    && dollReport["weapons"]?.Count() == 1
    && dollReport["artifacts"]?[0]?["ownerDisplayText"]?.Value<string>() == "瑠珈 装備済"
    && dollReport["artifacts"]?[0]?["artifact"]?["location"] == null,
    "Unsupported owner report preserves name and item fields outside GOOD");
Database.SetOptionalCharacterName("", "Manekin");
Check(!Database.Characters.Any(x => x.Key == "Manekin"), "Unreleased male Doll stays unconfigured");
Database.SetOptionalCharacterName("", "Manekina");
Check(!Database.Characters.Any(x => x.Key == "Manekina"), "Empty Doll name removes optional match");
Artifact jaCurrent = MakeArtifact(20, true, false);
jaCurrent.set = Database.rarityData[4].Sets.First(x => x.Key == "HeartOfTheFurnace");
jaCurrent.character = Database.Characters.First(x => x.Key == "Odette");
Check(JToken.DeepEquals(enCurrentGood, jaCurrent.toGOODArtifact()), "Current English and Japanese GOOD equivalence");
using (var blank = new Bitmap(800, 600))
{
    using (var graphics = Graphics.FromImage(blank)) graphics.Clear(Color.FromArgb(30, 35, 50));
    Check(!ImageProcessing.HasArtifactCraftedBanner(blank), "Ordinary panel has no crafted banner");
    Check(!ImageProcessing.HasArtifactStatusColor(blank), "Blank panel has no status color");
    Check(ImageProcessing.findArtifactArea(blank, new Rectangle(0, 0, 800, 600)) == Rectangle.Empty,
        "Missing artifact panel returns empty without an exception");
    Check(ImageProcessing.findGameArea(blank) == null, "Non-game fullscreen image is rejected");
    using var emptyArtifact = ImageProcessing.getArtifactImg(blank, new Rectangle(550, 80, 180, 450),
        out _, false, out _, out _, out _, out _, out _, out _, out _, out _, out _);
    Check(emptyArtifact.Width == 1, "Blank artifact text does not cause a crop exception");
}
using (var crafted = new Bitmap(400, 800))
{
    using var graphics = Graphics.FromImage(crafted);
    graphics.Clear(Color.FromArgb(237, 229, 212));
    using var banner = new SolidBrush(Color.FromArgb(220, 190, 255));
    graphics.FillRectangle(banner, 0, 270, crafted.Width, 20);
    Check(ImageProcessing.HasArtifactCraftedBanner(crafted),
        "Crafted banner is recognized without OCR");
}
using (var status = new Bitmap(400, 800))
{
    using var graphics = Graphics.FromImage(status);
    graphics.Clear(Color.FromArgb(237, 229, 212));
    Check(!ImageProcessing.HasArtifactStatusColor(status), "Unmarked panel needs no status recheck");
    using var lockColor = new SolidBrush(Color.FromArgb(220, 160, 100));
    graphics.FillRectangle(lockColor, 305, 270, 8, 8);
    Check(ImageProcessing.HasArtifactStatusColor(status), "Lock color triggers status recheck");
    graphics.Clear(Color.FromArgb(237, 229, 212));
    using var markColor = new SolidBrush(Color.FromArgb(220, 180, 100));
    graphics.FillRectangle(markColor, 365, 270, 8, 8);
    Check(ImageProcessing.HasArtifactStatusColor(status), "Astral mark color triggers status recheck");
}
using (var fullscreen = new Bitmap(800, 600))
{
    fullscreen.SetResolution(144, 144);
    using (var graphics = Graphics.FromImage(fullscreen))
    {
        graphics.Clear(Color.FromArgb(30, 35, 50));
        using var header = new SolidBrush(Color.FromArgb(188, 105, 50));
        using var footer = new SolidBrush(Color.FromArgb(255, 230, 190));
        graphics.FillRectangle(header, 550, 80, 180, 50);
        graphics.FillRectangle(footer, 550, 510, 180, 20);
    }
    Check(ImageProcessing.findGameArea(fullscreen) == new Rectangle(0, 0, 800, 600),
        "Borderless game area uses artifact panel anchor");
    Check(ImageProcessing.findArtifactArea(fullscreen, new Rectangle(0, 0, 800, 600)) ==
        new Rectangle(550, 80, 180, 450), "High-DPI artifact panel detection");
}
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
if (args.Length == 3 && args[2] == "lock-positive-probe" && File.Exists(args[1]))
{
    using var original = new Bitmap(args[1]);
    Check(ImageProcessing.HasArtifactCraftedBanner(original), "Transmuter banner is detected");
    Check(ImageProcessing.HasArtifactStatusColor(original), "Visible red lock triggers status recheck");
    foreach (double scale in new[] { 1.0, 0.95, 0.90, 0.85 })
    {
        using var image = new Bitmap((int)Math.Round(original.Width * scale),
            (int)Math.Round(original.Height * scale));
        using (Graphics graphics = Graphics.FromImage(image))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(original, 0, 0, image.Width, image.Height);
        }
        Check(ImageProcessing.HasArtifactCraftedBanner(image), "Transmuter banner at scale " + scale);
        using var filtered = ImageProcessing.getArtifactImg(image,
            new Rectangle(0, 0, image.Width, image.Height), out _, false,
            out bool locked, out bool astralMark, out bool elixirCrafted,
            out _, out _, out Rectangle levelArea, out _, out _, out _);
        Console.WriteLine($"Lock probe scale={scale}: locked={locked}, astralMark={astralMark}, " +
            $"elixirCrafted={elixirCrafted}, levelArea={levelArea}");
        Check(locked && !astralMark && elixirCrafted, "Crafted locked panel at scale " + scale);
    }
    return;
}
if (args.Length == 7 && args[2] == "lock-replay" && File.Exists(args[1]))
{
    using var original = new Bitmap(args[1]);
    Check(!ImageProcessing.HasArtifactCraftedBanner(original), "Ordinary panel has no transmuter banner");
    Check(!ImageProcessing.HasArtifactStatusColor(original), "Unlocked panel needs no status recheck");
    Rectangle area = new Rectangle(int.Parse(args[3]), int.Parse(args[4]),
        int.Parse(args[5]), int.Parse(args[6]));
    static (bool Locked, bool AstralMark) ReadIcons(Bitmap image, Rectangle panel)
    {
        using var filtered = ImageProcessing.getArtifactImg(image, panel, out _, false,
            out bool locked, out bool astralMark, out _, out _, out _, out _, out _, out _, out _);
        return (locked, astralMark);
    }
    var baseline = ReadIcons(original, area);
    Check(!baseline.Locked && !baseline.AstralMark, "Unlocked screenshot has no lock or astral mark");
    using var lockColor = new SolidBrush(Color.FromArgb(220, 160, 100));
    using var markColor = new SolidBrush(Color.FromArgb(220, 180, 100));
    using var outside = new Bitmap(original);
    using (Graphics graphics = Graphics.FromImage(outside))
    {
        graphics.FillRectangle(lockColor,
            area.X + (int)(area.Width * 0.08), area.Y + (int)(area.Height * 0.345), 5, 5);
        graphics.FillRectangle(markColor,
            area.X + (int)(area.Width * 0.60), area.Y + (int)(area.Height * 0.345), 5, 5);
    }
    var ignored = ReadIcons(outside, area);
    Check(!ignored.Locked && !ignored.AstralMark, "Colors outside lock icons are ignored");
    using var above = new Bitmap(original);
    using (Graphics graphics = Graphics.FromImage(above))
    {
        graphics.FillRectangle(lockColor,
            area.X + (int)(area.Width * 0.77), area.Y + (int)(area.Height * 0.302), 5, 5);
        graphics.FillRectangle(markColor,
            area.X + (int)(area.Width * 0.90), area.Y + (int)(area.Height * 0.302), 5, 5);
    }
    var early = ReadIcons(above, area);
    Check(!early.Locked && !early.AstralMark, "Colors above level text are ignored");
    using var inside = new Bitmap(original);
    using (Graphics graphics = Graphics.FromImage(inside))
    {
        graphics.FillRectangle(lockColor,
            area.X + (int)(area.Width * 0.77), area.Y + (int)(area.Height * 0.345), 5, 5);
        graphics.FillRectangle(markColor,
            area.X + (int)(area.Width * 0.90), area.Y + (int)(area.Height * 0.345), 5, 5);
    }
    var detected = ReadIcons(inside, area);
    Check(detected.Locked && detected.AstralMark, "Colored lock icons remain detectable");
    return;
}
if (args.Length == 4 && args[2] == "owner-replay" && Directory.Exists(args[1]) && File.Exists(args[3]))
{
    LanguagePack.Activate(scannerRoot, "ja");
    Database.GenerateFilters();
    ApplySavedCustomCharacterNames(scannerRoot);
    JObject manifest = JObject.Parse(File.ReadAllText(args[3]));
    using var ownerEngine = new TesseractEngine(Path.Combine(scannerRoot, "tessdata"), LanguagePack.Current.OcrModel);
    foreach (JObject entry in (JArray)manifest["recovered"]!)
    {
        string file = Path.Combine(args[1], entry.Value<string>("screenshot")!);
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))
            .ToLowerInvariant();
        Check(hash == entry.Value<string>("screenshotSha256"), "owner evidence image hash");
        using var screenshot = new Bitmap(file);
        Rectangle area = new Rectangle(0, 0, screenshot.Width, screenshot.Height);
        using var filtered = ImageProcessing.getArtifactImg(screenshot, area, out int[] rows, false,
            out bool locked, out bool astralMark, out bool elixirCrafted, out int rarity,
            out Rectangle typeMainArea, out Rectangle levelArea, out Rectangle subArea,
            out Rectangle setArea, out Rectangle charArea);
        Artifact item = ImageProcessing.getArtifacts(filtered, rows, false, ownerEngine, locked,
            astralMark, elixirCrafted, rarity, typeMainArea, levelArea, subArea, setArea, charArea,
            screenshot, area);
        Check(item.character?.Key == entry.Value<string>("owner") && !item.unresolvedCharacter,
            "owner OCR " + Path.GetFileName(file));
    }
    return;
}
if (args.Length == 7 && args[2] == "label-probe" && File.Exists(args[1]))
{
    LanguagePack.Activate(scannerRoot, "ja");
    Database.GenerateFilters();
    using var sourceImage = new Bitmap(args[1]);
    using var labelImage = sourceImage.Clone(new Rectangle(
        int.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5]), int.Parse(args[6])),
        sourceImage.PixelFormat);
    using var labelEngine = new TesseractEngine(Path.Combine(scannerRoot, "tessdata"), LanguagePack.Current.OcrModel);
    foreach (int scale in new[] { 1, 2, 3 })
    foreach (int threshold in new[] { -1, 120, 130, 135, 140 })
    {
        using var scan = new Bitmap(labelImage.Width * scale, labelImage.Height * scale);
        using (var graphics = Graphics.FromImage(scan))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(labelImage, 0, 0, scan.Width, scan.Height);
        }
        if (threshold >= 0)
            for (int y = 0; y < scan.Height; y++)
            for (int x = 0; x < scan.Width; x++)
            {
                Color pixel = scan.GetPixel(x, y);
                int brightness = (pixel.R + pixel.G + pixel.B) / 3;
                scan.SetPixel(x, y, brightness >= threshold ? Color.Black : Color.White);
            }
        foreach (PageSegMode mode in new[] { PageSegMode.SingleLine, PageSegMode.SingleWord })
        {
            using var page = labelEngine.Process(scan, mode);
            string raw = page.GetText().Trim();
            Database.FindClosestMatch(raw, Database.Characters, out CharacterNameData? character, out int distance);
            Console.WriteLine($"scale={scale} threshold={threshold} mode={mode}: {raw}; character={character?.Key}; distance={distance}");
        }
    }
    return;
}
if (args.Length > 1 && File.Exists(args[1]))
{
    LanguagePack.Activate(scannerRoot, "ja");
    Database.GenerateFilters();
    ApplySavedCustomCharacterNames(scannerRoot);
    if (args.Length >= 8)
        Database.SetOptionalCharacterName(args[7], args[6]);
    using var screenshot = new Bitmap(args[1]);
    var gameArea = ImageProcessing.findGameArea(screenshot);
    var artifactArea = args.Length >= 6
        ? new Rectangle(int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5]))
        : ImageProcessing.findArtifactArea(screenshot, gameArea ??
            new Rectangle(0, 0, screenshot.Width, screenshot.Height));
    Console.WriteLine("Saved Japanese screenshot: game=" + gameArea + ", artifact=" + artifactArea);
    if (artifactArea != Rectangle.Empty)
    {
        if (artifactArea.X > 0)
        {
            using var gridImage = new Bitmap(artifactArea.X, screenshot.Height);
            using (var graphics = Graphics.FromImage(gridImage))
                graphics.DrawImage(screenshot, new Rectangle(0, 0, gridImage.Width, gridImage.Height),
                    new Rectangle(0, 0, gridImage.Width, gridImage.Height), GraphicsUnit.Pixel);
            var gridPoints = ImageProcessing.equalizeGrid(
                ImageProcessing.getArtifactGrid(gridImage, false, Point.Empty), screenshot.Height / 20, artifactArea.X / 20);
            Console.WriteLine("Saved Japanese screenshot grid: " + gridPoints.Count + " positions; first row=" +
                string.Join(", ", gridPoints.Take(10)));
        }
        using var filtered = ImageProcessing.getArtifactImg(screenshot, artifactArea,
            out int[] rows, false, out bool locked, out bool astralMark, out bool elixirCrafted,
            out int rarity, out Rectangle typeMainArea, out Rectangle levelArea,
            out Rectangle subArea, out Rectangle setArea, out Rectangle charArea);
        Console.WriteLine($"Filtered regions: rarity={rarity}, locked={locked}, type={typeMainArea}, level={levelArea}, sub={subArea}, set={setArea}, character={charArea}");
        using var screenshotEngine = new TesseractEngine(Path.Combine(scannerRoot, "tessdata"), LanguagePack.Current.OcrModel);
        var item = ImageProcessing.getArtifacts(filtered, rows, false, screenshotEngine, locked,
            astralMark, elixirCrafted, rarity, typeMainArea, levelArea, subArea, setArea, charArea,
            screenshot, artifactArea);
        Console.WriteLine("Saved Japanese screenshot recognition: " + (item.IsInvalid() ? "invalid" : "valid"));
        Console.WriteLine($"Fields: piece={item.piece?.StatKey}, main={item.main?.StatKey}, mainLevel={item.main?.Level}, set={item.set?.Key}, subs={item.subs?.Count}, character={item.character?.Key}");
        if (args.Length >= 8)
            Check(item.character?.Key == args[6] && !item.IsInvalid(true) && item.IsInvalid(),
                "Saved custom-owner panel retains its owner outside GOOD");
        if (!item.IsInvalid()) Console.WriteLine("GOOD artifact: " + item.toGOODArtifact().ToString(Newtonsoft.Json.Formatting.None));
    }
}
else if (args.Length > 2 && Directory.Exists(args[1]) && args[2] == "artifact-fingerprints")
{
    string[] images = Directory.EnumerateFiles(args[1], "GenshinArtifactImg_*.png")
        .OrderBy(x => x).ToArray();
    var fingerprints = new List<string>();
    foreach (string path in images)
    {
        using var panel = new Bitmap(path);
        fingerprints.Add(ArtifactScanProgress.Fingerprint(panel));
    }
    Console.WriteLine($"Artifact fingerprint corpus: {images.Length} images, " +
        $"{fingerprints.Distinct().Count()} distinct text fingerprints");
    Check(images.Length > 0 && fingerprints.Distinct().Count() == images.Length,
        "Saved artifact positions retain distinct fingerprints");
}
else if (args.Length > 2 && Directory.Exists(args[1]) && args[2] == "weapons")
{
    LanguagePack.Activate(scannerRoot, "ja");
    Database.GenerateFilters();
    ApplySavedCustomCharacterNames(scannerRoot);
    using var cropEngine = new TesseractEngine(Path.Combine(scannerRoot, "tessdata"), LanguagePack.Current.OcrModel);
    var imageFingerprints = new List<string>();
    int validWeapons = 0;
    int rejectedCrops = 0;
    foreach (string path in Directory.EnumerateFiles(args[1], "GenshinArtifactImg_*.png")
        .Where(x => args.Length < 4 || Path.GetFileName(x).Contains(args[3])).OrderBy(x => x))
    {
        using var crop = new Bitmap(path);
        imageFingerprints.Add(WeaponScanProgress.Fingerprint(crop));
        using var filtered = ImageProcessing.getWeaponImg(crop,
            new Rectangle(0, 0, crop.Width, crop.Height), out int[] rows, false,
            out bool locked, out Rectangle nameArea, out Rectangle statArea,
            out Rectangle refinementArea, out Rectangle charArea);
        Weapon item = ImageProcessing.getWeapon(filtered, rows, false, cropEngine,
            locked, nameArea, statArea, refinementArea, charArea, crop);
        Console.WriteLine($"{Path.GetFileName(path)}: {(item.IsInvalid() ? "invalid" : "valid")}; " +
            $"name={item.name?.Key}, level={item.level?.Level}/{item.level?.Ascension}, " +
            $"refinement={item.refinement}, character={item.character?.Key}, locked={item.locked}, " +
            $"regions={nameArea}/{statArea}/{refinementArea}/{charArea}");
        if (!item.IsInvalid())
        {
            validWeapons++;
            Console.WriteLine("  GOOD: " + item.toGOODWeapon().ToString(Newtonsoft.Json.Formatting.None));
        }
        else
        {
            rejectedCrops++;
            if (nameArea.Height > 0)
            {
                Rectangle nameSource = new Rectangle(0, Math.Max(0, nameArea.Y - 5), crop.Width,
                    Math.Min(crop.Height - Math.Max(0, nameArea.Y - 5), nameArea.Height + 10));
                using var sourceName = crop.Clone(nameSource, crop.PixelFormat);
                using var enlargedName = new Bitmap(sourceName, new Size(sourceName.Width * 2, sourceName.Height * 2));
                string originalName;
                using (var namePage = cropEngine.Process(enlargedName, PageSegMode.SingleLine))
                    originalName = namePage.GetText().Trim();
                string matched = Database.FindClosestMatch(originalName, Database.WeaponNames,
                    out WeaponNameData? candidate, out int distance);
                Console.WriteLine($"  original-name={originalName}; candidate={candidate?.Key}; distance={distance}; " +
                    $"accepted={candidate.HasValue && LanguagePack.Current.AcceptMatch(originalName, matched, distance, 3)}");
            }
            int rowStart = -1;
            for (int y = 0; y < rows.Length; y++)
            {
                if (rows[y] > 0 && rowStart < 0) rowStart = y;
                if ((rows[y] == 0 || y == rows.Length - 1) && rowStart >= 0)
                {
                    int start = Math.Max(0, rowStart - LanguagePack.Current.TextRowPadding);
                    int end = Math.Min(filtered.Height, y + LanguagePack.Current.TextRowPadding);
                    if (end > start)
                    {
                        ImageProcessing.OCRRowSimple(filtered, start, end, out string raw, "", false, cropEngine);
                        Console.WriteLine($"  {start}-{end}: {raw}");
                    }
                    rowStart = -1;
                }
            }
        }
    }
    Console.WriteLine($"Weapon replay: valid={validWeapons}, rejected={rejectedCrops}, " +
        $"distinct static fingerprints={imageFingerprints.Distinct().Count()} of {imageFingerprints.Count} crops");
}
else if (args.Length > 1 && Directory.Exists(args[1]))
{
    LanguagePack.Activate(scannerRoot, "ja");
    Database.GenerateFilters();
    ApplySavedCustomCharacterNames(scannerRoot);
    using var cropEngine = new TesseractEngine(Path.Combine(scannerRoot, "tessdata"), LanguagePack.Current.OcrModel);
    int limit = args.Length > 2 && int.TryParse(args[2], out int requested) ? requested : int.MaxValue;
    var replayed = new List<Artifact>();
    int invalidCount = 0;
    foreach (string path in Directory.EnumerateFiles(args[1], "GenshinArtifactImg_*.png").OrderBy(x => x).Take(limit))
    {
        using var crop = new Bitmap(path);
        using var filtered = ImageProcessing.getArtifactImg(crop, new Rectangle(0, 0, crop.Width, crop.Height),
            out int[] rows, false, out bool locked, out bool astralMark, out bool elixirCrafted,
            out int rarity, out Rectangle typeMainArea, out Rectangle levelArea,
            out Rectangle subArea, out Rectangle setArea, out Rectangle charArea);
        Artifact item = ImageProcessing.getArtifacts(filtered, rows, false, cropEngine, locked,
            astralMark, elixirCrafted, rarity, typeMainArea, levelArea, subArea, setArea, charArea,
            crop, new Rectangle(0, 0, crop.Width, crop.Height));
        Console.WriteLine($"{Path.GetFileName(path)}: {(item.IsInvalid() ? "invalid" : "valid")}; " +
            $"rarity={rarity}, piece={item.piece?.StatKey}, main={item.main?.StatKey}/{item.main?.Level}, " +
            $"set={item.set?.Key}, subs={item.subs?.Count}, unresolvedSubstat={item.unresolvedSubstat}, " +
            $"character={item.character?.Key}, charArea={charArea}, locked={item.locked}, level={item.level?.Key}, " +
            $"subValues={string.Join(',', item.subs?.Select(x => x.StatKey + '=' + x.StatValue + (x.IsUnactivated ? '?' : ' ')) ?? Enumerable.Empty<string>())}");
        if (!item.IsInvalid())
        {
            replayed.Add(item);
            Console.WriteLine("  GOOD: " + item.toGOODArtifact().ToString(Newtonsoft.Json.Formatting.None));
        }
        if (item.IsInvalid())
        {
            invalidCount++;
            int rowStart = -1;
            for (int y = 0; y < rows.Length; y++)
            {
                if (rows[y] > 0 && rowStart < 0) rowStart = y;
                if ((rows[y] == 0 || y == rows.Length - 1) && rowStart >= 0)
                {
                    int start = Math.Max(0, rowStart - LanguagePack.Current.TextRowPadding);
                    int end = Math.Min(filtered.Height, y + LanguagePack.Current.TextRowPadding);
                    if (end > start)
                    {
                        ImageProcessing.OCRRowSimple(filtered, start, end, out string raw, "", false, cropEngine);
                        Console.WriteLine($"  {start}-{end}: {raw}");
                    }
                    rowStart = -1;
                }
            }
        }
    }
    Console.WriteLine($"Replay summary: valid={replayed.Count}, invalid={invalidCount}");
    if (args.Length > 4)
    {
        if (invalidCount != 0) throw new InvalidOperationException("Refusing to merge an incomplete replay.");
        string output = Path.GetFullPath(args[4]);
        if (Path.GetFullPath(args[3]).Equals(output, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The merge output must differ from the source GOOD file.");
        JObject good = JObject.Parse(File.ReadAllText(args[3]));
        if (good["artifacts"] is not JArray artifacts)
            throw new InvalidOperationException("The source GOOD file has no artifacts array.");
        int originalCount = artifacts.Count;
        foreach (Artifact artifact in replayed) artifacts.Add(artifact.toGOODArtifact());
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output, good.ToString(Newtonsoft.Json.Formatting.Indented));
        Console.WriteLine($"Merged GOOD: {originalCount} + {replayed.Count} = {artifacts.Count}: {output}");
    }
}
