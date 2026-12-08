# AdeptiScanner-ML (MultiLanguage)

This fork adds language packs to AdeptiScanner-GI. The original instructions below still apply to capture, automatic scanning and GOOD export.

The upstream download link in the original instructions below is for AdeptiScanner-GI and does not contain this fork's language packs. Build this branch with the release command in [the development guide](docs/MULTILANGUAGE.md#build-and-release) until a separate AdeptiScanner-ML release is published.

## Game language and scanner language

The **Advanced** tab has independent **Game language** and **Scanner language** selectors. Choose the language shown in Genshin under Game language; changing either selector saves the setting and restarts the scanner. Existing `settings.json` files without these fields default to English for both. Japanese remains labelled **experimental** while individual item checks and tests at other resolutions are outstanding. Only English and Japanese packs are included. Other languages are not shown as supported.

The Japanese pack includes translated names for the 63 artifact sets, 299 individual artifact pieces, 123 characters and 253 weapons in the bundled `ArtifactInfo.json`, plus stat and slot labels. It uses Tesseract's Japanese model. GOOD keys stay language independent. A scan that cannot confidently identify an item is rejected instead of being exported with a guessed key.

## Classify saved artifacts

The **Classify / 分類** tab reads an existing `*.GOOD.json` and, when present, its matching Doll-owner sidecar. It writes a separate JSON and CSV report with category, reason, role-based reference scores and source row. The default rules flag only clearly high-scoring, fully enhanced attack-oriented flowers and plumes as **excellent candidates**; items below +4 are **hold**, and unmatched items are **review**. No item is labelled for disposal without an explicit custom rule. The scanner never changes the GOOD file or game state during classification. Select the GOOD file, then press **Create classification report / 分類レポートを作成**. See [classification rules and limitations](docs/ARTIFACT_CLASSIFICATION.md) before using the results.

Fullscreen and borderless capture use the artifact details panel as an anchor when no Windows title bar is present. The details panel must be visible when you press **Capture**. Earlier Japanese inventory scans exposed OCR misses and an automatic traversal that could stop at 2,343 items on an overlapping screen. After correcting the Japanese pack and continuing across overlapping screens, a fresh live run exported all 2,678 artifacts with zero saved OCR failures and no exact duplicate GOOD records. The set, slot, level, main stat and combined substat values match the earlier complete inventory when equipment, lock and unactivated status are ignored. Individual visual confirmation of every item and tests at other resolutions remain pending, so Japanese remains experimental. Do not move the mouse during automatic scanning. Results accumulate across scans in one scanner session; restart the scanner before repeating a full inventory scan to avoid duplicate export rows. Review the GOOD count and rejected crops before importing an inventory export.

Windowed capture now identifies the `GenshinImpact` process by its window handle rather than requiring the English caption `Genshin Impact`. This lets the scanner bring a window titled `原神` to the front before taking the screenshot. If a capture says the details panel is missing, confirm the game window is visible and use **Capture** again before **Read Stats**.

A later semantic audit found six impossible goblets with `hp_` both as main stat and substat. A screenshot also confirmed that a Geo damage goblet had been exported as `hp_`; its equipped character was missing. The older 2,678-artifact export and any combined GOOD made from it should not be imported as verified data. The scanner now rejects a main stat repeated among substats and requires evidence of the main-stat label instead of accepting a numeric value alone. A manual attempt with the first fix exported zero items because the slot, main stat and equipped character could not be read at that capture size. The updated OCR retry and slot correction replay the supplied full screenshot as a Gladiator's Finale Geo damage goblet at +20 equipped to Ningguang. A visible equipped footer that cannot be identified now rejects the item instead of exporting an empty location. A later live manual capture with the Japanese-window fix exported this exact goblet with the correct main stat, four substats, equipment and lock state. A later full-inventory scan and its recovery are described below.

A previous weapon scan on an inventory showing **173/2000** exported 166 weapons and saved 82 rejected crops. Offline replay identified 76 actual weapon crops and six enhancement materials. After updating the weapon data and OCR rules, all 76 weapon crops read as legal GOOD weapons; the six materials remain rejected. The old scan revisited weapons, so its 166 rows cannot be treated as a complete, deduplicated inventory. Weapon traversal now compares ordered page overlaps using a stable text-area fingerprint. A fresh automatic Japanese scan with the updated executable exported **173 weapons**, matching the game's 173-item count. Its three rejected crops are the three enhancement materials. Every weapon key exists in the bundled pack, all level/ascension and refinement values are legal, and all 105 equipped locations are unique. The custom-named Traveler is exported as `Traveler`. The user confirmed all weapons are locked, consistent with the 173 `lock:true` records. Individual visual verification of every accepted weapon and tests at other resolutions remain outstanding.


A later Japanese scan showed **2,689** inventory items with the minimum rarity set to five stars. It exported 2,576 artifacts and saved 110 rejected panels: 108 five-star artifacts and two artifact enhancement materials. The inventory image showed five lower-rarity artifacts and two stacks of enhancement materials. Their contribution to the displayed count was not established by that image alone; an earlier arithmetic reconciliation was premature. The accepted GOOD had 27 Geo-damage goblets, no main/substat duplicates and no exact duplicate rows. A two-scale original-color numeric retry checked against legal main-stat values, plus two Japanese set-name OCR corrections, recovered all 108 five-star panels offline; the enhancement materials remain rejected. A separate 2,684-row five-star GOOD was generated from the saved panels for review.

The next live run with that numeric fix exported 2,672 five-star artifacts and saved 14 failed panels. Offline replay accepted 12 artifact panels, all present in the earlier recovery candidate but absent from this live GOOD, and rejected the two enhancement materials. The automatic scan now disposes processed capture images and retries failed artifacts against their unchanged original capture with the main OCR engine before saving a redacted diagnostic crop. A second live run with this retry still exported 2,672 and saved 12 artifact failures. The user confirmed the inventory then displayed 2,684 and no lower-rarity artifacts remained. All 12 saved panels replay as valid five-star artifacts, yielding a 2,684-item review GOOD from the latest export. The equipped-character footer is now detected as a broad strip rather than one matching pixel. A redacted retry may be exported only when the original capture had no equipped footer and its readable fields agree with the redacted result. A live scan of this final footer fix and individual visual checks remain pending.

The 2,684-item review GOOD mentioned above is **not ready to import**. A supplied original panel shows one of its recovered artifacts equipped to the female Doll named 瑠珈; the saved rejected crop had removed that owner footer, so the review row wrongly has an empty `location`. The scanner now has optional female and male Doll name fields at the top of **Advanced**, directly below the language selectors; scroll down for the older advanced options. Enter the in-game name of each unlocked Doll; leave an unowned Doll blank. Doll owners are recognized, but the current GOOD consumer's character keys do not include them. Such items are excluded from the standard GOOD and written with their owner and item fields to a separate `*.unsupported-locations.json` file beside the export. Check that file and the game inventory count before importing GOOD.

The later 02:29 scan exported 2,672 standard GOOD artifacts and recorded five Doll-equipped artifacts separately. Seven other artifacts failed because their owner labels could not be resolved. The user supplied the original panels for all seven: five show Xinyan and two show Kujou Sara. Their item fields match the saved rejected crops. A separate, locally kept recovery GOOD now contains 2,679 artifacts, with those seven confirmed owners, plus the five-item Doll sidecar. It has no exact duplicate rows or illegal main/substat collisions. This reconciles 2,684 items **only if the inventory was unchanged**; it is not a complete standard GOOD inventory because the Doll-equipped items remain outside GOOD. The owner OCR fallback now probes brightness thresholds configured by the language pack and requires agreement across reads. All seven supplied panels pass an owner-only offline replay. Checks at other resolutions remain necessary.

The first full live scan with that owner OCR change exported **2,679 standard GOOD artifacts and five Doll-equipped artifacts in the sidecar**, with no saved failure images. All 2,679 item records have the same set, level, slot, main stat, substats and other value fields as the separate recovery GOOD; its seven image-confirmed owner records match exactly. The Doll sidecar is byte-identical to the previous five-item sidecar. No exact GOOD duplicates or basic illegal stat fields were found, and 27 Geo-damage goblets remain. One +20 `DisenchantmentInDeepShadow` plume equipped to Sandrone was incorrectly exported as locked and astral-marked. The user confirmed neither was set, and the supplied inventory panel replays as `lock:false, astralMark:false`. A separate local review GOOD corrects those two flags and matches the prior image-assisted recovery exactly; the original live export is preserved. The scanner now checks lock and mark colors only within their icon regions. The full scan supports complete traversal on this inventory, but accepted records have not all been visually checked, the five Doll items remain outside standard GOOD, and a full live scan with the icon fix remains pending.

The next live scan with the icon-column fix again exported 2,679 standard rows and five Doll-owned sidecar rows, with no failure images. Every item value, the seven image-confirmed owner records, and the sidecar match the prior review files. Status flags are **not yet fully verified**: the Sandrone plume still reads locked, two other items changed from locked to unlocked, and all seven previously reported astral marks disappeared. Supplied panels for the +16 Marechaussee Hunter flower equipped to Lyney and the +20 Scroll of the Hero of Cinder City flower equipped to Traveler confirm both newly unlocked and unmarked statuses. The supplied Sandrone panel contains red/yellow artwork in the icon columns above the level strip; a saved screenshot replay test showed that matching colors in that upper band could set both flags under the icon-column fix. The next revision confines detection to the icon rows beside the level text and requires several matching pixels. This revision passes the saved-panel regression tests, but a live scan with it and checks of actual locked/marked items remain pending.

The 06:35 live scan with the level-row filter again exported 2,679 GOOD rows and five Doll-owned rows with no failures. All item values and the seven image-confirmed owner records match the previous scan, and the sidecar is byte-identical. The Sandrone plume is now `lock:false`, matching its supplied original panel. Seven lock flags changed from true to false relative to the 05:39 scan: this plume and six other equipped artifacts. The export now has 11 locked artifacts and zero astral marks. The six other lock changes and positive detection on a known locked artifact need game-panel checks before these status fields can be called verified.

For analysis, enable **Save OCR diagnostics** in Advanced. Cropped OCR rows and `ocr.jsonl` are written locally to `ScannerFiles/diagnostics`; the scanner does not upload these files. Failed automatic artifact reads also save a local reason JSON and a narrow equipped-owner strip when one was detected. The right side containing the account UID is excluded from the strip. You can replay a saved screenshot without starting Genshin: hold **Shift** while pressing **Read Stats**, select a screenshot, and inspect the result. This path uses the current Game language setting. See [multilingual development and validation](docs/MULTILANGUAGE.md) for known limitations, tests, adding packs and release builds.

The user supplied a panel for the +20 `DisenchantmentInDeepShadow` ATK% sands equipped to Sandrone. Its red lock icon shows that it is locked, although the 06:35 automatic GOOD has `lock:false`. A subsequent manual read with the same build exported this one item with `lock:true`; its other fields match the automatic row. The saved panel also replays as locked at several image scales. An early automatic capture is the likely cause, but the exact timing was not recorded. Automatic scanning now detects the crafted-item banner and recaptures those panels after a short wait before recording the result. It does not infer lock state from the crafted flag. Five other changed lock states and all astral marks still require original-panel checks; the revised automatic capture has not yet been tested in game.

A 07:10 automatic scan with the crafted-panel recapture exported 2,679 standard artifacts and the same five Doll-owned sidecar items. Relative to 06:35, no item values were added or lost, the seven image-confirmed owner rows still match, and the sidecar is byte-identical. The Sandrone crafted sands is now `lock:true`, matching both the manual read and the supplied panel. One other item, a +20 `DisenchantmentInDeepShadow` Elemental Mastery sands equipped to Mitya, changed from locked to unlocked; a supplied current game panel shows gray unlocked and unmarked icons, with matching owner and substats. The user confirmed no manual lock change, so the three earlier `lock:true` readings were false positives. There are no exact duplicate GOOD rows or basic illegal stat fields, and 27 Geo-damage goblets remain. The scan does not establish that every lock or astral mark is correct.

Automatic scanning now also recaptures panels when the first frame contains lock-red or astral-mark-yellow pixels in the control area. This targets transient colored controls without delaying every item. The earlier automatic frames were not saved, so a new live scan is still required to verify this status recheck on Mitya and other items.

For this user's inventory, the user has never applied an artifact star mark. Treat any `astralMark:true` while this inventory remains unmarked as a recognition error requiring review, rather than silently changing it to false. The 07:10 GOOD and five-item Doll sidecar contain zero marked artifacts. This account-specific check must not disable star recognition for other users.

The 07:42 automatic scan exported 2,697 standard GOOD rows plus the same five Doll-owned sidecar rows, while the game still showed 2,684 artifacts. It retained all 2,679 value records from 07:10 but added 18 extra records from the end of the traversal; 16 are exact repeat rows and two repeat the item values with a missing equipped location. The sidecar is byte-identical, and both outputs have zero star-marked artifacts. **Do not import the 07:42 GOOD:** it overcounts by 18. Auto traversal now compares ordered pages using fingerprints of the static name, main-stat and substat text, ignoring animated artwork and delayed owner/status controls. Distinct positions within a page remain separate. The change passes unit tests and a 255-image saved-panel uniqueness check; a new complete live scan is required to verify the count and status fields.

The 08:09 live scan with ordered-page matching exported 2,683 standard GOOD artifacts and the same five Doll-owned sidecar artifacts. It retains all 2,679 previous value records and adds four exact copies of one final-page artifact; the sidecar remains byte-identical. These four are consistent with clicks on the four empty cells after the last occupied cell of the eight-column inventory grid. **Do not import the 08:09 GOOD:** it overcounts by four if the game inventory remains 2,684. Grid equalization now fills internal missed detections while limiting the bottom row to its rightmost observed item. The change passes automated tests but needs another live count check.

The 08:24 live scan with the final-row occupancy fix exported **2,679 standard GOOD artifacts and five Doll-owned sidecar artifacts**, matching the previously reported 2,684 inventory count. Against 07:10, the standard GOOD has zero missing and zero extra complete records, including location, lock, star mark and crafted status. The sidecar is byte-identical. There are no exact duplicate GOOD rows or basic illegal rows; 27 Geo-damage goblets remain, along with 11 locked artifacts and zero star marks. This verifies the count and repeat-record correction on this inventory. Individual visual verification of every artifact and the five Doll locations' lack of standard GOOD support remain outstanding; no 08:24 capture images were saved.

### 日本語版原神での確認

自動スキャンは管理者権限で起動してください。管理者権限なしの手動「画面取得」では、スキャナーを前面に置いたまま原神の一部だけを撮影することがありました。現在は原神のウィンドウを前面に出す処理を試し、失敗した場合は警告を表示して読み取りを無効にします。管理者権限なしでの実機動作は未検証です。

以前の聖遺物 2,678 件の GOOD には、メインとサブに同じ HP% がある不正な杯と、岩元素ダメージ杯を HP% とした誤認識が含まれます。修正版で再スキャンして確認するまで、その出力や旧統合 GOOD は取り込まないでください。

1. 詳細設定で「原神の表示言語」を「日本語（試験的）」にします。スキャナーの表示言語は別に選べます。旅人や放浪者のゲーム内の名前を変更している場合は、メイン画面の名前欄にも入力してください。ドールを解放している場合は、詳細設定の「女性ドールの名前」「男性ドールの名前」にゲーム内の表示名を入力してください。未解放の方は空欄にします。装備先の照合に使います。
2. 原神の画面を従来の手順でキャプチャーします。まずは手動で、未強化 3 枠・4 枠、強化済み、装備中、ロックありの聖遺物と武器を確認してください。
3. 誤認識時は「OCR 診断を保存」を有効にし、`ScannerFiles/diagnostics` の対象行画像とログを確認してください。保存済み画像は Shift +「読み取る」で再読み取りできます。
4. GOOD 出力のキー、レベル、サブステータス、装備先、ロック状態をゲーム画面と照合してください。未検証の実機精度については [検証項目](docs/MULTILANGUAGE.md#actual-game-validation) を参照してください。
5. 同じ起動中に複数回読み取ると結果が蓄積します。全件スキャンをやり直す前にはスキャナーを再起動し、重複したGOODの出力を避けてください。
6. 武器の全件スキャンは日本語版の 173 件で一致を確認しました。別の環境でも、再起動後に武器タブの所持数と GOOD の武器件数を照合し、不一致なら出力を取り込まず保存画像を確認してください。
7. 星 3・星 4 の聖遺物も出力したい場合は、最小レア度を 3 に設定してください。星 5 のみを選んだ場合、所持数表示と GOOD の件数は一致しません。聖遺物強化素材は GOOD の聖遺物に含めません。
OCR-based inventory scanner for Genshin Impact, with both a manual and automatic mode.

### _Please read instructions below before using. Download link for the latest version can be found [here](https://github.com/D1firehail/AdeptiScanner-GI/releases)_

AdeptiScanner requires some tools produced by Microsoft to work, they're commonly used in games so you're likely to already have them.
 - If the scanner throws an error on startup, you may be missing them. [Download links for their installers can be found here](https://docs.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170#visual-studio-2015-2017-2019-and-2022). ***You need both x86 and x64***

## Warnings and important notes
- ***For the automated scanning mode of this program to work, it needs to run as admin.***
- While using the auto mode, the program will take control of your mouse. You can press escape during the scan to pause it. Do not move or use your mouse during auto unless paused.
- According to my interpretation of the [Genshin TOS](https://genshin.mihoyo.com/en/company/terms), use of this scanner should be allowed as I do not believe it causes an unfair competitive advantage. To my knowledge, nobody has gotten in trouble for the use of this or similar programs so far, but if you're worried about it I suggest avoiding the auto mode.
- AdeptiScanner relies on specific colour values to identify the contents of the image
    - Anything that changes in-game colours can mess up the results. Examples of programs/features that can interfere is Reshade, Windows Night Light, F.lux, Nvidia Filters and Colourblind compensation tools.
    - Image sharpening also affects colours in this way. The most common example of this is "Radeon Image Sharpening" in AMD Radeon Software.

## Updating for a new version
- There's an optional in-app update checker, which can notify you of game data updates and scanner updates
  - Game data updates can be handled with a single click
  - Scanner updates will open the download page for the new version, and export your settings so the new version can import them next time you run it
- You can manually update game data by replacing the `ArtifactInfo.json` file inside `ScannerFiles`with an updated one. Latest version can be found [here](https://raw.githubusercontent.com/D1firehail/AdeptiScanner-GI/master/AdeptiScanner%20GI/ScannerFiles/ArtifactInfo.json)

## Weapon Mode
- Weapon mode is used the same way as regular (Artifact) mode
- Sorting your weapon list by level is recommended, to avoid missing low-rarity weapons you actually care about
- Weapon auto scan skips an ordered overlap between adjacent pages and stops after two consecutive screens with no new weapons. Check the GOOD weapon count against the in-game inventory count; enhancement materials shown after weapons are intentionally rejected.

## Character import via enka.network
1. (optional) Scan your artifacts and/or weapons
   - This lets AdeptiScanner show which characters you own but haven't imported yet
2. Make sure your profile showcase is set to show character details
   - If you changed this setting, exit to title screen and then go back in to quickly refresh your showcase data
3. Open the `Characters` tab in AdeptiScanner, enter your UID and click Fetch
4. Change your showcased characters and repeat from step 3.
   - If you followed step 1, the text box below the Fetch button should show a list of characters you've yet to import but own according to your artifact/weapon scan results
   - You can exit to title screen and then go back in to quickly refresh your showcase data


## How to prepare for scanning
1. Setting the game to windowed mode with a resolution of 1600x900 is recommended, but not required
   - Other aspect ratios and resolutions are likely to work, but not tested to the same degree
   - Fullscreen mode works, but requires the `Advanced ` -> `Process handle features` setting to be enabled (**Enabled by default**)
2. Open the artifact section on your main backpack and select a 5 star artifact with a full length item description
3. Press "Capture"
    - Make sure the preview matches the good example, if it doesn't, try moving your camera around a bit in-game to change the background and repeat again from step 2 ![something like this](https://github.com/D1firehail/AdeptiScanner-GI/blob/master/Capture-example.png?raw=true)
5. Enter your in-game name / traveler name in the `Traveler Name` text box.
    - Not entering this will cause any scanned artifacts that are equipped on your Traveler to be incorrectly detected as either equipped on the wrong character or not equipped at all
    - There is an equivalent setting for Wanderer name

You're now ready for manual or automatic artifact scanning

### Manual scanning
1. Follow the instructions under `How to prepare for scanning`. Do not move the game window and do not cover the captured area while scanning
2. Select the artifact you wish to scan and press the `Read Stats` button
    - The scanner is mainly tested for 4 and 5 star artifacts. While it has the information about all tiers of artifacts, it may be unable to read some lower tier ones
3. Repeat step 2 for every artifact you wish to manually scan

### Automated scanning
- While using the auto mode, the program will take control of your mouse. You can press escape during the scan to pause it.
- Do not move or use your mouse during auto unless paused.
- Automated scanning will only work properly if this program is being run as admin
- Automated scanning will scroll through your entire artifact inventory, filtering is applied on export
1. Follow the instructions under `How to prepare for scanning`
2. Scroll your artifact list so the **stars** for the **top row** and the **white/beige label** for the **bottom row** are **both fully visible** with some margin. ![something like this](https://github.com/D1firehail/AdeptiScanner-GI/blob/master/scroll-example.png?raw=true)
3. Press the `Start Auto` button
    - During the scan, you can press the escape button on your keyboard to pause it
    - `Resume` will make the scanner resume the scan
    - `Stop after processing` will make the scanner stop scrolling through new artifacts immediately, but finish processing all scanned ones
    - `Stop now` will make the scanner immediately exit automated scanning, not saving any scanner artifacts
4. The scanner will automatically stop once it thinks it's done scrolling through the artifact list or finds an artifact with identical stats to a previous one.
   - If this happens too early (for example, due to two artifacts being identical), you can manually scroll to the next screen and press `Start Auto`. Results of the previous run is not automatically deleted.

### Exporting results
1. Scan artifacts using manual, automatic scanning or a combination of the two
2. Configure the `Export Filters` section according to your wishes
    - You can use a template file that everything except artifact details will be copied from. To do this, place a GOOD-format json in the `ScannerFiles` folder and rename it to `ExportTemplate.json`    
    - If you wish, you can combine the artifacts of multiple GOOD-format jsons with the `Advanced` -> `Load Artifact File` button. There is no duplicate detection when doing this
3. Press the `Export Results` button, your results will be placed in a timestamped file in the `ScannerFiles` folder
    - You can change your export filters and press the export button more than once if you so wish, each export will appear as a separate file

## Special information when not running as admin or without Process handle features
<details>
  <summary> Click to expand</summary>
  
### Under these conditions, the following extra requirements apply
- Fullscreen-mode genshin is not supported
- The capture process cannot automatically switch focus to the game, as such the game window must not be covered during the capture process or any other feature that scans the game window
- To capture the game, it must be on your primary monitor, cover the middle of said screen , and have a visible white window header (can be "faked" using notepad or similar)
- Example image of meeting these conditions on a 1080p monitor 
![Example window position for 1080p monitor](https://github.com/D1firehail/AdeptiScanner-GI/blob/master/1080p-example.png?raw=true)

</details>

## How to contact
- Create an issue or pull request on this repo
- I haven't created a discord, as I have no idea how much interest there will be. If one is needed in the future I'll create one
- I'm in the community-created [Genshin Dev Discord](https://discord.gg/CnmeBYSHaC), same username as on here
- I'm also in the [Genshin Optimizer Discord](https://discord.com/invite/CXUbQXyfUs). Feel free to @ me for smaller issues, but for longer things it's better to stick to the Genshin Dev discord or DMing me

## Acknowledgements
- Character importing relies on the API [Enka.Network](https://enka.network/)
- Some functions used are heavily based on code from [WFInfo](https://github.com/WFCD/WFinfo), an OCR-based companion program for Warframe
- The tesseract model used was trained and provided by the creator of [this similar program](https://github.com/Andrewthe13th/Genshin_Scanner)
- The main purpose of this scanner is to more easily import your artifacts into [Genshin Optimizer](https://frzyc.github.io/genshin-optimizer/), but it should be compatible with any other program that uses the GOOD format
