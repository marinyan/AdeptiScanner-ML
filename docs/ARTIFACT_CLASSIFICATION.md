# 聖遺物の分類（試験機能）

スキャナーの **分類** タブで、保存済みの `*.GOOD.json` を選び、**分類レポートを作成** を押します。標準のルールファイルは `ScannerFiles/classification-rules.json` です。GOODと同じ場所に `*.classification.json` と `*.classification.csv` を作成します。GOOD、原神の装備、ロック、星印は変更しません。管理者権限やゲームの起動も不要です。

同じ接頭辞の `*.unsupported-locations.json` があれば、GOODに入れられないドール装備品も別の `source: unsupportedLocation` として分類します。件数は `goodArtifactCount` と `unsupportedLocationCount` に分けて表示します。武器は分類しません。出力を開く際は、CSVをExcelなどで、JSONをテキストエディタで開けます。

## 分類の意味

| カテゴリ | 意味 |
| --- | --- |
| `excellent` | **優秀候補**。明示ルールに一致した参考評価。装備適性の確定ではない。 |
| `character` | **特定キャラクター向き**。ルールの `targetCharacters` に候補名を記録する。 |
| `hold` | **保留**。標準では+4未満で、今後のサブステータスの伸びを見ていないもの。 |
| `discardCandidate` | **廃棄候補**。ユーザーが明示ルールを追加した場合だけ使う。自動廃棄はしない。 |
| `review` | **要確認**。未一致、同優先度のルール競合、または保護中の廃棄候補。 |

初期ルールは、5つ星・+20の花または羽で、会心率・会心ダメージの両方があり、攻撃型スコアが35以上のものだけを `excellent` にします。これは[提示された聖遺物スコアの記事](https://gensakuwomitai.net/genshin-seiibutsu/)の花・羽の「優良」目安を参考にした**候補抽出**です。キャラクターごとのメインステータス、セット、必要な元素チャージ、パーティー内の役割は調べていません。スコアの高低だけで廃棄を決めません。

初期ルールが一致しない+4未満は `hold`、残りは `review` です。装備中・ロック中・星印付き・エリクシル製は、仮に廃棄ルールへ一致しても `review` に戻します。初期ルールには `character` と `discardCandidate` の判定はありません。

## スコア

レポートの `scores` とCSVのスコア列は、**現在表示されている有効なサブステータス**から算出します。未開放の4枠目は合算しません。スコアは途中レベルでも記録しますが、記事の目安と比較するのは+20品に限定してください。

```text
critValue = 会心率 × 2 + 会心ダメージ
attack    = critValue + 攻撃力%
hp        = critValue + HP%
defense   = critValue + 防御力%
mastery   = critValue + 元素熟知 × 0.5
recharge  = critValue + 元素チャージ効率%
```

表示される5種類のスコアは異なる役割の仮定です。最大値をその聖遺物の総合評価として使わないでください。メインステータスやセットを考慮したダメージ計算でもありません。

## ルールを追加する

`classification-rules.json` をコピーして編集し、**分類** タブの「分類ルール」でそのコピーを選びます。`schemaVersion` は `1`、`rules` は配列です。各ルールには重複しない `id`、`category`、説明文 `reason`、条件 `when` が必要です。`priority` は省略時0で、大きい数を優先します。同じ最大優先度で異なるカテゴリが一致すると `review` になります。

たとえば次のルールは、一致品を Fischl 向きの候補として記録します。これは**書式例**であり、実際のビルド推奨ではありません。

```json
{
  "id": "example-for-fischl",
  "category": "character",
  "priority": 50,
  "reason": "ユーザーが指定したFischl候補条件に一致",
  "targetCharacters": ["Fischl"],
  "when": {
    "setKeys": ["GoldenTroupe"],
    "slotKeys": ["flower", "plume"],
    "substatsAll": ["critRate_", "critDMG_"],
    "minLevel": 20
  }
}
```

指定できる条件は `setKeys`、`slotKeys`、`mainStatKeys`、`ownerKeys`、`minLevel`、`maxLevel`、`minRarity`、`maxRarity`、`equipped`、`locked`、`marked`、`crafted`、`hasUnactivatedSubstats`、`includeUnactivatedSubstats`、`substatsAll`、`substatsAny`、`substatsAnyMin`、`substatValuesMin`、`critValueMin`、`scoreProfile`、`scoreMin` です。複数条件はすべて満たす必要があります。`substatsAnyMin` は `substatsAny` と組にします。`scoreProfile` は `attack`、`hp`、`defense`、`mastery`、`recharge` のいずれかで、`scoreMin` と組にします。`includeUnactivatedSubstats` は条件照合にだけ影響し、レポートのスコアには未開放値を足しません。

名称は表示言語ではなくGOODの共通キーを使います。`targetCharacters` は分類結果に表示する候補名で、GOODの `location` を変更しません。JSONではキーや数値に誤りがあると実行時にエラーになります。元の初期ルールを上書きせず、別名で保存することを勧めます。

## 同一数値の聖遺物と制約

GOODにはアイテム固有IDやゲーム内の座標がありません。`source` と0始まりの `sourceIndex` は**その出力内の行**を指します。同じセット・部位・数値の複数品は、GOOD上では装備先・ロック等の既知の違いだけで区別できます。次回スキャンで行番号が変わり得るため、このレポートをゲーム内で自動ロック／星印付けする指示には使用できません。分類からゲーム操作に進む際は、対象を画面上で再確認する仕組みが別途必要です。

OCR誤認識がGOODに残っていれば、分類結果にも反映されます。分類結果はスキャンの正しさを証明しません。+4以上の品は、明示ルールがない限りほぼ `review` になります。

## 開発時の確認

```powershell
dotnet run --project 'AdeptiScanner.Tests' -c Release -- 'AdeptiScanner GI/ScannerFiles'
dotnet run --project 'AdeptiScanner.Tests' -c Release --no-build -- --classify '<input.GOOD.json>' 'AdeptiScanner GI/ScannerFiles/classification-rules.json' 'artifacts/classification-check/report'
```

2番目のコマンドは同名のドール装備品ファイルを自動検出し、指定した出力接頭辞にJSONとCSVを作成します。レポートは個人のインベントリを含むため、Gitに追加しないでください。
