using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AdeptiScanner_GI
{
    #region IParsable stuff
    public interface IParsableData
    {
        string GetPlainText();
    }

    public readonly record struct SimpleParsable(string Text) : IParsableData
    {
        public string GetPlainText() => Text;
    }

    public readonly record struct PieceData(string Text, string StatKey) : IParsableData
    {
        public string GetPlainText() => Text;
    }

    public readonly record struct CharacterNameData(string Text, string Key) : IParsableData
    {
        public string GetPlainText() => Text;
    }

    public readonly record struct ArtifactLevelData(string Text, int Key) : IParsableData
    {
        public string GetPlainText() => Text;
    }

    public readonly record struct ArtifactMainStatData(string Text, string StatKey, double StatValue, int Level) : IParsableData
    {
        public string GetPlainText() => Text;
    }

    public readonly record struct ArtifactSubStatData(string Text, string StatKey, double StatValue, int MinRolls, int MaxRolls, bool IsUnactivated) : IParsableData
    {
        public string GetPlainText() => Text;
    }

    public readonly record struct ArtifactSetData(string Text, string Key) : IParsableData
    {
        public string GetPlainText() => Text;
    }

    public readonly record struct ArtifactNameData(string Text, string SetKey, string SlotKey) : IParsableData
    {
        public string GetPlainText() => Text;
    }

    public readonly record struct WeaponNameData(string Text, string Key, int Rarity) : IParsableData
    {
        public string GetPlainText() => Text; // weapons currently only parse the GOOD name and assumes it's close enough to the english name
    }

    public readonly record struct WeaponLevelAndAscensionData(string BaseAtk, int Level, int Ascension) : IParsableData
    {
        public string GetPlainText() => BaseAtk;
    }

    #endregion

    public class Database
    {
        public static string appDir = Path.Join(Application.StartupPath, "ScannerFiles");
        public static string appdataPath = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AdeptiScanner");
        public static string programVersion = "3.0.0";
        public static string dataVersion = "X.XX";
        //These get filled on startup by other file
        public static List<PieceData> Pieces = new List<PieceData>();
        public static List<CharacterNameData> Characters = new List<CharacterNameData>();
        private static readonly HashSet<string> GoodCharacterKeys = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, CharacterNameData> DefaultCharacterNames = new(StringComparer.Ordinal);
        // These game characters are not in the current GOOD consumer's location keys.
        private static readonly HashSet<string> UnsupportedGoodLocations = new(StringComparer.Ordinal)
        { "Manekina", "Manekin" };
        public static List<ArtifactLevelData> ArtifactLevels = new List<ArtifactLevelData>();
        public static Database[] rarityData = new Database[5];
        public static List<WeaponNameData> WeaponNames = new List<WeaponNameData>();
        public static List<ArtifactNameData> ArtifactNames = new();
        public static Dictionary<WeaponNameData, List<WeaponLevelAndAscensionData>> WeaponLevels = new Dictionary<WeaponNameData, List<WeaponLevelAndAscensionData>>();

        public static Dictionary<int, string> CharacterNames = new Dictionary<int, string>();
        public static Dictionary<string, string> SkillTypes = new Dictionary<string, string>();
        private static readonly ConcurrentDictionary<string, string> NormalizedCandidates = new();



        public List<ArtifactMainStatData> MainStats = new List<ArtifactMainStatData>();
        public List<ArtifactSubStatData> Substats = new List<ArtifactSubStatData>();
        public List<ArtifactSetData> Sets = new List<ArtifactSetData>();

        public Database()
        {

        }


        /// <summary>
        /// Get Levenshtein Distance between two strings, taken from WFInfo and slightly modified
        /// </summary>
        /// <param name="s">One of the words to compare</param>
        /// <param name="t">Second word to compare</param>
        /// <returns>Levenshtein distance between <paramref name="s"/> and <paramref name="t"/>, after some filtering</returns>
        public static int LevenshteinDistance(string s, string t)
        {
            // Levenshtein Distance determines how many character changes it takes to form a known result
            // For more info see: https://en.wikipedia.org/wiki/Levenshtein_distance
            return LevenshteinDistanceNormalized(LanguagePack.Current.Normalize(s), LanguagePack.Current.Normalize(t));
        }

        private static int LevenshteinDistanceNormalized(string s, string t)
        {
            int n = s.Length;
            int m = t.Length;
            int[,] d = new int[n + 1, m + 1];

            if (n == 0 || m == 0)
                return n + m;

            d[0, 0] = 0;

            int count = 0;
            for (int i = 1; i <= n; i++)
                d[i, 0] = (s[i - 1] == ' ' ? count : ++count);

            count = 0;
            for (int j = 1; j <= m; j++)
                d[0, j] = (t[j - 1] == ' ' ? count : ++count);

            for (int i = 1; i <= n; i++)
                for (int j = 1; j <= m; j++)
                {
                    // deletion of s
                    int opt1 = d[i - 1, j];
                    if (s[i - 1] != ' ')
                        opt1++;

                    // deletion of t
                    int opt2 = d[i, j - 1];
                    if (t[j - 1] != ' ')
                        opt2++;

                    // swapping s to t
                    int opt3 = d[i - 1, j - 1];
                    if (t[j - 1] != s[i - 1])
                        opt3++;
                    d[i, j] = Math.Min(Math.Min(opt1, opt2), opt3);
                }



            return d[n, m];
        }

        /// <summary>
        /// Get closest match according to Levenshtein Distance, taken from WFInfo but slightly modified
        /// </summary>
        /// <param name="rawText">Word to find match for</param>
        /// <param name="validText">List of words to match against</param>
        /// <param name="dist">Levenshtein distance to closest match</param>
        /// <returns>Closest matching word</returns>
        public static string FindClosestMatch<T>(string rawText, List<T> validText, out T? result, out int dist) where T : struct, IParsableData
        {
            string lowest = "ERROR";
            dist = 9999;
            result = null;
            string normalizedRaw = LanguagePack.Current.Normalize(rawText);

            for (int i = 0; i < validText.Count; i++)
            {
                string validWord = validText[i].GetPlainText();
                string normalizedCandidate = NormalizedCandidates.GetOrAdd(validWord, LanguagePack.Current.Normalize);
                int val = LevenshteinDistanceNormalized(normalizedCandidate, normalizedRaw);
                if (val < dist)
                {
                    result = validText[i];
                    dist = val;
                    lowest = validWord;
                }
                else if (val == dist && (!result.HasValue || !validText[i].Equals(result.Value)))
                {
                    // Equal scoring different words cannot be selected safely.
                    result = null;
                    lowest = "ERROR";
                }
            }
            return lowest;
        }


        void ReadMainStats(JArray mainStats)
        {
            foreach (JObject mainStat in mainStats)
            {
                foreach (KeyValuePair<string, JToken> statNameTup in mainStat["name"].ToObject<JObject>())
                {
                    string statName = statNameTup.Key;
                    string statKey = statNameTup.Value.ToObject<string>();

                    List<double> statValues = mainStat["value"].ToObject<List<double>>();
                    for (int i = 0; i < statValues.Count; i++) 
                    { 
                        double statValue = statValues[i];
                        string localizedName = LanguagePack.Current.Name(LanguagePack.Current.Stats, statKey, statName.TrimEnd('%'));
                        if (localizedName == null) continue;
                        string text = localizedName + LanguagePack.Current.FormatNumber(statValue, 0);
                        if (statKey.EndsWith("_"))
                        {
                            text = localizedName + LanguagePack.Current.FormatNumber(statValue, 1) + "%";
                        }
                        MainStats.Add( new ArtifactMainStatData(text, statKey, statValue, i));
                        //Console.WriteLine(text + " ---- " + statValue);
                    }
                }
            }
        }

        void readSubstats(JArray substats)
        {
            foreach (JObject substat in substats)
            {
                foreach (KeyValuePair<string, JToken> statNameTup in substat["name"].ToObject<JObject>())
                {
                    string statName = statNameTup.Key;
                    string statKey = statNameTup.Value.ToObject<string>();
                    string localizedName = LanguagePack.Current.Name(LanguagePack.Current.Stats, statKey, statName.TrimEnd('%'));
                    if (localizedName == null) continue;
                    List<int> baserolls = new List<int>();
                    List<(int Value, int Rolls)> rolls = new();
                    foreach (double statValue in substat["rolls"].ToObject<List<double>>())
                    {
                        baserolls.Add((int)(statValue * 100));
                        rolls.Add(((int)(statValue * 100), 1));

                    }

                    int start = 0;
                    int stop = rolls.Count;
                    for (int i = 0; i < 5; i++)
                    {
                        for (int j = start; j < stop; j++)
                        {
                            foreach (int value in baserolls)
                            {
                                int tmp = rolls[j].Value + value;
                                rolls.Add((tmp, rolls[j].Rolls + 1));
                            }
                        }
                        start = stop;
                        stop = rolls.Count;
                    }
                    Dictionary<string, (double ValueDouble, int MinRolls, int MaxRolls)> processedRolls = new();
                    foreach (var roll in rolls)
                    {
                        int value_int = roll.Value;
                        int rollCount = roll.Rolls;
                        double value = value_int / 100.0 + 0.001;
                        string text = localizedName + LanguagePack.Current.FormatNumber(value, 0);
                        if (statKey.EndsWith("_"))
                        {
                            text = localizedName + LanguagePack.Current.FormatNumber(value, 1) + "%";
                            value = Math.Round(value, 1);
                        } else
                        {
                            value = Math.Round(value, 0);
                        }

                        int maxRolls = rollCount;
                        int minRolls = rollCount;

                        if (processedRolls.TryGetValue(text, out var entry))
                        {
                            maxRolls = Math.Max(entry.MaxRolls, maxRolls);
                            minRolls = Math.Min(entry.MinRolls, minRolls);
                        }

                        if (maxRolls < minRolls)
                        {
                            throw new Exception("Min/Max rolls for a given display value failed sanity check");
                        }
                        processedRolls[text] = (value, minRolls, maxRolls);
                    }

                    foreach(var processedRoll in processedRolls)
                    {
                        string text = processedRoll.Key;
                        int minRolls = processedRoll.Value.MinRolls;
                        int maxRolls = processedRoll.Value.MaxRolls;
                        double value = processedRoll.Value.ValueDouble;

                        Substats.Add(new ArtifactSubStatData(text, statKey, value, minRolls, maxRolls, false));
                        if (minRolls == 1 && maxRolls == 1)
                        {
                            Substats.Add(new ArtifactSubStatData(text + LanguagePack.Current.UnactivatedSuffix, statKey, value, minRolls, maxRolls, true));
                        }
                    }
                }
            }
        }

        void readSets(JArray sets)
        {
            foreach (JObject set in sets)
            {
                foreach (KeyValuePair<string, JToken> statNameTup in set["name"].ToObject<JObject>())
                {
                    string statName = statNameTup.Key;
                    string statKey = statNameTup.Value.ToObject<string>();
                    string text = LanguagePack.Current.Name(LanguagePack.Current.Sets, statKey, statName);
                    if (text == null) continue;
                    Sets.Add(new ArtifactSetData(text, statKey));
                }
            }
        }

        static void readCharacters(JArray characters)
        {
            foreach (JObject character in characters)
            {
                foreach (KeyValuePair<string, JToken> statNameTup in character["name"].ToObject<JObject>())
                {
                    string statName = statNameTup.Key;
                    string statKey = statNameTup.Value.ToObject<string>();
                    string name = LanguagePack.Current.Name(LanguagePack.Current.Characters, statKey, statName);
                    if (name == null) continue;
                    string text = LanguagePack.Current.EquippedPrefix + name + LanguagePack.Current.EquippedSuffix;
                    CharacterNameData entry = new(text, statKey);
                    Characters.Add(entry);
                    DefaultCharacterNames[statKey] = entry;
                    GoodCharacterKeys.Add(statKey);
                    //Console.WriteLine(text);
                }
            }
        }

        static void readPieces(JArray pieces)
        {
            foreach (JObject piece in pieces)
            {
                foreach (KeyValuePair<string, JToken> statNameTup in piece["name"].ToObject<JObject>())
                {
                    string statName = statNameTup.Key;
                    string statKey = statNameTup.Value.ToObject<string>();
                    string text = LanguagePack.Current.Name(LanguagePack.Current.Pieces, statKey, statName);
                    if (text == null) continue;
                    Pieces.Add(new PieceData(text, statKey));
                    //Console.WriteLine(text);
                }
            }
        }

        static void readEnka(JArray enka)
        {
            foreach (JObject data in enka)
            {
                if (data["name"].ToObject<string>().Equals("charNames") )
                {
                    CharacterNames = data["data"].ToObject<Dictionary<int, string>>();
                }

                if (data["name"].ToObject<string>().Equals("skillTypes"))
                {
                    SkillTypes = data["data"].ToObject<Dictionary<string, string>>();
                }
            }
        }

        static void readWeapons(JArray weapons)
        {
            foreach (JObject weapon in weapons)
            {
                string name = LanguagePack.Current.Name(LanguagePack.Current.Weapons, weapon["key"].ToObject<string>(), weapon["name"].ToObject<string>());
                if (name == null) continue;
                string key = weapon["key"].ToObject<string>();
                int rarity = weapon["rarity"].ToObject<int>();
                WeaponNameData nameData = new WeaponNameData(name, key, rarity);
                WeaponNames.Add(nameData);

                List<JObject> stats = weapon["stats"].ToObject<List<JObject>>();
                List<WeaponLevelAndAscensionData> levelsAndAscensions = new List<WeaponLevelAndAscensionData>();

                foreach (var statPoint in stats)
                {
                    string baseAtk = statPoint["baseAtk"].ToObject<string>();
                    int level = statPoint["level"].ToObject<int>();
                    int ascension = statPoint["ascension"].ToObject<int>();
                    levelsAndAscensions.Add( new WeaponLevelAndAscensionData(baseAtk, level, ascension) );
                }
                WeaponLevels[nameData] = levelsAndAscensions;
            }
        }

        /// <summary>
        /// Generate all possible text to look for and assign to filter word lists
        /// </summary>
        public static void GenerateFilters()
        {
            NormalizedCandidates.Clear();
            Pieces.Clear();
            Characters.Clear();
            GoodCharacterKeys.Clear();
            DefaultCharacterNames.Clear();
            ArtifactLevels.Clear();
            WeaponNames.Clear();
            ArtifactNames.Clear();
            WeaponLevels.Clear();
            for (int i = 0; i < rarityData.Length; i++)
            {
                rarityData[i] = new Database();
            }
            //Main stat filter
            JObject allJson = new JObject();
            try
            {
                allJson = JsonConvert.DeserializeObject<JObject>(File.ReadAllText(Path.Join(appDir, "ArtifactInfo.json")));
            } 
            catch (Exception e)
            {
                MessageBox.Show("Error trying to access ArtifactInfo file" + Environment.NewLine + Environment.NewLine +
                    "Exact error:" + Environment.NewLine + e.ToString(),

                    "Scanner could not start", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Environment.Exit(-1);
            }
            if (allJson.TryGetValue("DataVersion", out JToken ver)) {
                dataVersion = ver.ToObject<string>();
                allJson.Remove("DataVersion");
            }
            foreach (KeyValuePair<string, JToken> entry in allJson)
            {
                JArray entry_arr = entry.Value.ToObject<JArray>();
                if (entry.Key == "ArtifactTiers")
                {
                    foreach (JObject rarityTier in entry_arr)
                    {
                        int rarity = rarityTier["rarity"].ToObject<int>();
                        JObject tierData = rarityTier["data"].ToObject<JObject>();

                        foreach (KeyValuePair<string, JToken> rarityEntry in tierData)
                        {
                            JArray rarityEntry_arr = rarityEntry.Value.ToObject<JArray>();
                            if (rarityEntry.Key == "MainStats")
                            {
                                rarityData[rarity - 1].ReadMainStats(rarityEntry_arr);
                            }

                            if (rarityEntry.Key == "Substats")
                            {
                                rarityData[rarity - 1].readSubstats(rarityEntry_arr);
                            }

                            if (rarityEntry.Key == "Sets")
                            {
                                rarityData[rarity - 1].readSets(rarityEntry_arr);
                            }
                        }
                    }

                }

                if (entry.Key == "Characters")
                {
                    readCharacters(entry_arr);
                }

                if (entry.Key == "Pieces")
                {
                    readPieces(entry_arr);
                }

                if (entry.Key == "Weapons")
                {
                    readWeapons(entry_arr);
                }

                if (entry.Key == "Enka")
                {
                    readEnka(entry_arr);
                }

            }

            foreach (var item in LanguagePack.Current.ArtifactNames)
            {
                string[] keys = item.Key.Split(':', 2);
                if (keys.Length == 2)
                    ArtifactNames.Add(new ArtifactNameData(item.Value, keys[0], keys[1]));
            }

            //Level filter
            for (int i = 0; i < 21; i++)
            {
                string text = "+" + i;
                int statValue = i;
                ArtifactLevels.Add(new ArtifactLevelData(text, statValue));
            }
        }

        public static void SetCharacterName(string displayName, string GOODName)
        {
            for (int i = 0; i < Characters.Count; i++)
            {
                if (Characters[i].Key == GOODName)
                {
                    Characters.RemoveAt(i);
                    Characters.Insert(i, new CharacterNameData(LanguagePack.Current.EquippedPrefix + displayName + LanguagePack.Current.EquippedSuffix, GOODName));
                    break;
                }
            }
        }

        public static void SetOptionalCharacterName(string displayName, string key)
        {
            Characters.RemoveAll(character => character.Key == key);
            if (!string.IsNullOrWhiteSpace(displayName))
                Characters.Add(new CharacterNameData(LanguagePack.Current.EquippedPrefix
                    + displayName.Trim() + LanguagePack.Current.EquippedSuffix, key));
            else if (DefaultCharacterNames.TryGetValue(key, out CharacterNameData original))
                Characters.Add(original);
        }

        public static bool IsGoodCharacterKey(string key) =>
            GoodCharacterKeys.Contains(key) && !UnsupportedGoodLocations.Contains(key);
    }

}
