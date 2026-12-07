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
Check(Database.ArtifactNames.Count == 299 && Database.ArtifactNames.Any(x => x.SetKey == "GladiatorsFinale" && x.SlotKey == "flower" && x.Text == "Gladiator's Nostalgia"), "English artifact piece names");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "HeartOfTheFurnace" && x.Text == "Heart of the Furnace"), "Current English set name");
Check(LanguagePack.Current.Normalize("ＨＰ＋１，２３４．５％") == LanguagePack.Current.Normalize("HP+1,234.5%"), "Unicode and full-width numeric normalization");
Check(LanguagePack.Current.Normalize("ｶﾀｶﾅ") == LanguagePack.Current.Normalize("カタカナ"), "Half-width katakana normalization");
Check(LanguagePack.Current.Normalize("HP1O.5%") == LanguagePack.Current.Normalize("HP10.5%"), "Numeric OCR confusion");
Check(LanguagePack.Current.Normalize("HP12.3%") != LanguagePack.Current.Normalize("HP123%"), "Decimal point is significant");
var ambiguous = new List<SimpleParsable> { new("ABC"), new("ABD") };
Database.FindClosestMatch("ABX", ambiguous, out SimpleParsable? guess, out _);
Check(!guess.HasValue, "Ambiguous OCR rejected");
var scanProgress = new ArtifactScanProgress();
scanProgress.BeginPage();
Check(scanProgress.TryRecord("A") && scanProgress.TryRecord("B") && !scanProgress.EndPage(),
    "Artifact traversal records first screen");
scanProgress.BeginPage();
Check(!scanProgress.TryRecord("B") && scanProgress.TryRecord("C") && !scanProgress.EndPage(),
    "Overlapping screen continues after a duplicate");
scanProgress.BeginPage();
Check(!scanProgress.TryRecord("B") && !scanProgress.EndPage(),
    "One unchanged screen does not stop traversal");
scanProgress.BeginPage();
Check(!scanProgress.TryRecord("C") && scanProgress.EndPage() && scanProgress.SeenCount == 3,
    "Repeated unchanged screens stop traversal");
Artifact enThree = MakeArtifact(0, false, false);
Check(!enThree.IsInvalid(), "Unenhanced three-substat artifact");
JObject enGood = enThree.toGOODArtifact();
enThree.unresolvedSubstat = true;
Check(enThree.IsInvalid(), "Unreadable fourth substat is rejected");
Check(enGood.Value<bool>("lock") && enGood.Value<string>("location") == "Jean", "Lock and equipped state");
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
LanguagePack.Activate(scannerRoot, "ja");
Database.GenerateFilters();
UiLocalization.Initialize(scannerRoot, "ja");
Check(UiLocalization.Current.Controls["btn_OCR"] == "読み取る", "Japanese scanner UI resource");
Check(UiLocalization.Current.Controls["label_full"] == "詳細ログ", "Japanese detailed-log label");
Check(UiLocalization.Available(scannerRoot).First(x => x.Id == "en").Controls.Keys.All(UiLocalization.Current.Controls.ContainsKey), "Japanese UI resource coverage");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "GladiatorsFinale" && x.Text == "剣闘士のフィナーレ"), "Japanese set dictionary");
Check(Database.ArtifactNames.Count == 299 && Database.ArtifactNames.Any(x => x.SetKey == "GladiatorsFinale" && x.SlotKey == "flower" && x.Text == "剣闘士の未練"), "Japanese artifact piece names");
Check(Database.rarityData[4].Sets.Any(x => x.Key == "HeartOfTheFurnace" && x.Text == "炉炎溶錬の心"), "Current Japanese set name");
foreach (var (raw, key) in new (string Raw, string Key)[]
{
    ("店年奇直の断点>", "FragmentOfHarmonicWhimsy"),
    ("生年大電の断点:", "FragmentOfHarmonicWhimsy"),
    ("氷財を利う紀士:", "BlizzardStrayer"),
    ("灰域の部に立つ甘胡の絵肖:", "ScrollOfTheHeroOfCinderCity"),
    ("千五宇回:", "TenacityOfTheMillelith"),
    ("千石宇回:", "TenacityOfTheMillelith"),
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
Check(LanguagePack.Current.Normalize("・会ダメージ+14.8%%") ==
    LanguagePack.Current.Normalize("会心ダメージ+14.8%"), "Japanese OCR label and percent correction");
Check(LanguagePack.Current.Normalize("・了基御力+32") ==
    LanguagePack.Current.Normalize("防御力+32"), "Japanese defense OCR correction");
Check(LanguagePack.Current.Normalize("理の守") == LanguagePack.Current.Normalize("理の冠"),
    "Japanese artifact slot OCR correction");
Database.FindClosestMatch("宝の杯", Database.Pieces, out PieceData? correctedGoblet, out int gobletDistance);
Check(correctedGoblet.HasValue && correctedGoblet.Value.StatKey == "goblet" && gobletDistance == 0,
    "Japanese goblet OCR correction");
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
Check(Database.rarityData[4].MainStats.Any(x => x.StatKey == "critRate_" && x.Level == 20 && x.Text.Contains("%")), "Japanese decimal percentage");
Check(JToken.DeepEquals(enGood, MakeArtifact(0, false, false).toGOODArtifact()), "English and Japanese GOOD equivalence");
Artifact jaCurrent = MakeArtifact(20, true, false);
jaCurrent.set = Database.rarityData[4].Sets.First(x => x.Key == "HeartOfTheFurnace");
jaCurrent.character = Database.Characters.First(x => x.Key == "Odette");
Check(JToken.DeepEquals(enCurrentGood, jaCurrent.toGOODArtifact()), "Current English and Japanese GOOD equivalence");
using (var blank = new Bitmap(800, 600))
{
    using (var graphics = Graphics.FromImage(blank)) graphics.Clear(Color.FromArgb(30, 35, 50));
    Check(ImageProcessing.findArtifactArea(blank, new Rectangle(0, 0, 800, 600)) == Rectangle.Empty,
        "Missing artifact panel returns empty without an exception");
    Check(ImageProcessing.findGameArea(blank) == null, "Non-game fullscreen image is rejected");
    using var emptyArtifact = ImageProcessing.getArtifactImg(blank, new Rectangle(550, 80, 180, 450),
        out _, false, out _, out _, out _, out _, out _, out _, out _, out _, out _);
    Check(emptyArtifact.Width == 1, "Blank artifact text does not cause a crop exception");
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
if (args.Length > 1 && File.Exists(args[1]))
{
    LanguagePack.Activate(scannerRoot, "ja");
    Database.GenerateFilters();
    using var screenshot = new Bitmap(args[1]);
    var gameArea = ImageProcessing.findGameArea(screenshot);
    var artifactArea = ImageProcessing.findArtifactArea(screenshot, gameArea ??
        new Rectangle(0, 0, screenshot.Width, screenshot.Height));
    Console.WriteLine("Saved Japanese screenshot: game=" + gameArea + ", artifact=" + artifactArea);
    if (artifactArea != Rectangle.Empty)
    {
        using var gridImage = new Bitmap(artifactArea.X, screenshot.Height);
        using (var graphics = Graphics.FromImage(gridImage))
            graphics.DrawImage(screenshot, new Rectangle(0, 0, gridImage.Width, gridImage.Height),
                new Rectangle(0, 0, gridImage.Width, gridImage.Height), GraphicsUnit.Pixel);
        var gridPoints = ImageProcessing.equalizeGrid(
            ImageProcessing.getArtifactGrid(gridImage, false, Point.Empty), screenshot.Height / 20, artifactArea.X / 20);
        Console.WriteLine("Saved Japanese screenshot grid: " + gridPoints.Count + " positions; first row=" +
            string.Join(", ", gridPoints.Take(10)));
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
        if (!item.IsInvalid()) Console.WriteLine("GOOD artifact: " + item.toGOODArtifact().ToString(Newtonsoft.Json.Formatting.None));
    }
}
else if (args.Length > 1 && Directory.Exists(args[1]))
{
    LanguagePack.Activate(scannerRoot, "ja");
    Database.GenerateFilters();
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
            $"character={item.character?.Key}, locked={item.locked}, level={item.level?.Key}, " +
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
