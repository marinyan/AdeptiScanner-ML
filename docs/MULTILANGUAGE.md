# Multilingual scanner architecture

## What changed

The original Windows/.NET 8 scanner uses Tesseract 5.2 with one `genshin.traineddata` model. `ImageProcessing.cs` finds UI regions from colors and then segments text into rows. Its former logic skipped one leading artifact-name row, used fixed edit-distance thresholds, and used English spellings from `ArtifactInfo.json`. `Database.cs` generated finite dictionaries from English display names. `Form1.cs` initialized all OCR engines with `genshin`. `Artifact.cs` and `Weapon.cs` convert recognized records to GOOD. `WeaponDataParser` updates weapon and Enka data from local Genshin Optimizer and Enka repositories; the in-app updater replaces `ArtifactInfo.json` from upstream. The original source contains no automated test project. Build with `dotnet build "AdeptiScanner GI.sln" -c Release`.

`LanguagePack.cs` loads `ScannerFiles/languages/<id>.json` before dictionary generation. Each pack maps GOOD keys to local display names for slots, stats, sets, individual artifact pieces, characters and weapons. It also selects the OCR model, row segmentation mode, row padding, number separators, equipment/unactivated text, normalization replacements, match similarity threshold, and optional retry parameters for original-color stat rows. `Database` generates the same record types and GOOD keys for every pack. `ImageProcessing` uses the selected OCR model and pack parameters. It checks unique best matches and rejects tied candidates. Unicode NFKC normalizes full-width characters; decimal points remain significant. `Artifact.IsInvalid` checks rarity/level/roll totals, unique substats and valid slot/main-stat pairs. Individual artifact names provide a fallback set/slot match when normal fields fail. Capture now supports a borderless artifact-panel anchor; mouse automation is unchanged.

`UiLocalization.cs` applies `ScannerFiles/ui/<id>.json` to named WinForms controls. Game and scanner language selections are separate keys in `settings.json`. Existing settings default to `en`. Switching language restarts the program so all OCR worker engines and dictionaries are built consistently. Status and error messages in code are still partly English; the main static controls and dialogs are translated. GOOD JSON field names and keys are unchanged.

If an upstream game-data update adds a key absent from the selected Japanese pack, that new entry is omitted from OCR candidates until the pack is regenerated. The English pack may use the English name in `ArtifactInfo.json` for a missing key. This avoids startup failure and avoids presenting unknown Japanese entries as recognized. The existing in-app data updater remains available.

## Supported and verified

| Game language | Data coverage in bundled file | OCR model | Validation |
| --- | --- | --- | --- |
| English | 63 sets, 118 characters, 232 weapons | Existing `genshin` | Dictionary and GOOD regression tests pass; original in-game behavior not rerun here |
| Japanese | Same GOOD keys | `jpn` from tessdata_fast | Dictionary, normalization, legal-value and GOOD tests pass; saved screenshot, manual items and full inventory runs inspected; latest live run exported 2,678 with zero saved OCR failures and no exact duplicate GOOD records |

No other language pack is bundled. The UI lists only packs whose model files are present. An additional pack must be tested before claiming support.

## Data generation and adding a language

`tools/Generate-LanguagePacks.ps1` builds packs from the existing `ArtifactInfo.json` and Genshin Optimizer's locale files. The English pack is generated from the original display names. For other locales the generator uses `statKey_gen.json`, `artifactNames_gen.json`, `charNames_gen.json` and `weapon_<GOOD-key>_gen.json`. Individual artifact names come from `artifact_<set-key>_gen.json` for both languages. Missing names fail generation. This version was generated from Genshin Optimizer revision `39eccbe92791c5ca4f43d52dbfc91c93378f6bd0`.

The bundled game data was extended with the released `HeartOfTheFurnace` and `ScarletProof` sets and `Odette` and `Sandrone` characters. `tools/current-game-names.json` lists approved new GOOD keys; `node tools/Sync-GameNames.mjs <genshin-optimizer-root>` copies their English source names and both languages' translations from Genshin Optimizer. Re-running it is idempotent. Future game data updates should add verified keys to that list, run the sync, then run the test suite. No translated names are entered by hand.

1. Add a language entry to `tools/language-config.json` with ID, OCR model, row and number rules, prefix/suffix, five slot names and honest verification status. No scanner C# change is needed.
2. Put the locale source under `libs/gi/dm-localization/assets/locales/<id>` in a local Genshin Optimizer checkout. If a locale uses different UI text or different stat names, verify them against screenshots before release.
3. Put `<model>.traineddata` in `AdeptiScanner GI/ScannerFiles/tessdata`; review the model's redistribution license. Add an optional `ScannerFiles/ui/<id>.json` for the scanner's own UI.
4. Run `./tools/Generate-LanguagePacks.ps1 -GenshinOptimizerRoot C:\path\to\genshin-optimizer`. Re-run after `WeaponDataParser` updates `ArtifactInfo.json`, and ship the resulting pack with the data update. The runtime intentionally skips untranslated new entries rather than guessing.
5. Build and run `dotnet run --project AdeptiScanner.Tests -c Release -- "AdeptiScanner GI/ScannerFiles"`, then carry out real screenshot and game tests.

The source game data remains `ArtifactInfo.json`. Adding a pack never changes the GOOD schema or the export and import methods.

## Diagnostics and replay

The Advanced checkbox **Save OCR diagnostics** records cropped text-row PNGs and a local JSONL file with raw OCR text, normalized text, top dictionary candidates, selected candidate, edit distance, Tesseract mean confidence and a reason when no candidate is available. This is off by default. Field validation may reject a candidate after the row record says it was a candidate. The diagnostic row images contain only OCR rows, not whole screenshots. Rejected artifact crops saved under `ScannerFiles/images` have the bottom footer masked to remove the account identifier before both raw and filtered images or replay text rows are saved. Existing **Save images** can store larger images when explicitly enabled.

With a saved screenshot, select the correct Game language and hold Shift when clicking **Read Stats**; choose the image in the file dialog. This uses the same recognition path as live manual scanning, without launching Genshin. The screenshot must show the artifact/weapon details area in the same form expected by the original scanner.

The test harness also replays a directory of saved rejected artifact crops. To append only fully recovered crops to an existing GOOD file, pass the source and a distinct output path after the replay limit. It refuses to write a merged file if any crop still fails. Review the output against the saved panels before importing it:

```powershell
dotnet run -c Release --project 'AdeptiScanner.Tests/AdeptiScanner.Tests.csproj' -- 'AdeptiScanner GI/ScannerFiles' '<saved crop directory>' 2147483647 '<source.GOOD.json>' '<merged.GOOD.json>'
```

## Actual game validation

A user-supplied 2559×1599 Japanese screenshot was replayed locally. Fullscreen game bounds and the artifact panel were detected; the panel was `(1801,176,545,1247)`. After updating the name data, its 5-star `炉炎溶錬の心` flower produced GOOD keys `HeartOfTheFurnace`, `flower`, `hp`, level 20 and location `Odette`. The four substats were 9.3% CRIT Rate, 31 ATK, 40 Elemental Mastery and 11.7% DEF, matching the visible panel. The item was unlocked. The image is not included in this repository because it contains the user's account identifier. This is one saved-image check, not a live capture or automated inventory run. Remaining checks:

A live manual capture exported this flower and an equipped feather with the correct unlocked state. A short administrator-run automatic capture exported 16 items and recorded 15 failed panel crops. Replaying those crops found repeated Japanese OCR confusions in stat and slot labels, plus a case where an unreadable slot caused the main stat row to be skipped. After moving the corrections into the Japanese pack and reading main stats independently, 14 of those 15 crops produced legal GOOD records whose values were compared with the visible panels. The remaining crop OCR read `3.19%` for a visible `3.1%` CRIT Rate; both `3.1%` and `3.9%` are one edit away, so it remains rejected instead of being guessed.

A later full administrator-run Japanese scan showed 2,678 inventory items in game. The exported GOOD contained 2,346 artifacts, including three manual items read before the automatic run; those same three appear again in the automatic results. The unique automatic GOOD count was 2,343, and 338 failed artifact crops were saved. The automatic count plus rejected crops was 2,681, three more than the displayed inventory, so a few repeated captures or count changes were possible. All 338 rejected crops were 5-star artifacts. Updated pack replacements for the Japanese goblet label and the current `アクティブ化待ち` wording, plus observed elemental OCR confusions, made 149 rejected crops pass offline replay; 72 of those 149 retained an unactivated fourth substat in GOOD. Two recovered enhanced goblets and one unenhanced unactivated goblet were visually compared with their panel images. A visible fourth substat that OCR cannot resolve now invalidates the scan rather than being silently exported as a three-substat artifact.

A new full live scan with those rules exported 2,423 GOOD artifacts and saved 255 failed crops. Their sum exactly matches the 2,678 items displayed in game; the GOOD file has no exact duplicate records. It includes 1,216 unenhanced artifacts with three active substats and one unactivated fourth substat, 762 unenhanced artifacts with four active substats, 484 equipped artifacts and 12 locked artifacts. Basic structural checks found no missing set, slot or main-stat keys, repeated substat keys, impossible substat counts, or unactivated substats on enhanced artifacts. The 255 failures were all 5-star artifacts; offline replay still rejected every one. Among them, 73 lack a set match, 40 lack a main-stat match, and 75 have a visible fourth substat whose value is unresolved. The accepted records have not all been compared with individual game screenshots, and this is not a claim of complete inventory capture. The saved images are not committed. This run exposed that the processed failure images still contained the account footer even though the raw failure crops were masked; the save path was corrected afterward.

A subsequent export from the footer-masking build contained 2,449 artifact rows, of which 2,423 were unique. Those 2,423 JSON records exactly matched the previous full export's 2,423 records. The extra 26 were exact repeats of the first 26 accepted records. Its 259 saved failures comprised 4 from an earlier short trial and 255 from the full run. Both raw and processed failure images were visually checked for a masked footer. The scanner intentionally accumulates scan results in one session, so users should restart it before repeating a full scan; automatic deduplication would risk removing two distinct artifacts with identical visible fields. No new item was recovered in this later export.

A later fresh full scan exported exactly 2,423 GOOD artifacts with no exact duplicate records and saved 255 new failed crops. Their sum again matches the 2,678 items shown in game. The GOOD file was byte-identical to the earlier clean full export. It retained 1,216 unactivated fourth substats, 484 equipped artifacts and 12 locked artifacts. Basic GOOD structural checks found no invalid records. This demonstrates repeatability on this inventory, while the 255 rejected artifacts and per-item visual confirmation remain outstanding.

The 255 new saved failure crops were replayed with a revised Japanese pack and image processing. All 255 now produce legal GOOD records offline. Observed set-name OCR confusions are corrected in the pack. When a substat row fails, OCR retries the original-color row; this resolves errors such as a visible `3.1%` read as `3.19%` from the filtered row. For a main-stat label, the pack can specify several brightness thresholds; the retry accepts a legal label only when at least two thresholds produce the same exact name and the combined numeric value exactly matches a legal main stat. An original-image read also confirms a level when the filtered level conflicts with the main-stat value. Rarity-5 fourth substats may remain unactivated at +1 through +3 and must be active from +4. Representative recovered records, including elemental goblets, +16 crafted artifacts, equipped and locked items, and an unactivated fourth substat spanning two lines, were compared with their saved panels. The 255-crop result is an offline check from one inventory at one resolution. Saved crops are excluded from the repository.

A subsequent fresh live scan exported 2,674 artifacts and saved four failures. This matches the 2,678 items shown in game. Every exported item's set, slot, level, main stat and combined substat keys/values matches an item in the earlier 2,678-item merged GOOD when activation grouping, equipment and lock state are ignored. The four missing items are three `ScrollOfTheHeroOfCinderCity` flowers and one `NighttimeWhispersInTheEchoingWoods` circlet. Their saved panels show complete legal stats, but two new set-name OCR variants were not yet in the pack. After adding those variants, all four pass offline replay. The newer scan marked 225 more artifacts with an unactivated fourth substat than the earlier merged GOOD, while preserving their combined substat keys and values. The source images were not committed. A fresh live scan with the two new aliases and an item-by-item visual audit remain pending.

A later run using those aliases stopped automatically after exporting 2,343 artifacts with no saved OCR failures. All 2,343 records are present in the preceding 2,678-item merged GOOD when activation grouping, equipment and lock state are ignored; 335 items were not visited or exported. The scanner's stop message was not available for this run, so the exact trigger is unconfirmed. The old traversal stopped after seeing one already captured artifact, even on a screen where later items were new; its scroll-distance check could also end the loop before confirming the whole page. The traversal now retries an empty grid capture, skips overlapping items, and stops after two consecutive screens with no new artifacts. An offline test covers an overlapping screen followed by new items, then two unchanged screens.

The next live scan with the traversal fix exported 2,678 artifacts and saved no OCR failure crops. The GOOD file has no exact duplicate records, missing mandatory set/slot/main keys, out-of-range rarity or levels, repeated substat keys, invalid substat counts, or unactivated substats at +4 or above. It contains 1,631 artifacts with an unactivated fourth substat, 525 equipped artifacts, 17 locked artifacts and 15 marked as crafted. Every set, slot, level, main stat and combined substat key/value matches the preceding complete 2,678-item export when equipment, lock and activation grouping are ignored. This validates full traversal for this inventory at the user's resolution. Individual comparison of all records with game panels and other resolutions remains outstanding. A copy of the GOOD file was stored outside the publish folder; user screenshots and exported inventory files are not committed.

- Test artifact name wrapping, color-region anchors, slot/main stat, multiline set and character labels at 1600x900 and other supported resolutions.
- Compare manual and automatic scans for 5-star +0 with three and four initial substats, a fourth unactivated substat at +0 through +3, +4 through +20, lock and equipment state, and weapons. The latest full scan includes unactivated substats, but accepted records have not all been checked against their game panels.
- Inspect rejected results and diagnostics, correct OCR/region parameters from evidence, and compare GOOD output of the same item in English and Japanese.
- Benchmark scan speed and memory against the English baseline. No game run or performance measurement is claimed here.

Fullscreen and borderless images no longer require a white Windows title bar when an artifact details panel is visible. The detector returns an empty result for a missing panel instead of indexing past the edge. Image crops use pixel-sized destination rectangles so high-DPI saved screenshots are not rescaled. Regression tests cover a blank frame and a synthetic 144-DPI borderless frame. Manual capture and several full automatic runs worked on the user's display; other resolutions still need verification.

## Build and release

On Windows with .NET 8 SDK, run:

```powershell
dotnet build 'AdeptiScanner GI.sln' -c Release
dotnet run --project 'AdeptiScanner.Tests/AdeptiScanner.Tests.csproj' -c Release -- 'AdeptiScanner GI/ScannerFiles'
dotnet publish 'AdeptiScanner GI/AdeptiScanner GI.csproj' -c Release -r win-x64 --self-contained false -o publish/win-x64
```

Include the whole publish directory, especially `ScannerFiles/ArtifactInfo.json`, `languages`, `ui`, `tessdata` and license files. Test the packaged executable on a clean Windows machine before calling it a release.

## License and provenance

- The original scanner's `APACHE-2-LICENSE.txt` and `NOTICE.txt` remain. The upstream README attributes its existing `genshin.traineddata` to another scanner's author, but does not identify a model-specific redistribution license; that provenance remains unresolved. The file is retained unchanged.
- Translations generated from [Genshin Optimizer](https://github.com/frzyc/genshin-optimizer) carry its MIT notice in `GO-TRANSLATIONS-LICENSE.txt`.
- New `jpn.traineddata` comes from [tessdata_fast](https://github.com/tesseract-ocr/tessdata_fast) under Apache-2.0. Its license is copied to `ScannerFiles/tessdata/TESSDATA-FAST-LICENSE.txt`. SHA-256: `1F5DE9236D2E85F5FDF4B3C500F2D4926F8D9449F28F5394472D9E8D83B91B4D`.
- The original program's Enka import and data generator were not altered and retain their upstream dependencies and attribution.
