using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace AdeptiScanner_GI
{
    internal static class ScanDiagnostics
    {
        private static readonly object Gate = new();

        public static void WriteRow(Bitmap image, string raw, string normalized, string match,
            int distance, float confidence, IEnumerable<string> candidates, string reason)
        {
            if (!LanguagePack.DiagnosticsEnabled) return;
            string dir = Path.Combine(Database.appDir, "diagnostics");
            Directory.CreateDirectory(dir);
            string name = "row_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff") + "_" + Guid.NewGuid().ToString("N")[..8];
            lock (Gate)
            {
                image.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
                File.AppendAllText(Path.Combine(dir, "ocr.jsonl"), JsonConvert.SerializeObject(new
                {
                    image = name + ".png", language = LanguagePack.Current.Id,
                    raw, normalized, candidates, match, distance, confidence, reason
                }) + Environment.NewLine);
            }
        }
    }
}
