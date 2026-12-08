using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AdeptiScanner_GI
{
    /// <summary>
    /// Offline, read-only classification of GOOD artifacts. Rules are explicit;
    /// unmatched pieces are never inferred to be discard candidates.
    /// </summary>
    public static class ArtifactClassification
    {
        private static readonly HashSet<string> Categories = new(StringComparer.Ordinal)
        {
            "excellent", "character", "hold", "discardCandidate", "review"
        };

        private static readonly HashSet<string> Conditions = new(StringComparer.Ordinal)
        {
            "setKeys", "slotKeys", "mainStatKeys", "ownerKeys", "minLevel", "maxLevel",
            "minRarity", "maxRarity", "equipped", "locked", "marked", "crafted",
            "hasUnactivatedSubstats", "includeUnactivatedSubstats", "substatsAll",
            "substatsAny", "substatsAnyMin", "substatValuesMin", "critValueMin",
            "scoreProfile", "scoreMin"
        };

        private static readonly Dictionary<string, string> ScoreProfiles = new(StringComparer.Ordinal)
        {
            ["attack"] = "atk_", ["hp"] = "hp_", ["defense"] = "def_",
            ["mastery"] = "eleMas", ["recharge"] = "enerRech_"
        };

        private sealed class Rule
        {
            public string Id;
            public string Category;
            public int Priority;
            public string Reason;
            public string[] Targets;
            public JObject When;
        }

        public static JObject Classify(JObject good, JObject sidecar, JObject rulesFile)
        {
            if (good.Value<string>("format") != "GOOD" || good.Value<int?>("version") != 3
                || good["artifacts"] is not JArray artifacts)
                throw new ArgumentException("Input must be a GOOD v3 file with an artifacts array.");
            if (sidecar != null && sidecar["artifacts"] is not JArray)
                throw new ArgumentException("Unsupported-location input must have an artifacts array.");
            List<Rule> rules = ReadRules(rulesFile);
            var rows = new JArray();
            var counts = Categories.ToDictionary(category => category, _ => 0, StringComparer.Ordinal);
            int goodCount = 0, sidecarCount = 0;

            void Add(JObject artifact, string source, int index, string owner)
            {
                if (artifact.Value<string>("setKey") == null || artifact.Value<string>("slotKey") == null
                    || artifact.Value<string>("mainStatKey") == null || artifact["substats"] is not JArray)
                    throw new ArgumentException($"Incomplete artifact at {source}[{index}].");
                List<Rule> matches = rules.Where(rule => Matches(rule.When, artifact, owner)).ToList();
                int priority = matches.Count == 0 ? 0 : matches.Max(rule => rule.Priority);
                List<Rule> selected = matches.Where(rule => rule.Priority == priority).ToList();
                string category;
                string[] reasons;
                string[] targets;
                string[] ruleIds;
                if (selected.Count > 0 && selected.Select(rule => rule.Category).Distinct().Count() > 1)
                {
                    category = "review";
                    reasons = new[] { "同じ優先度の分類ルールが競合しています。" };
                    targets = Array.Empty<string>();
                    ruleIds = selected.Select(rule => rule.Id).ToArray();
                }
                else if (selected.Count > 0)
                {
                    category = selected[0].Category;
                    reasons = selected.Select(rule => rule.Reason).Distinct().ToArray();
                    targets = selected.SelectMany(rule => rule.Targets).Distinct().ToArray();
                    ruleIds = selected.Select(rule => rule.Id).ToArray();
                }
                else if (artifact.Value<int?>("level") is int level && level < 4)
                {
                    category = "hold";
                    reasons = new[] { "強化レベルが+4未満です。今後の伸びを判定できません。" };
                    targets = Array.Empty<string>();
                    ruleIds = Array.Empty<string>();
                }
                else
                {
                    category = "review";
                    reasons = new[] { "一致する評価ルールがありません。" };
                    targets = Array.Empty<string>();
                    ruleIds = Array.Empty<string>();
                }

                bool protectedItem = !string.IsNullOrEmpty(owner) || artifact.Value<bool?>("lock") == true
                    || artifact.Value<bool?>("astralMark") == true || artifact.Value<bool?>("elixirCrafted") == true;
                if (category == "discardCandidate" && protectedItem)
                {
                    category = "review";
                    reasons = new[] { "装備中・ロック中・星印付き・エリクシル製のため、廃棄候補にはしません。" };
                    targets = Array.Empty<string>();
                }
                counts[category]++;
                rows.Add(new JObject
                {
                    ["source"] = source,
                    ["sourceIndex"] = index,
                    ["category"] = category,
                    ["reasons"] = new JArray(reasons),
                    ["ruleIds"] = new JArray(ruleIds),
                    ["targetCharacters"] = new JArray(targets),
                    ["ownerKey"] = owner,
                    ["protectedState"] = protectedItem,
                    ["scores"] = Scores(artifact),
                    ["artifact"] = artifact.DeepClone()
                });
            }

            foreach (JToken token in artifacts)
            {
                if (token is not JObject artifact)
                    throw new ArgumentException($"GOOD artifact {goodCount} is not an object.");
                Add(artifact, "GOOD", goodCount++, artifact.Value<string>("location") ?? "");
            }
            if (sidecar?["artifacts"] is JArray unsupported)
            {
                foreach (JToken token in unsupported)
                {
                    if (token is not JObject entry || entry["artifact"] is not JObject artifact)
                        throw new ArgumentException($"Unsupported-location artifact {sidecarCount} is invalid.");
                    Add(artifact, "unsupportedLocation", sidecarCount++, entry.Value<string>("ownerKey") ?? "");
                }
            }
            return new JObject
            {
                ["schemaVersion"] = 1,
                ["sourceFormat"] = "GOOD v3 + optional unsupported locations",
                ["scoreReferenceUrl"] = rulesFile.Value<string>("sourceUrl"),
                ["generatedAtUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ["goodArtifactCount"] = goodCount,
                ["unsupportedLocationCount"] = sidecarCount,
                ["categoryCounts"] = JObject.FromObject(counts),
                ["rulesApplied"] = new JArray(rules.Select(rule => rule.Id)),
                ["items"] = rows
            };
        }

        private static List<Rule> ReadRules(JObject config)
        {
            if (config == null || config.Value<int?>("schemaVersion") != 1
                || config["rules"] is not JArray entries)
                throw new ArgumentException("Classification rules must have schemaVersion 1 and a rules array.");
            var rules = new List<Rule>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JToken token in entries)
            {
                if (token is not JObject item || item["when"] is not JObject when)
                    throw new ArgumentException("Every rule needs a when object.");
                string id = item.Value<string>("id") ?? "";
                string category = item.Value<string>("category") ?? "";
                string reason = item.Value<string>("reason") ?? "";
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id) || !Categories.Contains(category)
                    || string.IsNullOrWhiteSpace(reason))
                    throw new ArgumentException($"Invalid or duplicate classification rule: {id}.");
                foreach (JProperty property in when.Properties())
                    if (!Conditions.Contains(property.Name))
                        throw new ArgumentException($"Unknown condition {property.Name} in rule {id}.");
                string[] targets = ReadStrings(item["targetCharacters"], "targetCharacters");
                if (category == "character" && targets.Length == 0)
                    throw new ArgumentException($"Character rule {id} needs targetCharacters.");
                foreach (string key in new[] { "setKeys", "slotKeys", "mainStatKeys", "ownerKeys",
                    "substatsAll", "substatsAny" })
                    ReadStrings(when[key], key);
                if (when["substatValuesMin"] is JToken values && values is not JObject)
                    throw new ArgumentException($"substatValuesMin must be an object in rule {id}.");
                if (when.Value<int?>("substatsAnyMin") is not null && when["substatsAny"] is not JArray)
                    throw new ArgumentException($"substatsAnyMin needs substatsAny in rule {id}.");
                if (when["scoreProfile"] != null && !ScoreProfiles.ContainsKey(when.Value<string>("scoreProfile") ?? ""))
                    throw new ArgumentException($"Unknown score profile in rule {id}.");
                if ((when["scoreProfile"] == null) != (when["scoreMin"] == null))
                    throw new ArgumentException($"scoreProfile and scoreMin must be used together in rule {id}.");
                if (when.Value<double?>("scoreMin") is double scoreMin && scoreMin < 0)
                    throw new ArgumentException($"scoreMin must be nonnegative in rule {id}.");
                rules.Add(new Rule
                {
                    Id = id, Category = category, Priority = item.Value<int?>("priority") ?? 0,
                    Reason = reason, Targets = targets, When = when
                });
            }
            return rules;
        }

        private static string[] ReadStrings(JToken token, string field)
        {
            if (token == null) return Array.Empty<string>();
            if (token is not JArray array || array.Any(value => value.Type != JTokenType.String
                || string.IsNullOrWhiteSpace(value.Value<string>())))
                throw new ArgumentException($"{field} must be an array of nonempty strings.");
            return array.Values<string>().ToArray();
        }

        private static bool Matches(JObject when, JObject artifact, string owner)
        {
            bool MatchValues(string field, string value) => when[field] == null
                || ReadStrings(when[field], field).Contains(value, StringComparer.Ordinal);
            bool MatchMinimum(string field, int? value) => when[field] == null
                || value.HasValue && value.Value >= when.Value<int>(field);
            bool MatchMaximum(string field, int? value) => when[field] == null
                || value.HasValue && value.Value <= when.Value<int>(field);
            bool MatchFlag(string field, bool value) => when[field] == null
                || when.Value<bool>(field) == value;
            if (!MatchValues("setKeys", artifact.Value<string>("setKey") ?? "")
                || !MatchValues("slotKeys", artifact.Value<string>("slotKey") ?? "")
                || !MatchValues("mainStatKeys", artifact.Value<string>("mainStatKey") ?? "")
                || !MatchValues("ownerKeys", owner)
                || !MatchMinimum("minLevel", artifact.Value<int?>("level"))
                || !MatchMaximum("maxLevel", artifact.Value<int?>("level"))
                || !MatchMinimum("minRarity", artifact.Value<int?>("rarity"))
                || !MatchMaximum("maxRarity", artifact.Value<int?>("rarity"))
                || !MatchFlag("equipped", !string.IsNullOrEmpty(owner))
                || !MatchFlag("locked", artifact.Value<bool?>("lock") == true)
                || !MatchFlag("marked", artifact.Value<bool?>("astralMark") == true)
                || !MatchFlag("crafted", artifact.Value<bool?>("elixirCrafted") == true)
                || !MatchFlag("hasUnactivatedSubstats", (artifact["unactivatedSubstats"] as JArray)?.Count > 0))
                return false;

            var substats = (artifact["substats"] as JArray)?.OfType<JObject>().ToList()
                ?? new List<JObject>();
            if (when.Value<bool?>("includeUnactivatedSubstats") == true)
                substats.AddRange((artifact["unactivatedSubstats"] as JArray)?.OfType<JObject>()
                    ?? Enumerable.Empty<JObject>());
            var keys = substats.Select(stat => stat.Value<string>("key") ?? "")
                .ToHashSet(StringComparer.Ordinal);
            if (!ReadStrings(when["substatsAll"], "substatsAll").All(keys.Contains)) return false;
            string[] any = ReadStrings(when["substatsAny"], "substatsAny");
            if (any.Length > 0 && any.Count(keys.Contains) < (when.Value<int?>("substatsAnyMin") ?? 1))
                return false;
            if (when["substatValuesMin"] is JObject minimums)
                foreach (JProperty minimum in minimums.Properties())
                    if (!substats.Any(stat => stat.Value<string>("key") == minimum.Name
                        && stat.Value<double?>("value") >= minimum.Value.Value<double>()))
                        return false;
            double critRate = substats.Where(stat => stat.Value<string>("key") == "critRate_")
                .Sum(stat => stat.Value<double?>("value") ?? 0);
            double critDamage = substats.Where(stat => stat.Value<string>("key") == "critDMG_")
                .Sum(stat => stat.Value<double?>("value") ?? 0);
            if (when["scoreProfile"] != null)
            {
                string profile = when.Value<string>("scoreProfile");
                double roleStat = substats.Where(stat => stat.Value<string>("key") == ScoreProfiles[profile])
                    .Sum(stat => stat.Value<double?>("value") ?? 0);
                double score = 2 * critRate + critDamage + roleStat * (profile == "mastery" ? 0.5 : 1);
                if (score + 1e-9 < when.Value<double>("scoreMin")) return false;
            }
            return when["critValueMin"] == null
                || 2 * critRate + critDamage + 1e-9 >= when.Value<double>("critValueMin");
        }

        private static JObject Scores(JObject artifact)
        {
            var stats = (artifact["substats"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>();
            double Value(string key) => stats.Where(stat => stat.Value<string>("key") == key)
                .Sum(stat => stat.Value<double?>("value") ?? 0);
            double crit = 2 * Value("critRate_") + Value("critDMG_");
            var scores = new JObject { ["critValue"] = Math.Round(crit, 1) };
            foreach (var profile in ScoreProfiles)
                scores[profile.Key] = Math.Round(crit + Value(profile.Value) *
                    (profile.Key == "mastery" ? 0.5 : 1), 1);
            return scores;
        }

        public static string ToCsv(JObject report)
        {
            static string Escape(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
            var lines = new List<string>
            {
                "source,sourceIndex,category,setKey,slotKey,mainStatKey,rarity,level,substats,unactivatedSubstats,ownerKey,lock,astralMark,elixirCrafted,attackScore,hpScore,defenseScore,masteryScore,rechargeScore,targetCharacters,ruleIds,reasons"
            };
            foreach (JObject row in (report["items"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                JObject item = (JObject)row["artifact"];
                string Stats(string field) => string.Join("; ", ((item[field] as JArray)?.OfType<JObject>()
                    ?? Enumerable.Empty<JObject>()).Select(stat => stat.Value<string>("key") + "="
                    + stat.Value<double?>("value")?.ToString(CultureInfo.InvariantCulture)));
                string Score(string key) => row["scores"]?.Value<double?>(key)?.ToString(CultureInfo.InvariantCulture);
                string[] fields =
                {
                    row.Value<string>("source"), row.Value<int>("sourceIndex").ToString(CultureInfo.InvariantCulture),
                    row.Value<string>("category"), item.Value<string>("setKey"),
                    item.Value<string>("slotKey"), item.Value<string>("mainStatKey"),
                    item.Value<int?>("rarity")?.ToString(CultureInfo.InvariantCulture),
                    item.Value<int?>("level")?.ToString(CultureInfo.InvariantCulture), Stats("substats"),
                    Stats("unactivatedSubstats"),
                    row.Value<string>("ownerKey"), item.Value<bool?>("lock")?.ToString(),
                    item.Value<bool?>("astralMark")?.ToString(), item.Value<bool?>("elixirCrafted")?.ToString(),
                    Score("attack"), Score("hp"), Score("defense"), Score("mastery"), Score("recharge"),
                    string.Join("; ", (row["targetCharacters"] as JArray)?.Values<string>() ?? Enumerable.Empty<string>()),
                    string.Join("; ", (row["ruleIds"] as JArray)?.Values<string>() ?? Enumerable.Empty<string>()),
                    string.Join("; ", (row["reasons"] as JArray)?.Values<string>() ?? Enumerable.Empty<string>())
                };
                lines.Add(string.Join(",", fields.Select(Escape)));
            }
            return string.Join("\r\n", lines) + "\r\n";
        }
    }
}
