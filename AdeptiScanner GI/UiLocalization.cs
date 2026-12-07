using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AdeptiScanner_GI
{
    public sealed class UiLocalization
    {
        public string Id { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public Dictionary<string, string> Controls { get; set; } = new();
        public static UiLocalization Current { get; private set; }

        public static void Initialize(string scannerFiles, string id)
        {
            Current = Available(scannerFiles).FirstOrDefault(x => x.Id == id)
                ?? Available(scannerFiles).First(x => x.Id == "en");
        }

        public static IEnumerable<UiLocalization> Available(string scannerFiles)
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(scannerFiles, "ui"), "*.json"))
            {
                UiLocalization item = JsonConvert.DeserializeObject<UiLocalization>(File.ReadAllText(file));
                if (item != null && item.Id == Path.GetFileNameWithoutExtension(file)) yield return item;
            }
        }

        public static void Apply(Control root)
        {
            if (Current.Controls.TryGetValue(root.Name, out string text)) root.Text = text;
            foreach (Control child in root.Controls) Apply(child);
        }

        public static string Label(string key, string fallback) =>
            Current.Controls.TryGetValue(key, out string text) ? text : fallback;

        public override string ToString() => DisplayName;
    }
}
