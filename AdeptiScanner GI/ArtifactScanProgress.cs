using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace AdeptiScanner_GI
{
    /// <summary>Tracks inventory positions across ordered, overlapping artifact pages.</summary>
    public sealed class ArtifactScanProgress
    {
        private readonly List<string> captured = new();
        private int unchangedPages;

        public int CapturedCount => captured.Count;
        public bool ShouldStop => unchangedPages >= 2;

        /// <summary>
        /// Returns the number of leading positions already present at the end of
        /// the previous page. Equal artifacts within one page remain separate.
        /// </summary>
        public int RecordPage(IReadOnlyList<string> page)
        {
            int overlap = 0;
            for (int count = Math.Min(captured.Count, page.Count); count > 0; count--)
            {
                if (Enumerable.Range(0, count).All(i =>
                    captured[captured.Count - count + i] == page[i]))
                {
                    overlap = count;
                    break;
                }
            }
            for (int i = overlap; i < page.Count; i++)
                captured.Add(page[i]);
            unchangedPages = overlap == page.Count ? unchangedPages + 1 : 0;
            return overlap;
        }

        /// <summary>
        /// Fingerprint the name, main stat and substat text. Exclude
        /// artwork, footer and status controls: those can change during item
        /// selection even while the same grid position remains selected.
        /// Quantized text colors ignore small background changes.
        /// </summary>
        public static string Fingerprint(Bitmap panel)
        {
            using Bitmap pixels = new Bitmap(panel.Width, panel.Height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(pixels))
                graphics.DrawImage(panel, 0, 0, panel.Width, panel.Height);
            BitmapData data = pixels.LockBits(new Rectangle(0, 0, pixels.Width, pixels.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] raw = new byte[Math.Abs(data.Stride) * data.Height];
                Marshal.Copy(data.Scan0, raw, 0, raw.Length);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] line = new byte[(panel.Width + 2) / 3];
                for (int y = 0; y < panel.Height; y += 3)
                {
                    double yr = (double)y / panel.Height;
                    bool header = yr < 0.31;
                    bool details = yr >= 0.39 && yr < 0.66;
                    if (!header && !details) continue;
                    int count = 0;
                    for (int x = 0; x < panel.Width; x += 3)
                    {
                        double xr = (double)x / panel.Width;
                        byte value = 0;
                        if (xr < 0.70)
                        {
                            int offset = y * data.Stride + x * 4;
                            byte b = raw[offset], g = raw[offset + 1], r = raw[offset + 2];
                            if (header)
                                value = (byte)(r > 175 && g > 165 && b > 150 && Math.Abs(r - b) < 40 ? 1 : 0);
                            else if (details)
                                value = (byte)(b > r + 8 && b > g + 3 && r < 190 ? 1 : 0);
                        }
                        line[count++] = value;
                    }
                    hash.AppendData(line, 0, count);
                }
                return Convert.ToHexString(hash.GetHashAndReset());
            }
            finally
            {
                pixels.UnlockBits(data);
            }
        }
    }
}
