using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace AdeptiScanner_GI
{
    /// <summary>Tracks ordered weapon pages so overlapping rows do not become duplicate GOOD records.</summary>
    public sealed class WeaponScanProgress
    {
        private readonly List<string> captured = new();
        private int unchangedPages;

        public int CapturedCount => captured.Count;

        /// <summary>Returns the number of leading items already seen on the preceding page.</summary>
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

        public bool ShouldStop => unchangedPages >= 2;

        /// <summary>
        /// Hash only the static text side of the panel. Weapon artwork and the
        /// passive description may animate, changing a full-panel image hash.
        /// </summary>
        public static string Fingerprint(Bitmap panel)
        {
            int width = Math.Max(1, (int)Math.Round(panel.Width * 0.52));
            int height = Math.Max(1, (int)Math.Round(panel.Height * 0.47));
            using Bitmap textSide = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(textSide))
                graphics.DrawImage(panel, new Rectangle(0, 0, width, height),
                    new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
            BitmapData data = textSide.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] pixels = new byte[Math.Abs(data.Stride) * height];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                return Convert.ToHexString(SHA256.HashData(pixels));
            }
            finally
            {
                textSide.UnlockBits(data);
            }
        }
    }
}
