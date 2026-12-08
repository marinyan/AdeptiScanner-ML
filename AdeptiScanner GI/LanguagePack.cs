using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeptiScanner_GI
{
    // The keys in a pack are GOOD keys. Only the displayed spelling changes.
    public sealed class LanguagePack
    {
        public string Id { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string OcrModel { get; set; } = "";
        public string Status { get; set; } = "experimental";
        public bool SourceFallback { get; set; }
        public int RowPageSegMode { get; set; } = 11;
        public int TextRowPadding { get; set; } = 3;
        public bool RetrySubstatsOnOriginalImage { get; set; }
        public List<int> MainStatLabelThresholds { get; set; } = new();
        public List<int> OwnerLabelThresholds { get; set; } = new();
        public double MainStatLabelStartRatio { get; set; } = 0.035;
        public double MainStatLabelWidthRatio { get; set; } = 0.39;
        public double MinSimilarity { get; set; } = 0.65;
        public string DecimalSeparator { get; set; } = ".";
        public string GroupSeparator { get; set; } = ",";
        public string EquippedPrefix { get; set; } = "";
        public string EquippedSuffix { get; set; } = "";
        public string UnactivatedSuffix { get; set; } = "";
        public Dictionary<string, string> Pieces { get; set; } = new();
        public Dictionary<string, string> Stats { get; set; } = new();
        public Dictionary<string, string> Sets { get; set; } = new();
        public Dictionary<string, string> ArtifactNames { get; set; } = new();
        public Dictionary<string, string> Characters { get; set; } = new();
        public Dictionary<string, string> Weapons { get; set; } = new();
        public Dictionary<string, string> WeaponAliases { get; set; } = new();
        public Dictionary<string, string> OcrReplacements { get; set; } = new();

        public static LanguagePack Current { get; private set; }
        public static string UiLanguageId { get; private set; } = "en";
        public static bool DiagnosticsEnabled { get; set; }

        public static void Initialize(string scannerFiles)
        {
            string settingsPath = Path.Combine(scannerFiles, "settings.json");
            if (!File.Exists(settingsPath))
                settingsPath = Path.Combine(Database.appdataPath, "settings.json");
            JObject settings = File.Exists(settingsPath) ? JObject.Parse(File.ReadAllText(settingsPath)) : new JObject();
            string gameId = settings.Value<string>("GameLanguage") ?? "en";
            UiLanguageId = settings.Value<string>("UiLanguage") ?? "en";
            DiagnosticsEnabled = settings.Value<bool?>("DiagnosticsMode") ?? false;
            Activate(scannerFiles, gameId);
        }

        public static void Activate(string scannerFiles, string id) => Current = Load(scannerFiles, id);

        public static LanguagePack Load(string scannerFiles, string id)
        {
            if (!Regex.IsMatch(id, "^[a-zA-Z][a-zA-Z0-9_-]*$"))
                throw new InvalidDataException("Invalid language identifier");
            string path = Path.Combine(scannerFiles, "languages", id + ".json");
            LanguagePack pack = JsonConvert.DeserializeObject<LanguagePack>(File.ReadAllText(path))
                ?? throw new InvalidDataException("Empty language pack: " + path);
            if (pack.Id != id || string.IsNullOrWhiteSpace(pack.OcrModel) ||
                !Regex.IsMatch(pack.OcrModel, "^[a-zA-Z0-9_+]+$"))
                throw new InvalidDataException("Invalid language pack: " + path);
            foreach (string model in pack.OcrModel.Split('+'))
                if (!File.Exists(Path.Combine(scannerFiles, "tessdata", model + ".traineddata")))
                    throw new FileNotFoundException("OCR model missing for " + id, model + ".traineddata");
            return pack;
        }

        public static IEnumerable<LanguagePack> Available(string scannerFiles)
        {
            string dir = Path.Combine(scannerFiles, "languages");
            if (!Directory.Exists(dir)) yield break;
            foreach (string file in Directory.EnumerateFiles(dir, "*.json"))
            {
                LanguagePack pack;
                try { pack = Load(scannerFiles, Path.GetFileNameWithoutExtension(file)); }
                catch { continue; }
                yield return pack;
            }
        }

        public string Name(Dictionary<string, string> names, string key, string sourceName = null)
        {
            if (names.TryGetValue(key, out string name)) return name;
            if (SourceFallback) return sourceName;
            System.Diagnostics.Debug.WriteLine("Missing " + Id + " translation for " + key);
            return null;
        }

        public bool AcceptMatch(string raw, string candidate, int distance, int maxExclusive)
        {
            int length = Math.Max(Normalize(raw).Length, Normalize(candidate).Length);
            return length > 0 && distance < maxExclusive && 1.0 - (double)distance / length >= MinSimilarity;
        }

        public string WeaponAlias(string raw)
        {
            string normalized = Normalize(raw);
            foreach (var alias in WeaponAliases)
                if (Normalize(alias.Key) == normalized)
                    return alias.Value;
            return null;
        }

        public string FormatNumber(double value, int decimals)
        {
            var format = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
            format.NumberDecimalSeparator = DecimalSeparator;
            format.NumberGroupSeparator = GroupSeparator;
            return value.ToString(decimals == 0 ? "N0" : "N1", format);
        }

        public string Normalize(string value)
        {
            value = value.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            value = Regex.Replace(value, @"\s+", "");
            value = Regex.Replace(value, @"(?<=\d)[o](?=\d|[.,%]|$)|(?<=\d)[il](?=\d|[.,%]|$)",
                m => m.Value == "o" ? "0" : "1");
            foreach (var replacement in OcrReplacements)
                value = value.Replace(replacement.Key, replacement.Value);
            if (!string.IsNullOrEmpty(GroupSeparator)) value = value.Replace(GroupSeparator, "");
            if (DecimalSeparator != ".") value = value.Replace(DecimalSeparator, ".");
            value = Regex.Replace(value, @"%+", "%");
            return Regex.Replace(value, @"[+: ・•·]", "");
        }

        public override string ToString() => DisplayName;
    }
}
