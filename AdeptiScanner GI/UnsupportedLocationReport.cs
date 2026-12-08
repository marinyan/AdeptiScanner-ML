using Newtonsoft.Json.Linq;
using System.Collections.Generic;

namespace AdeptiScanner_GI
{
    public static class UnsupportedLocationReport
    {
        // This file is deliberately not GOOD: its owner keys are not accepted by
        // the current GOOD character list, so importing them as GOOD locations
        // would misrepresent the equipment state.
        public static JObject Create(IEnumerable<Artifact> artifacts, IEnumerable<Weapon> weapons)
        {
            JArray artifactRows = new();
            JArray weaponRows = new();
            foreach (Artifact item in artifacts)
            {
                if (!item.character.HasValue || Database.IsGoodCharacterKey(item.character.Value.Key)
                    || item.IsInvalid(true)) continue;
                artifactRows.Add(new JObject
                {
                    ["ownerKey"] = item.character.Value.Key,
                    ["ownerDisplayText"] = item.character.Value.Text,
                    ["artifact"] = item.toGOODArtifact(false)
                });
            }
            foreach (Weapon item in weapons)
            {
                if (!item.character.HasValue || Database.IsGoodCharacterKey(item.character.Value.Key)
                    || item.IsInvalid(true)) continue;
                weaponRows.Add(new JObject
                {
                    ["ownerKey"] = item.character.Value.Key,
                    ["ownerDisplayText"] = item.character.Value.Text,
                    ["weapon"] = item.toGOODWeapon(false)
                });
            }
            return new JObject
            {
                ["schemaVersion"] = 1,
                ["reason"] = "Equipment owner is not supported by the current GOOD character key list",
                ["artifacts"] = artifactRows,
                ["weapons"] = weaponRows
            };
        }
    }
}
