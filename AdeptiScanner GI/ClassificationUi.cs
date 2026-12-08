using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeptiScanner_GI
{
    internal static class ClassificationUi
    {
        public static void Attach(TabControl tabs)
        {
            string L(string key, string fallback) => UiLocalization.Label(key, fallback);
            var tab = new TabPage(L("classificationTab", "Classify"));
            var goodLabel = new Label { Left = 8, Top = 8, Width = 430,
                Text = L("classificationGood", "GOOD export file:") };
            var goodPath = new TextBox { Left = 8, Top = 28, Width = 360, ReadOnly = true };
            var browseGood = new Button { Left = 374, Top = 27, Width = 72,
                Text = L("classificationBrowse", "Browse") };
            var rulesLabel = new Label { Left = 8, Top = 62, Width = 430,
                Text = L("classificationRules", "Rules file:") };
            var rulesPath = new TextBox { Left = 8, Top = 82, Width = 360, ReadOnly = true,
                Text = Path.Combine(Database.appDir, "classification-rules.json") };
            var browseRules = new Button { Left = 374, Top = 81, Width = 72,
                Text = L("classificationBrowse", "Browse") };
            var note = new Label { Left = 8, Top = 115, Width = 438, Height = 56,
                Text = L("classificationNote", "Read-only report. No game controls or GOOD fields are changed. Doll-owned items are included when the matching sidecar exists.") };
            var run = new Button { Left = 8, Top = 177, Width = 438, Height = 29,
                Text = L("classificationRun", "Classify GOOD file") };
            var status = new Label { Left = 8, Top = 215, Width = 438, Height = 55,
                Text = L("classificationReady", "Select a GOOD file to begin.") };
            tab.Controls.AddRange(new Control[] { goodLabel, goodPath, browseGood, rulesLabel,
                rulesPath, browseRules, note, run, status });
            tabs.TabPages.Add(tab);

            browseGood.Click += (_, _) =>
            {
                using var picker = new OpenFileDialog
                {
                    Filter = "GOOD JSON (*.GOOD.json)|*.GOOD.json",
                    InitialDirectory = Path.Combine(Database.appDir, "Scan_Results")
                };
                if (picker.ShowDialog(tab.FindForm()) == DialogResult.OK)
                    goodPath.Text = picker.FileName;
            };
            browseRules.Click += (_, _) =>
            {
                using var picker = new OpenFileDialog
                {
                    Filter = "JSON (*.json)|*.json",
                    InitialDirectory = Database.appDir
                };
                if (picker.ShowDialog(tab.FindForm()) == DialogResult.OK)
                    rulesPath.Text = picker.FileName;
            };
            run.Click += async (_, _) =>
            {
                if (!File.Exists(goodPath.Text) || !File.Exists(rulesPath.Text))
                {
                    status.Text = L("classificationMissing", "Select an existing GOOD file and rules file.");
                    return;
                }
                run.Enabled = false;
                status.Text = L("classificationRunning", "Classifying...");
                try
                {
                    var result = await Task.Run(() => WriteReports(goodPath.Text, rulesPath.Text));
                    JObject counts = (JObject)result.Report["categoryCounts"];
                    status.Text = $"GOOD {result.Report.Value<int>("goodArtifactCount")} + "
                        + $"sidecar {result.Report.Value<int>("unsupportedLocationCount")}\n"
                        + $"{L("classificationExcellent", "Excellent candidates")}: {counts.Value<int>("excellent")}, "
                        + $"{L("classificationHold", "Hold")}: {counts.Value<int>("hold")}, "
                        + $"{L("classificationReview", "Review")}: {counts.Value<int>("review")}";
                    MessageBox.Show(tab.FindForm(), result.JsonPath + Environment.NewLine + result.CsvPath,
                        L("classificationDone", "Classification reports saved"),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception error)
                {
                    status.Text = error.Message;
                    MessageBox.Show(tab.FindForm(), error.Message,
                        L("classificationError", "Classification failed"),
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { run.Enabled = true; }
            };
        }

        private static (JObject Report, string JsonPath, string CsvPath) WriteReports(
            string goodPath, string rulesPath)
        {
            JObject good = JObject.Parse(File.ReadAllText(goodPath, Encoding.UTF8));
            JObject rules = JObject.Parse(File.ReadAllText(rulesPath, Encoding.UTF8));
            if (!goodPath.EndsWith(".GOOD.json", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Select a .GOOD.json file.");
            string prefix = goodPath.Substring(0, goodPath.Length - ".GOOD.json".Length);
            string sidecarPath = prefix + ".unsupported-locations.json";
            JObject sidecar = File.Exists(sidecarPath)
                ? JObject.Parse(File.ReadAllText(sidecarPath, Encoding.UTF8)) : null;
            JObject report = ArtifactClassification.Classify(good, sidecar, rules);
            report["inputGoodFile"] = Path.GetFileName(goodPath);
            report["inputSidecarFile"] = sidecar == null ? null : Path.GetFileName(sidecarPath);
            report["rulesFile"] = Path.GetFileName(rulesPath);
            string timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            string jsonPath = prefix + "." + timestamp + ".classification.json";
            string csvPath = prefix + "." + timestamp + ".classification.csv";
            File.WriteAllText(jsonPath, report.ToString(), new UTF8Encoding(false));
            File.WriteAllText(csvPath, ArtifactClassification.ToCsv(report), new UTF8Encoding(true));
            return (report, jsonPath, csvPath);
        }
    }
}
