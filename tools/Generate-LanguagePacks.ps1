param(
    [Parameter(Mandatory = $true)][string]$GenshinOptimizerRoot,
    [string]$ScannerRoot = (Join-Path $PSScriptRoot '..\AdeptiScanner GI\ScannerFiles'),
    [string]$ConfigPath = (Join-Path $PSScriptRoot 'language-config.json')
)
$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $ScannerRoot 'ArtifactInfo.json') -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
$config = Get-Content $ConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
$destination = Join-Path $ScannerRoot 'languages'
New-Item -ItemType Directory -Force -Path $destination | Out-Null

foreach ($id in $config.Keys) {
    $meta = $config[$id]
    $useSourceNames = [bool]$meta.sourceFallback
    $localeRoot = Join-Path $GenshinOptimizerRoot "libs/gi/dm-localization/assets/locales/$id"
    if (!$useSourceNames -and !(Test-Path -LiteralPath $localeRoot)) { throw "Missing GO locale: $id" }
    $pack = [ordered]@{
        id = $id; displayName = $meta.displayName; ocrModel = $meta.ocrModel
        status = $meta.status; equippedPrefix = $meta.equippedPrefix; equippedSuffix = $meta.equippedSuffix
        sourceFallback = $meta.sourceFallback; rowPageSegMode = $meta.rowPageSegMode
        textRowPadding = $meta.textRowPadding; minSimilarity = $meta.minSimilarity
        retrySubstatsOnOriginalImage = $meta.retrySubstatsOnOriginalImage ?? $false
        mainStatLabelThresholds = $meta.mainStatLabelThresholds ?? @()
        mainStatLabelStartRatio = $meta.mainStatLabelStartRatio ?? 0.035
        mainStatLabelWidthRatio = $meta.mainStatLabelWidthRatio ?? 0.39
        decimalSeparator = $meta.decimalSeparator; groupSeparator = $meta.groupSeparator
        unactivatedSuffix = $meta.unactivatedSuffix; pieces = $meta.pieces
        stats = @{}; sets = @{}; artifactNames = @{}; characters = @{}; weapons = @{}
        ocrReplacements = $meta.ocrReplacements ?? @{}
        weaponAliases = $meta.weaponAliases ?? @{}
    }
    if (!$useSourceNames) {
        $statLabels = Get-Content (Join-Path $localeRoot 'statKey_gen.json') -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
        $setLabels = Get-Content (Join-Path $localeRoot 'artifactNames_gen.json') -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
        $charLabels = Get-Content (Join-Path $localeRoot 'charNames_gen.json') -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
    }
    foreach ($tier in $source.ArtifactTiers) {
        foreach ($stat in @($tier.data.MainStats) + @($tier.data.Substats)) {
            foreach ($entry in $stat.name.GetEnumerator()) {
                if ($useSourceNames) { $pack.stats[$entry.Value] = $entry.Key.TrimEnd('%') }
                else {
                    if (!$statLabels.ContainsKey($entry.Value)) { throw "Missing $id stat $($entry.Value)" }
                    $pack.stats[$entry.Value] = $statLabels[$entry.Value]
                }
            }
        }
        foreach ($set in $tier.data.Sets) {
            foreach ($entry in $set.name.GetEnumerator()) {
                if ($useSourceNames) { $pack.sets[$entry.Value] = $entry.Key }
                else {
                    if (!$setLabels.ContainsKey($entry.Value)) { throw "Missing $id set $($entry.Value)" }
                    $pack.sets[$entry.Value] = $setLabels[$entry.Value]
                }
            }
        }
    }
    foreach ($setKey in $pack.sets.Keys) {
        $path = Join-Path $localeRoot "artifact_$($setKey)_gen.json"
        if (!(Test-Path -LiteralPath $path)) { throw "Missing $id artifact names for $setKey" }
        $artifactLocale = Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
        foreach ($piece in $artifactLocale.pieces.GetEnumerator()) {
            if ($piece.Value.name) {
                $compositeKey = '{0}:{1}' -f $setKey, $piece.Key
                $pack.artifactNames[$compositeKey] = $piece.Value.name
            }
        }
    }
    foreach ($character in $source.Characters) {
        foreach ($entry in $character.name.GetEnumerator()) {
            if ($useSourceNames) { $pack.characters[$entry.Value] = $entry.Key }
            elseif ($charLabels.ContainsKey($entry.Value)) { $pack.characters[$entry.Value] = $charLabels[$entry.Value] }
            elseif ($meta.characterOverrides -and $meta.characterOverrides.ContainsKey($entry.Value)) { $pack.characters[$entry.Value] = $meta.characterOverrides[$entry.Value] }
            else { throw "Missing $id character $($entry.Value)" }
        }
    }
    foreach ($weapon in $source.Weapons) {
        if ($useSourceNames) { $pack.weapons[$weapon.key] = $weapon.name }
        else {
            $path = Join-Path $localeRoot "weapon_$($weapon.key)_gen.json"
            if (!(Test-Path -LiteralPath $path)) { throw "Missing $id weapon $($weapon.key)" }
            $weaponLocale = Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
            $pack.weapons[$weapon.key] = $weaponLocale.name
        }
    }
    $pack | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $destination "$id.json") -Encoding UTF8
    Write-Output "$id`: $($pack.sets.Count) sets, $($pack.characters.Count) characters, $($pack.weapons.Count) weapons"
}
