import fs from 'node:fs'
import path from 'node:path'

const goRoot = process.argv[2]
if (!goRoot) throw new Error('Usage: node tools/Sync-GameNames.mjs <genshin-optimizer-root>')

const scannerRoot = path.resolve('AdeptiScanner GI/ScannerFiles')
const localeRoot = path.join(goRoot, 'libs/gi/dm-localization/assets/locales/en')
const readJson = (file) => JSON.parse(fs.readFileSync(file, 'utf8'))
const approved = readJson('tools/current-game-names.json')
const info = readJson(path.join(scannerRoot, 'ArtifactInfo_readable.json'))
const setNames = readJson(path.join(localeRoot, 'artifactNames_gen.json'))
const charNames = readJson(path.join(localeRoot, 'charNames_gen.json'))
const weaponRoot = path.join(goRoot, 'libs/gi/stats/Data/Weapons')
const weaponCurves = readJson(path.join(weaponRoot, 'expCurve.json'))
const fiveStar = info.ArtifactTiers.find((tier) => tier.rarity === 5)
if (!fiveStar) throw new Error('Missing five-star artifact tier')

const existingSets = new Set(info.ArtifactTiers.flatMap((tier) =>
  tier.data.Sets.flatMap((set) => Object.values(set.name))))
for (const key of approved.artifactSets) {
  if (!setNames[key]) throw new Error(`Missing English artifact set name: ${key}`)
  if (!existingSets.has(key)) fiveStar.data.Sets.push({ name: { [setNames[key]]: key } })
}

const existingCharacters = new Set(info.Characters.flatMap((character) =>
  Object.values(character.name)))
for (const key of approved.characters) {
  if (!charNames[key]) throw new Error(`Missing English character name: ${key}`)
  if (!existingCharacters.has(key)) info.Characters.push({ name: { [charNames[key]]: key } })
}

const existingWeapons = new Set(info.Weapons.map((weapon) => weapon.key))
for (const key of approved.weapons ?? []) {
  const english = readJson(path.join(localeRoot, `weapon_${key}_gen.json`)).name
  if (!english) throw new Error(`Missing English weapon name: ${key}`)
  if (existingWeapons.has(key)) continue
  const category = ['Bow', 'Catalyst', 'Claymore', 'Polearm', 'Sword']
    .find((type) => fs.existsSync(path.join(weaponRoot, type, key, 'data.json')))
  if (!category) throw new Error(`Missing weapon stats: ${key}`)
  const weapon = readJson(path.join(weaponRoot, category, key, 'data.json'))
  const curve = weaponCurves[weapon.mainStat.curve]
  const bonus = weapon.ascensionBonus?.atk
  if (!curve || !bonus) throw new Error(`Incomplete weapon stats: ${key}`)
  const stats = []
  for (let level = 1; level < Math.min(curve.length, 91); level++) {
    const ascension = level >= 80 ? 6 : level >= 70 ? 5 : level >= 60 ? 4
      : level >= 50 ? 3 : level >= 40 ? 2 : level >= 20 ? 1 : 0
    const baseAtk = (asc) => Math.round(weapon.mainStat.base * curve[level] + bonus[asc]).toString()
    stats.push({ level, baseAtk: baseAtk(ascension), ascension })
    if ([20, 40, 50, 60, 70, 80].includes(level))
      stats.push({ level, baseAtk: baseAtk(ascension - 1), ascension: ascension - 1 })
  }
  info.Weapons.push({ name: english, key, rarity: weapon.rarity, stats })
  existingWeapons.add(key)
}

const languageConfig = readJson('tools/language-config.json')
for (const [id, config] of Object.entries(languageConfig)) {
  const packPath = path.join(scannerRoot, 'languages', `${id}.json`)
  const pack = readJson(packPath)
  const locale = path.join(goRoot, 'libs/gi/dm-localization/assets/locales', id)
  const localizedSets = readJson(path.join(locale, 'artifactNames_gen.json'))
  const localizedCharacters = readJson(path.join(locale, 'charNames_gen.json'))
  pack.displayName = config.displayName
  pack.status = config.status
  pack.equippedPrefix = config.equippedPrefix
  pack.equippedSuffix = config.equippedSuffix
  pack.ocrReplacements = config.ocrReplacements ?? {}
  pack.weaponAliases = config.weaponAliases ?? {}
  for (const key of approved.artifactSets) {
    if (!localizedSets[key]) throw new Error(`Missing ${id} artifact set: ${key}`)
    pack.sets[key] = localizedSets[key]
    const artifact = readJson(path.join(locale, `artifact_${key}_gen.json`))
    for (const [slot, piece] of Object.entries(artifact.pieces)) {
      if (!piece.name) throw new Error(`Missing ${id} artifact piece: ${key}:${slot}`)
      pack.artifactNames[`${key}:${slot}`] = piece.name
    }
  }
  for (const key of approved.characters) {
    if (!localizedCharacters[key]) throw new Error(`Missing ${id} character: ${key}`)
    pack.characters[key] = localizedCharacters[key]
  }
  for (const key of approved.weapons ?? []) {
    const localized = readJson(path.join(locale, `weapon_${key}_gen.json`)).name
    if (!localized) throw new Error(`Missing ${id} weapon: ${key}`)
    pack.weapons[key] = localized
  }
  fs.writeFileSync(packPath, JSON.stringify(pack, null, 2) + '\n')
}

fs.writeFileSync(path.join(scannerRoot, 'ArtifactInfo_readable.json'),
  JSON.stringify(info, null, 2) + '\n')
fs.writeFileSync(path.join(scannerRoot, 'ArtifactInfo.json'), JSON.stringify(info))
console.log(`Synced ${approved.artifactSets.length} artifact sets, ${approved.characters.length} characters and ${approved.weapons?.length ?? 0} weapons`)
