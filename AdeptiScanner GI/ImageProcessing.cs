using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Tesseract;

namespace AdeptiScanner_GI
{
    public class ImageProcessing
    {
        public static Bitmap RedactArtifactFooter(Bitmap source)
        {
            Bitmap result = new Bitmap(source);
            int footerTop = (int)(result.Height * 0.9);
            using (Graphics graphics = Graphics.FromImage(result))
                graphics.FillRectangle(Brushes.Black, 0, footerTop,
                    result.Width, result.Height - footerTop);
            return result;
        }

        public static Bitmap GetArtifactOwnerDiagnosticCrop(Bitmap source, Rectangle characterArea)
        {
            if (characterArea.Height <= 0) return null;
            // The equipment label is on the left. The account UID is at the
            // bottom-right, outside this narrow diagnostic strip.
            int left = (int)(source.Width * 0.1);
            int right = (int)(source.Width * 0.65);
            int height = Math.Min(characterArea.Height, (int)Math.Ceiling(source.Width * 0.12));
            Rectangle region = Rectangle.Intersect(new Rectangle(left, characterArea.Top,
                right - left, height), new Rectangle(0, 0, source.Width, source.Height));
            if (region.Width <= 0 || region.Height <= 0) return null;
            return source.Clone(region, source.PixelFormat);
        }

        public static string RedactedArtifactRejectionReason(Artifact original, Artifact candidate,
            Rectangle originalCharacterArea)
        {
            if (candidate.IsInvalid()) return "Redacted candidate is invalid";
            if (originalCharacterArea.Height > 0) return "Original capture has an equipped-footer band";
            if (original.character.HasValue || original.unresolvedCharacter || candidate.character.HasValue)
                return "Equipped owner is unresolved or conflicts with the redacted read";
            if (original.rarity != candidate.rarity || original.locked != candidate.locked
                || original.astralMark != candidate.astralMark || original.elixirCrafted != candidate.elixirCrafted)
                return "Rarity or status differs between original and redacted reads";
            if (original.piece.HasValue && original.piece.Value.StatKey != candidate.piece.Value.StatKey)
                return "Slot differs between original and redacted reads";
            if (original.main.HasValue && (original.main.Value.StatKey != candidate.main.Value.StatKey
                || original.main.Value.Level != candidate.main.Value.Level))
                return "Main stat differs between original and redacted reads";
            if (original.level.HasValue && original.level.Value.Key != candidate.main.Value.Level)
                return "Level differs between original and redacted reads";
            if (original.set.HasValue && original.set.Value.Key != candidate.set.Value.Key)
                return "Set differs between original and redacted reads";
            if (original.subs != null && original.subs.Any(sub => !candidate.subs.Any(read =>
                read.StatKey == sub.StatKey && read.StatValue == sub.StatValue
                && read.IsUnactivated == sub.IsUnactivated)))
                return "Substats differ between original and redacted reads";
            return "";
        }

        public static bool CanAcceptRedactedArtifact(Artifact original, Artifact candidate,
            Rectangle originalCharacterArea)
        {
            // Redaction can hide the equipped footer. Never infer an empty GOOD
            // location from a capture where the footer may have been visible.
            return RedactedArtifactRejectionReason(original, candidate, originalCharacterArea).Length == 0;
        }

        public static List<Point> getArtifactGrid(Bitmap areaImg, bool saveImages, Point coordOffset)
        {
            //Rectangle area = new Rectangle(gameArea.X, gameArea.Y, artifactArea.X - gameArea.X, gameArea.Height);
            //Get relevant part of image
            //Bitmap areaImg = new Bitmap(area.Width, area.Height);
            //using (Graphics g = Graphics.FromImage(areaImg))
            //{
            //    g.DrawImage(img, 0, 0, area, GraphicsUnit.Pixel);
            //}
            //Prepare bytewise image processing
            int width = areaImg.Width;
            int height = areaImg.Height;
            BitmapData imgData = areaImg.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, areaImg.PixelFormat);
            int numBytes = Math.Abs(imgData.Stride) * imgData.Height;
            byte[] imgBytes = new byte[numBytes];
            Marshal.Copy(imgData.Scan0, imgBytes, 0, numBytes);
            int PixelSize = 4; //ARGB, reverse order

            if (!saveImages)
            {
                areaImg.UnlockBits(imgData);
            }


            List<Tuple<int, int, int>> artifactListTuple = new List<Tuple<int, int, int>>(); //start and end x, y for found artifacts in grid
            int currStreak = 0;
            int margin = 4;
            for (int i = 0; i < numBytes; i += PixelSize)
            {
                int x = (i / PixelSize) % width;
                int y = (i / PixelSize - x) / width;
                int y_low = Math.Min(y + 10, height - 1);
                int i_low = (y_low * width + x) * PixelSize;
                var pixel = imgBytes.AsSpan(i, 4);
                var pixelBelow = imgBytes.AsSpan(i_low, 4);
                if (PixelIsColor(pixel, GameColor.StarYellow) //look for yellow (stars + background)
                    && PixelIsColor(pixelBelow, GameColor.BackgroundGridLabel)) // white white-ish or black-ish below
                {
                    if (saveImages)
                    {
                    imgBytes[i] = 255;
                    imgBytes[i + 1] = 0;
                    imgBytes[i + 2] = 255;
                    imgBytes[i + 3] = 255;
                    }
                    currStreak++;
                    margin = 3;
                }
                else
                {
                    //give some margin of error before skipping
                    if (margin > 0)
                    {
                        margin--;
                        continue;
                    }

                    //investigate label if label+star streak long enough for a single star
                    if (currStreak > 5)
                    {
                        //find left edge
                        int left = Math.Max(x - currStreak - 3, 1);
                        margin = 3;
                        for (int left_i = (y_low * width + left) * PixelSize; left_i > y_low * width * PixelSize; left_i-= PixelSize)
                        {
                            var leftPixel = imgBytes.AsSpan(left_i, 4);
                            if (PixelIsColor(leftPixel, GameColor.BackgroundGridLabel)) // white white-ish or black-ish line underneath
                            {
                                margin = 3;
                            } else
                            {
                                margin--;
                            }

                            if( margin > 0)
                            {
                                left--;
                            } else
                            {
                                break;
                            }
                        }

                        //find right edge
                        int right = x;
                        margin = 3;
                        for (int right_i = (y_low * width + right) * PixelSize; right_i < (y_low + 1) * width * PixelSize; right_i += PixelSize)
                        {
                            var rightPixel = imgBytes.AsSpan(right_i, 4);
                            if (PixelIsColor(rightPixel, GameColor.BackgroundGridLabel)) // white white-ish or black-ish line underneath
                            {
                                margin = 3;
                            }
                            else
                            {
                                margin--;
                            }

                            if (margin > 0)
                            {
                                right++;
                            } else
                            {
                                break;
                            }
                        }

                        //if wide enough, add to grid results
                        if (right - left > width / 16)
                        {
                            bool alreadyFound = false;
                            for (int j = 0; j < artifactListTuple.Count; j++)
                            {
                                //skip if start or end x, and y is close to an existing found artifactList
                                if ((artifactListTuple[j].Item1 <= left && artifactListTuple[j].Item2 >= left)
                                    || (artifactListTuple[j].Item1 <= right && artifactListTuple[j].Item2 >= right)
                                    || (left <= artifactListTuple[j].Item1 && right >= artifactListTuple[j].Item1)
                                    || (left <= artifactListTuple[j].Item2 && right >= artifactListTuple[j].Item2))
                                {
                                    if (Math.Abs(artifactListTuple[j].Item3 - y) < width * 0.07)
                                    {
                                        artifactListTuple[j] = Tuple.Create(Math.Min(artifactListTuple[j].Item1, left),
                                            Math.Max(artifactListTuple[j].Item2, right), y);
                                        alreadyFound = true;
                                        break;
                                    }
                                }
                            }
                            if (!alreadyFound)
                            {
                                artifactListTuple.Add(Tuple.Create(left, right, y));
                            }
                        }
                    }

                    
                    currStreak = 0;
                }


            }
            if (saveImages)
            {
                Marshal.Copy(imgBytes, 0, imgData.Scan0, numBytes);
                areaImg.UnlockBits(imgData);
            }

            List<Point> artifactListPoint = new List<Point>();
            foreach (Tuple<int, int, int> tup in artifactListTuple)
            {
                artifactListPoint.Add(new Point(coordOffset.X + (tup.Item2 + tup.Item1) / 2, coordOffset.Y + tup.Item3));
            }

            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH-mm-ssff");
            if (saveImages)
            {
                using (Graphics g = Graphics.FromImage(areaImg))
                {
                    foreach (Tuple<int, int, int> tup in artifactListTuple)
                    {
                        g.FillRectangle(Brushes.Cyan, tup.Item1, tup.Item3, tup.Item2 - tup.Item1, 3);
                    }
                }
                areaImg.Save(Path.Join(Database.appDir, "images", "GenshinArtifactGridFiltered_" + timestamp + ".png"));
            }
            return artifactListPoint;
        }


        public static List<Point> equalizeGrid(List<Point> rawGrid, int rowTolerance, int colTolerance)
        {
            List<List<Point>> rows = new List<List<Point>>();
            List<List<Point>> cols = new List<List<Point>>();
            //match point to row/col within tolerance, or create new if none found
            foreach (Point p in rawGrid)
            {
                bool hasRow = false;
                foreach (List<Point> row in rows)
                {
                    if (Math.Abs(p.Y - row[0].Y) < rowTolerance)
                    {
                        row.Add(p);
                        hasRow = true;
                        break;
                    }
                }
                if (!hasRow)
                {
                    rows.Add(new List<Point>());
                    rows.Last().Add(p);
                }

                bool hasCol = false;
                foreach (List<Point> col in cols)
                {
                    if (Math.Abs(p.X - col[0].X) < colTolerance)
                    {
                        col.Add(p);
                        hasCol = true;
                        break;
                    }
                }
                if (!hasCol)
                {
                    cols.Add(new List<Point>());
                    cols.Last().Add(p);
                }
            }

            //calc average coord for each row/col
            List<(int Y, int RightmostX)> rowExtents = new List<(int, int)>();
            foreach (List<Point> row in rows)
            {
                int avgY = 0;
                foreach (Point p in row)
                {
                    avgY += p.Y;
                }
                avgY = avgY / row.Count;
                rowExtents.Add((avgY, row.Max(p => p.X)));
            }

            List<int> colCoords = new List<int>();
            foreach (List<Point> col in cols)
            {
                int avgX = 0;
                foreach (Point p in col)
                {
                    avgX += p.X;
                }
                avgX = avgX / col.Count;
                colCoords.Add(avgX);
            }


            rowExtents.Sort((a, b) => a.Y.CompareTo(b.Y));
            colCoords.Sort();
            //create list of all grid points using row/col data
            List<Point> equalized = new List<Point>();
            for (int rowIndex = 0; rowIndex < rowExtents.Count; rowIndex++)
            {
                (int y, int rightmostX) = rowExtents[rowIndex];
                // Only the inventory's final row may contain trailing empty
                // cells. Do not synthesize those clicks: the previously
                // selected item would be captured again for each blank cell.
                int lastColumn = colCoords.Count - 1;
                if (rowIndex == rowExtents.Count - 1 && colCoords.Count > 0)
                {
                    lastColumn = Enumerable.Range(0, colCoords.Count)
                        .OrderBy(i => Math.Abs(colCoords[i] - rightmostX)).First();
                }
                for (int colIndex = 0; colIndex <= lastColumn; colIndex++)
                {
                    equalized.Add(new Point(colCoords[colIndex], y));
                }
            }
            return equalized;
        }


        /// <summary>
        /// Find artifact area from an image of the backpack
        /// </summary>
        /// <param name="img">Full screenshot containing game</param>
        /// <param name="gameArea">Area of the screenshot containing only the game</param>
        /// <returns>Area of <paramref name="img"/> containing the artifact info</returns>
        public static Rectangle findArtifactArea(Bitmap img, Rectangle gameArea)
        {
            gameArea = Rectangle.Intersect(gameArea, new Rectangle(0, 0, img.Width, img.Height));
            if (gameArea.Width < 4 || gameArea.Height < 4)
                return Rectangle.Empty;
            //Cut out relevant part of image
            gameArea = new Rectangle(gameArea.X + gameArea.Width / 2, gameArea.Y, gameArea.Width / 2, gameArea.Height);
            using Bitmap areaImg = new Bitmap(gameArea.Width, gameArea.Height);
            using (Graphics g = Graphics.FromImage(areaImg))
            {
                g.DrawImage(img, new Rectangle(0, 0, gameArea.Width, gameArea.Height), gameArea, GraphicsUnit.Pixel);
            }

            int[] cols = new int[gameArea.Width];
            //prepare bytewise image processing
            BitmapData imgData = areaImg.LockBits(new Rectangle(0, 0, gameArea.Width, gameArea.Height), ImageLockMode.ReadWrite, areaImg.PixelFormat);
            int numBytes = Math.Abs(imgData.Stride) * imgData.Height;
            byte[] imgBytes = new byte[numBytes];
            Marshal.Copy(imgData.Scan0, imgBytes, 0, numBytes);
            areaImg.UnlockBits(imgData);
            int PixelSize = 4; //ARGB, reverse order

            for (int i = 0; i < numBytes; i += PixelSize)
            {
                int x = (i / PixelSize) % gameArea.Width;
                var pixel = imgBytes.AsSpan(i, 4);
                if (PixelIsColor(pixel, GameColor.BackgroundArtifactName)) //look for artifact name background colour
                {
                    cols[x]++;
                }
            }

            // Use the contiguous name-header color band nearest the right edge.
            // The old edge-gap heuristic could extend into inventory tiles, and
            // indexed past cols[0] when no matching header was present.
            int minimumHits = Math.Max(2, (int)(gameArea.Height * 0.02));
            int rightmost = Array.FindLastIndex(cols, count => count >= minimumHits);
            if (rightmost < 0) return Rectangle.Empty;
            int leftmost = rightmost;
            int misses = 0;
            int maxGap = Math.Max(8, gameArea.Width / 100);
            int leftMinimumHits = Math.Max(2, (int)(gameArea.Height * 0.005));
            for (int x = rightmost - 1; x >= 0; x--)
            {
                if (cols[x] >= leftMinimumHits)
                {
                    leftmost = x;
                    misses = 0;
                }
                else if (++misses > maxGap)
                    break;
            }
            if (rightmost - leftmost < gameArea.Width / 10) return Rectangle.Empty;

            int probeX = leftmost + (rightmost - leftmost) / 4;
            int top = -1;
            for (int y = 0; y < gameArea.Height; y++)
            {
                int i = (y * gameArea.Width + probeX) * PixelSize;
                var pixel = imgBytes.AsSpan(i, 4);
                if (PixelIsColor(pixel, GameColor.BackgroundArtifactName)) //look for artifact name background colour
                {
                    top = y;
                    break;
                }
            }
            if (top < 0) return Rectangle.Empty;

            int bottom = gameArea.Height;
            for (int y = gameArea.Height - 1; y > top; y--)
            {
                int i = (y * gameArea.Width + probeX) * PixelSize;
                var pixel = imgBytes.AsSpan(i, 4);
                if (PixelIsColor(pixel, GameColor.BackgroundCharacterArea) || PixelIsColor(pixel, GameColor.BackgroundWhiteIsh)) //look for white-ish text background
                {
                    bottom = y + 1;
                    break;
                }
            }

            return bottom > top ? new Rectangle(gameArea.Left + leftmost, gameArea.Top + top,
                rightmost - leftmost + 1, bottom - top) : Rectangle.Empty;
        }

        /// <summary>
        /// Extract and filter the artifact area from an image of the backpack
        /// </summary>
        /// <param name="img">Full screenshot containing game</param>
        /// <param name="area">Area containing the artifact info</param>
        /// <param name="rows">Filter results per row</param>
        /// <returns>Filtered image of the artifact area</returns>
        public static Bitmap getWeaponImg(Bitmap img, Rectangle area, out int[] rows, bool saveImages, out bool locked, out Rectangle nameArea, out Rectangle statArea, out Rectangle refineArea, out Rectangle charArea)
        {
            nameArea = Rectangle.Empty;
            statArea = Rectangle.Empty;
            refineArea = Rectangle.Empty;
            charArea = Rectangle.Empty;

            locked = false;
            rows = new int[area.Height];
            //Get relevant part of image
            Bitmap areaImg = new Bitmap(area.Width, area.Height);
            using (Graphics g = Graphics.FromImage(areaImg))
            {
                g.DrawImage(img, new Rectangle(0, 0, area.Width, area.Height), area, GraphicsUnit.Pixel);
            }
            int width = areaImg.Width;
            int height = areaImg.Height;
            //Prepare bytewise image processing
            BitmapData imgData = areaImg.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, areaImg.PixelFormat);
            int numBytes = Math.Abs(imgData.Stride) * imgData.Height;
            byte[] imgBytes = new byte[numBytes];
            Marshal.Copy(imgData.Scan0, imgBytes, 0, numBytes);
            int PixelSize = 4; //ARGB, reverse order
            //some variables to keep track of which part of the image we are in
            int section = 0; //0 = Name, 1 = Stats, 2 = Lock, 3 = Refinement text, 4 = character
            int sectionStart = 0;
            int sectionEnd = 0;
            int rightEdge = 0;
            int leftEdge = width - 1;
            for (int i = 0; i < numBytes; i += PixelSize)
            {
                int x = (i / PixelSize) % width;
                int y = (i / PixelSize - x) / width;
                int y_below = Math.Min(((y + 1) * width + x) * PixelSize, numBytes - PixelSize - 1);
                var pixel = imgBytes.AsSpan(i, 4);
                var pixelBelow = imgBytes.AsSpan(y_below, 4);
                if (
                    (section == 0 && x < width && PixelIsColor(pixel, GameColor.TextWhiteIsh)) //look for white-ish text
                    || (section == 1 && x < width * 0.55 && (PixelIsColor(pixel, GameColor.TextBrightWhite) || (PixelIsColor(pixelBelow, GameColor.TextBrightWhite)))) //look for bright white text, skip right edge
                    || (section == 3 && PixelIsColor(pixel, GameColor.TextGold)) //look for "Gold"
                    || ((section == 4) && x > width * 0.15 && PixelIsColor(pixel, GameColor.TextBlackIsh)) // look for black, skip left edge (character head)
                    )
                {
                    //Make Black
                    imgBytes[i] = 0;
                    imgBytes[i + 1] = 0;
                    imgBytes[i + 2] = 0;
                    imgBytes[i + 3] = 255;
                    rows[y]++;
                    if (x > rightEdge)
                        rightEdge = x;
                    if (x < leftEdge && x != 0)
                        leftEdge = x;


                    if (section == 0)
                    {
                        if (sectionEnd != 0 && y > sectionEnd)
                        {
                            //found white after gap
                            nameArea = new Rectangle(0, sectionStart, width, sectionEnd - sectionStart);
                            section = 1; 
                            //make white
                            imgBytes[i] = 255;
                            imgBytes[i + 1] = 255;
                            imgBytes[i + 2] = 255;
                            imgBytes[i + 3] = 255;
                        } 
                        else if (sectionStart == 0)
                        {
                            //first row of name text
                            sectionStart = y;
                        } 
                        else
                        {
                            //advance end row of name text
                            sectionEnd = y + 3;
                        }
                    } else 
                    if (section == 3)
                    {
                        if (y < sectionEnd && y + 3 != sectionEnd)
                        {
                            sectionEnd = Math.Min(y + 3, height - 1);
                        }
                    }
                }
                else
                {
                    if (section == 2 && PixelIsColor(pixel, GameColor.LockRed))
                    {
                        //if section 2, look for red lock
                        locked = true;
                    }
                    else if (section == 2 && PixelIsColor(pixel, GameColor.TextGold))
                    {
                        //if section 2, look for "Gold" text
                        sectionStart = Math.Max(0, y - 3);
                        sectionEnd = Math.Min(y + 3, height - 1);
                        section = 3;

                        //Make Black and continue
                        imgBytes[i] = 0;
                        imgBytes[i + 1] = 0;
                        imgBytes[i + 2] = 0;
                        imgBytes[i + 3] = 255;
                        continue;
                    }
                    else if (section == 3 && PixelIsColor(pixel, GameColor.BackgroundCharacterArea))
                    {
                        // if section 3, look for yellow-white-ish for character area
                        refineArea = new Rectangle(0, sectionStart, width, sectionEnd - sectionStart);
                        charArea = new Rectangle(0, y, width, height - y);
                        section = 4;
                    }
                    //Make White
                    imgBytes[i] = 255;
                    imgBytes[i + 1] = 255;
                    imgBytes[i + 2] = 255;
                    imgBytes[i + 3] = 255;
                }

                if (x == 0)
                {
                    if (section == 1)
                    {
                        //check if coming row is white-ish, if so move to section 2
                        int tmp = (y * width + (int)(width * 0.05)) * PixelSize;
                        var tmpPixel = imgBytes.AsSpan(tmp, 4);
                        if (PixelIsColor(tmpPixel, GameColor.BackgroundWhiteIsh))
                        {
                            //Make White
                            imgBytes[i] = 255;
                            imgBytes[i + 1] = 255;
                            imgBytes[i + 2] = 255;
                            imgBytes[i + 3] = 255;

                            statArea = new Rectangle(0, nameArea.Bottom, (int)(width * 0.55), y - nameArea.Bottom);
                            section = 2;
                            i += width * PixelSize;
                        }

                    }
                }
            }

            if (section == 3) // reached passive but never reached character region
            {
                refineArea = new Rectangle(0, sectionStart, width, sectionEnd - sectionStart);
            }
            Marshal.Copy(imgBytes, 0, imgData.Scan0, numBytes);
            areaImg.UnlockBits(imgData);

            //Bitmap thinImg = new Bitmap(rightEdge - leftEdge, height);
            //using (Graphics g = Graphics.FromImage(thinImg))
            //{
            //    g.DrawImage(areaImg, 0, 0, new Rectangle(leftEdge, 0, rightEdge - leftEdge, height), GraphicsUnit.Pixel);
            //}
            //areaImg = thinImg;

            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH-mm-ssff");
            if (saveImages)
                areaImg.Save(Path.Join(Database.appDir, "images", "GenshinArtifactImgFiltered_" + timestamp + ".png"));
            return areaImg;
        }


        /// <summary>
        /// Detect the transmuter banner before the OCR worker receives a capture.
        /// </summary>
        public static bool HasArtifactCraftedBanner(Bitmap panel)
        {
            if (panel.Width < 100 || panel.Height < 100) return false;
            Span<byte> pixel = stackalloc byte[4];
            pixel[3] = 255;
            foreach (double ratio in new[] { 0.32, 0.34, 0.35 })
            {
                int y = (int)(panel.Height * ratio);
                int matches = 0;
                for (int x = panel.Width / 10; x < panel.Width * 4 / 5;
                    x += Math.Max(4, panel.Width / 30))
                {
                    Color color = panel.GetPixel(x, y);
                    pixel[0] = color.B;
                    pixel[1] = color.G;
                    pixel[2] = color.R;
                    if (PixelIsColor(pixel, GameColor.SanctifyingElixirBackground))
                        matches++;
                }
                if (matches >= 5) return true;
            }
            return false;
        }

        /// <summary>
        /// Flag a panel for a delayed capture when an early frame appears locked or marked.
        /// These controls can briefly retain a color during item selection.
        /// </summary>
        public static bool HasArtifactStatusColor(Bitmap panel)
        {
            if (panel.Width < 100 || panel.Height < 100) return false;
            Span<byte> pixel = stackalloc byte[4];
            pixel[3] = 255;
            int lockHits = 0;
            int markHits = 0;
            int lockEnd = (int)(panel.Width * 0.86);
            int xStep = Math.Max(2, panel.Width / 150);
            int yStep = Math.Max(2, panel.Height / 300);
            for (int y = (int)(panel.Height * 0.31); y < panel.Height * 0.40; y += yStep)
            {
                for (int x = (int)(panel.Width * 0.70); x < panel.Width * 0.98; x += xStep)
                {
                    Color color = panel.GetPixel(x, y);
                    pixel[0] = color.B;
                    pixel[1] = color.G;
                    pixel[2] = color.R;
                    if (x < lockEnd && PixelIsColor(pixel, GameColor.LockRed))
                        lockHits++;
                    else if (x >= lockEnd && PixelIsColor(pixel, GameColor.AstralMarkYellow))
                        markHits++;
                    if (lockHits >= 3 || markHits >= 3) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Extract and filter the artifact area from an image of the backpack.
        /// </summary>
        /// <param name="img">Full screenshot containing game</param>
        /// <param name="area">Area containing the artifact info</param>
        /// <param name="rows">Filter results per row</param>
        /// <returns>Filtered image of the artifact area</returns>
        public static Bitmap getArtifactImg(Bitmap img, Rectangle area, out int[] rows, bool saveImages, out bool locked, out bool astralMark, out bool elixirCrafted, out int rarity, out Rectangle typeMainArea, out Rectangle levelArea, out Rectangle subArea, out Rectangle setArea, out Rectangle charArea)
        {
            typeMainArea = Rectangle.Empty;
            levelArea = Rectangle.Empty;
            subArea = Rectangle.Empty;
            setArea = Rectangle.Empty;
            charArea = Rectangle.Empty;
            rarity = 0;

            locked = false;
            astralMark = false;
            elixirCrafted = false;
            rows = new int[area.Height];
            //Get relevant part of image
            Bitmap areaImg = new Bitmap(area.Width, area.Height);
            using (Graphics g = Graphics.FromImage(areaImg))
            {
                g.DrawImage(img, new Rectangle(0, 0, area.Width, area.Height), area, GraphicsUnit.Pixel);
            }
            int width = areaImg.Width;
            int height = areaImg.Height;
            //Prepare bytewise image processing
            BitmapData imgData = areaImg.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, areaImg.PixelFormat);
            int numBytes = Math.Abs(imgData.Stride) * imgData.Height;
            byte[] imgBytes = new byte[numBytes];
            Marshal.Copy(imgData.Scan0, imgBytes, 0, numBytes);
            int PixelSize = 4; //ARGB, reverse order
            //some variables to keep track of which part of the image we are in
            int section = 0; //0 = top part, 1 = artifact level part, 2 = substats, 3 = set, 4 = character
            int sectionStart = 0;
            int sectionEnd = 0;
            int rightEdge = 0;
            int leftEdge = width - 1;
            int line_rarity = 0;
            int[] lockIconPixelsByRow = new int[height];
            int[] astralIconPixelsByRow = new int[height];

            List<(int i, int x, int y)> unactivedSubstatPixels = new();
            int lastActiveSubstatRow = 0;
            // The equipped-character footer is a broad strip near the bottom.
            // A single matching pixel in the artifact lore must not start it.
            bool[] characterFooterRows = new bool[height];
            for (int row = (int)(height * 0.75); row < height; row++)
            {
                int matching = 0;
                int sampled = 0;
                for (int column = (int)(width * 0.2); column < (int)(width * 0.8); column += 4)
                {
                    sampled++;
                    if (PixelIsColor(imgBytes.AsSpan((row * width + column) * PixelSize, PixelSize),
                        GameColor.BackgroundCharacterArea))
                        matching++;
                }
                characterFooterRows[row] = sampled > 0 && matching * 2 >= sampled;
            }

            for (int i = 0; i < numBytes; i += PixelSize)
            {
                int x = (i / PixelSize) % width;
                int y = (i / PixelSize - x) / width;
                int y_below = Math.Min(((y + 1) * width + x) * PixelSize, numBytes - PixelSize - 1);
                var pixel = imgBytes.AsSpan(i, 4);
                var pixelBelow = imgBytes.AsSpan(y_below, 4);
                if (
                    (section == 0 && x < width * 0.55 && PixelIsColor(pixel, GameColor.TextWhiteIsh)) //look for white-ish text, skip right edge (artifact image)
                    || (section == 1 && x < width * 0.55 && (PixelIsColor(pixel, GameColor.TextBrightWhite) || PixelIsColor(pixelBelow, GameColor.TextBrightWhite))) //look for bright white text, skip right edge
                    || (section == 2 && PixelIsColor(pixel, GameColor.TextBlackIsh)) //look for active substat text color
                    || (section == 3 && PixelIsColor(pixel, GameColor.TextGreen)) //look for green
                    || (section == 4 && x > width * 0.15 && PixelIsColor(pixel, GameColor.TextBlackIsh)) // look for black, skip left edge (character head)
                    )
                {
                    //Make Black
                    imgBytes[i] = 0;
                    imgBytes[i + 1] = 0;
                    imgBytes[i + 2] = 0;
                    imgBytes[i + 3] = 255;
                    rows[y]++;
                    if (x > rightEdge)
                        rightEdge = x;
                    if (x < leftEdge && x != 0)
                        leftEdge = x;
                    if (section == 2)
                    {
                        lastActiveSubstatRow = y;
                    }
                }
                else if (section == 2 && PixelIsColor(pixel, GameColor.TextSubstatUnactivated))
                {
                    // look for inactive substat text color, to revisit later
                    //Make White for now
                    imgBytes[i] = 255;
                    imgBytes[i + 1] = 255;
                    imgBytes[i + 2] = 255;
                    imgBytes[i + 3] = 255;
                    unactivedSubstatPixels.Add((i, x, y));
                }
                else
                {
                    if (section == 0 && line_rarity >= 0 && x < width/2) 
                    {

                        //if section 0, look for yellow with non-yellow before
                        var nextPixel = imgBytes.AsSpan(i + PixelSize, 4);
                        if (PixelIsColor(pixel, GameColor.StarYellow) && !PixelIsColor(nextPixel, GameColor.StarYellow))
                        {
                            line_rarity++;
                        }
                    }

                    if (section == 0 && rarity == 5 && PixelIsColor(pixel, GameColor.SanctifyingElixirBackground))
                    {
                        // check if crafted via Sanctifying Elixir / Artifact Transmuter
                        elixirCrafted = true;
                    }

                    if (section == 1)
                    {
                        // The two controls are anchored at the right of the level strip.
                        // Searching the whole strip can pick up red/yellow item artwork.
                        bool inLockIcon = x >= width * 0.70 && x < width * 0.86;
                        bool inAstralIcon = x >= width * 0.86 && x < width * 0.98;
                        if (inLockIcon && PixelIsColor(pixel, GameColor.LockRed))
                        {
                            lockIconPixelsByRow[y]++;
                        }
                        else if (inAstralIcon && PixelIsColor(pixel, GameColor.AstralMarkYellow))
                        {
                            astralIconPixelsByRow[y]++;
                        }
                    }
                    else if (section == 2 && PixelIsColor(pixel, GameColor.TextGreen))
                    {
                        //if section 2, look for green text
                        subArea = new Rectangle(0, levelArea.Bottom, levelArea.Width, y - levelArea.Bottom);
                        setArea = new Rectangle(0, subArea.Bottom, width, height - subArea.Bottom);
                        section = 3;
                    } else if (section == 3 && y + 1 < height && characterFooterRows[y]
                        && characterFooterRows[y + 1] && PixelIsColor(pixel, GameColor.BackgroundCharacterArea))
                    {
                        // if section 3, look for beginning of character label
                        setArea = new Rectangle(setArea.X, setArea.Y, setArea.Width, y - setArea.Y);
                        charArea = new Rectangle(0, y, width, height - y);
                        section = 4;
                    }

                    //Make White
                    imgBytes[i] = 255;
                    imgBytes[i + 1] = 255;
                    imgBytes[i + 2] = 255;
                    imgBytes[i + 3] = 255;
                }

                if (x == 0)
                {
                    if (line_rarity > 0)
                    {
                        //set rarity on two consecutive identical results
                        if (rarity == line_rarity)
                        {
                            rarity = line_rarity;
                            line_rarity = -1;
                        }
                        else
                        {
                            rarity = line_rarity;
                            line_rarity = 0;
                        }
                    }
                    if (section == 0)
                    {
                        //check if coming row is white-ish, if so move to section 1
                        int tmp = (y * width + (int)(width * 0.05)) * PixelSize;
                        var tmpPixel = imgBytes.AsSpan(tmp, 4);
                        if (PixelIsColor(tmpPixel, GameColor.BackgroundWhiteIsh))
                        {
                            //Make White
                            imgBytes[i] = 255;
                            imgBytes[i + 1] = 255;
                            imgBytes[i + 2] = 255;
                            imgBytes[i + 3] = 255;

                            typeMainArea = new Rectangle(0, 0, (int)(width * 0.55), y);
                            section = 1;
                            i += width * PixelSize;
                        }

                    }
                    else if (section == 1)
                    {
                        if (y == sectionEnd)
                        {
                            levelArea = new Rectangle(0, sectionStart, (int)(width * 0.55), sectionEnd - sectionStart);
                            section = 2;
                            sectionStart = 0;
                            sectionEnd = 0;
                        }
                        else if (sectionEnd == 0 && sectionStart != 0 && rows[y - 1] == 0)
                        {
                            sectionEnd = y + (y - sectionStart);
                        }
                        else if (sectionStart == 0 && rows[y - 1] != 0)
                        {
                            sectionStart = y - 1;
                        }
                    }
                }
            }

            // The artwork and rarity stars can overlap the icon columns just
            // above the level strip. Count only pixels beside the level text.
            if (levelArea.Height > 0)
            {
                int iconTop = Math.Max(0, levelArea.Top - Math.Max(4, width / 40));
                int iconBottom = Math.Min(height, levelArea.Bottom);
                locked = lockIconPixelsByRow.Skip(iconTop).Take(iconBottom - iconTop).Sum() >= 6;
                astralMark = astralIconPixelsByRow.Skip(iconTop).Take(iconBottom - iconTop).Sum() >= 6;
            }

            foreach (var px in unactivedSubstatPixels)
            {
                // re-process pixels of unactived substat color.
                // pixels reasonably belonging to active substats should remain untouched
                // pixels reasonably belonging to unactived substats should be re-classified
                if (px.y < lastActiveSubstatRow + 5)
                {
                    continue;
                }

                int i = px.i;
                int x = px.x;
                int y = px.y;

                //Make Black
                imgBytes[i] = 0;
                imgBytes[i + 1] = 0;
                imgBytes[i + 2] = 0;
                imgBytes[i + 3] = 255;
                rows[y]++;
                if (x > rightEdge)
                    rightEdge = x;
                if (x < leftEdge && x != 0)
                    leftEdge = x;
            }

            Marshal.Copy(imgBytes, 0, imgData.Scan0, numBytes);
            areaImg.UnlockBits(imgData);

            if (rightEdge <= leftEdge)
            {
                areaImg.Dispose();
                return new Bitmap(1, height);
            }
            Bitmap thinImg = new Bitmap(rightEdge - leftEdge, height);
            using (Graphics g = Graphics.FromImage(thinImg))
            {
                g.DrawImage(areaImg, new Rectangle(0, 0, rightEdge - leftEdge, height), new Rectangle(leftEdge, 0, rightEdge - leftEdge, height), GraphicsUnit.Pixel);
            }
            areaImg.Dispose();

            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH-mm-ssff");
            if (saveImages)
                thinImg.Save(Path.Join(Database.appDir, "images", "GenshinArtifactImgFiltered_" + timestamp + ".png"));
            return thinImg;
        }

        /// <summary>
        /// Capture screenshot of main screen
        /// </summary>
        /// <returns>Screenshot of main screen</returns>
        public static Bitmap CaptureScreenshot(bool saveImages, Rectangle area, bool useArea = false )
        {
            if (!useArea)
                area = new Rectangle(0, 0, Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height);

            Bitmap img = new Bitmap(area.Width, area.Height);
            Size areaSize = new Size(area.Width, area.Height);
            using (Graphics g = Graphics.FromImage(img))
            {
                g.CopyFromScreen(area.X, area.Y, 0, 0, areaSize);
            }
            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH-mm-ssff");
            if (saveImages)
                img.Save(Path.Join(Database.appDir, "images", "GenshinScreen_" + timestamp + ".png"));
            return img;
        }

        /// <summary>
        /// Find approximate area containing the game
        /// </summary>
        /// <param name="full">Screenshot of main monitor</param>
        /// <returns>Area containing game</returns>
        public static Rectangle? findGameArea(Bitmap full)
        {
            //Prepare bytewise image processing

            int fullHeight = full.Height;
            int fullWidth = full.Width;
            BitmapData imgData = full.LockBits(new Rectangle(0, 0, fullWidth, fullHeight), ImageLockMode.ReadWrite, full.PixelFormat);
            int numBytes = Math.Abs(imgData.Stride) * imgData.Height;
            byte[] imgBytes = new byte[numBytes];
            Marshal.Copy(imgData.Scan0, imgBytes, 0, numBytes);
            int PixelSize = 4; //ARGB, reverse order
            full.UnlockBits(imgData);

            int minWidth = Screen.PrimaryScreen.Bounds.Width / 4;

            int x = fullWidth / 2; //probing via middle of screen, looking for white window header
            for (int y = fullHeight / 2; y > 0; y--)
            {
                int i_pos = 0;
                int i_neg = 0;
                int index = (y * fullWidth + x) * PixelSize;
                var pixel = imgBytes.AsSpan(index, 4);

                //explore white area right
                while (x + i_pos < fullWidth * 0.99 && PixelIsColor(pixel, GameColor.WhiteWindowHeader))
                {
                    i_pos++;
                    index = (y * fullWidth + x + i_pos) * PixelSize;
                    pixel = imgBytes.AsSpan(index, 4);
                }

                if (i_pos == 0)
                    continue;

                index = (y * fullWidth + x) * PixelSize;
                pixel = imgBytes.AsSpan(index, 4);
                //explore white area left
                while (x - i_neg > fullWidth * 0.01 && PixelIsColor(pixel, GameColor.WhiteWindowHeader))
                {
                    i_neg++;
                    index = (y * fullWidth + x - i_neg) * PixelSize;
                    pixel = imgBytes.AsSpan(index, 4);
                }

                //check if feasible game window size
                if (i_pos + i_neg < minWidth)
                    continue;

                int top = y + 1;
                int left = x - i_neg;
                int width = (i_pos + i_neg);

                //find bottom
                int height = 10;
                while (height < fullHeight - y - 1)
                {
                    int row = 0;
                    int currStreak = 0;
                    int maxStreak = 0;
                    for (int i = 0; i < width * 0.3; i++)
                    {
                        index = ((y + height) * fullWidth + left + i) * PixelSize;
                        pixel = imgBytes.AsSpan(index, 4);
                        if (PixelIsColor(pixel, GameColor.BackgroundWhiteIsh))
                        {
                            row++;
                            currStreak++;
                            if (currStreak > maxStreak)
                                maxStreak = currStreak;
                        }
                        else
                        {
                            currStreak = 0;
                        }
                    }

                    if (row > width * 0.3 * 0.65 && maxStreak > width * 0.3 * 0.25)
                        break;

                    height++;
                }
                return new Rectangle(left, top, width, height);
            }
            // Fullscreen or borderless capture has no Windows title bar. A valid
            // artifact panel is a safer anchor than assuming every image is a game.
            Rectangle fullArea = new Rectangle(0, 0, fullWidth, fullHeight);
            return findArtifactArea(full, fullArea) != Rectangle.Empty ? fullArea : null;
        }

        /// <summary>
        /// Select and load screenshot, taken from WFInfo but heavily cut down
        /// </summary>
        /// <returns>Loaded screenshot, or empty 1x1 bitmap on failure</returns>
        public static Bitmap LoadScreenshot()
        {
            Bitmap img = new Bitmap(1, 1);
            // Using WinForms for the openFileDialog because it's simpler and much easier
            using (OpenFileDialog openFileDialog = new OpenFileDialog())
            {
                openFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                openFileDialog.Filter = "image files (*.png)|*.png|All files (*.*)|*.*";
                openFileDialog.FilterIndex = 2;
                openFileDialog.RestoreDirectory = true;
                openFileDialog.Multiselect = true;

                if (openFileDialog.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        foreach (string file in openFileDialog.FileNames)
                        {
                            img = new Bitmap(file);
                            break;
                        }
                    }
                    catch (Exception)
                    {

                    }
                }
            }
            return img;
        }


        /// <summary>
        /// Use OCR to read text from row
        /// </summary>
        /// <param name="img">Image to read, filtered</param>
        /// <param name="start">Starting row of <paramref name="img"/> to read</param>
        /// <param name="stop">Ending row of <paramref name="img"/> to read</param>
        /// <param name="validText">List of words to match against</param>
        /// <param name="dist">Levenshtein distance to closest match</param>
        /// <param name="rawText">Raw result from OCR process (appended to <paramref name="prevRaw"/>)</param>
        /// <param name="prevRaw">String to append in front of raw OCR result before searching for match</param>
        /// <returns>Closest matching word</returns>
        public static string OCRRow<T>(Bitmap img, int start, int stop, List<T> validText, out T? result, out int dist, out string rawText, string prevRaw, bool saveImages, TesseractEngine tessEngine) where T: struct, IParsableData
        {

            //tessEngine.SetVariable("tessedit_char_whitelist", @"abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ9876543210+%,:() ");
            //Copy relevant part of image
            int height = stop - start;
            using Bitmap scanArea = new Bitmap(img.Width, height);
            using (Graphics g = Graphics.FromImage(scanArea))
            {
                Rectangle sourceRect = new Rectangle(0, start, img.Width, height);
                g.DrawImage(img, new Rectangle(0, 0, sourceRect.Width, sourceRect.Height), sourceRect, GraphicsUnit.Pixel);
            }
            scanArea.SetResolution(96, 96); //make sure DPI doesn't affect OCR results


            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH-mm-ssff");
            if (saveImages)
                scanArea.Save(Path.Join(Database.appDir, "images", "GenshinTextRow_" + timestamp + ".png"));

            //Do OCR and append to prevRaw
            string text = prevRaw;
            float confidence = 0;
            using (var page = tessEngine.Process(scanArea, (PageSegMode)LanguagePack.Current.RowPageSegMode))
            {
                confidence = page.GetMeanConfidence();
                using (var iterator = page.GetIterator())
                {
                    iterator.Begin();
                    do
                    {
                        text += iterator.GetText(PageIteratorLevel.TextLine);
                    } while (iterator.Next(PageIteratorLevel.TextLine));
                }
            }
            string rawOutput = text;
            //mild filtering
            text = Regex.Replace(text, @"\s+", "");
            rawText = text;

            string bestMatch = Database.FindClosestMatch(text, validText, out result, out dist);
            if (LanguagePack.DiagnosticsEnabled)
            {
                var candidates = validText.Select(x => new { text = x.GetPlainText(), distance = Database.LevenshteinDistance(text, x.GetPlainText()) })
                    .OrderBy(x => x.distance).Take(5).Select(x => x.text + " (" + x.distance + ")").ToList();
                ScanDiagnostics.WriteRow(scanArea, rawOutput, LanguagePack.Current.Normalize(text),
                    result.HasValue ? bestMatch : "", dist, confidence, candidates,
                    result.HasValue ? "candidate; field validation pending" : "ambiguous or no candidate");
            }
            //Console.WriteLine("\nGot (" + dist + ") \"" + bestMatch + "\" from \"" + text + "\"");

            return bestMatch;
        }

        public static string OCRRowSimple(Bitmap img, int start, int stop, out string rawText, string prevRaw, bool saveImages, TesseractEngine tessEngine)
        {
            var dummy = new List<SimpleParsable>();
            return OCRRow(img, start, stop, dummy, out _, out _, out rawText, prevRaw, saveImages, tessEngine);
        }

        private static string ReadMainStatLabelFromOriginal(Bitmap originalImage, Rectangle? originalArea,
            int start, int stop, TesseractEngine tessEngine)
        {
            LanguagePack pack = LanguagePack.Current;
            if (originalImage == null || pack.MainStatLabelThresholds.Count < 2 || stop <= start)
                return null;

            Rectangle panel = originalArea ?? new Rectangle(0, 0, originalImage.Width, originalImage.Height);
            int left = (int)Math.Round(panel.Width * pack.MainStatLabelStartRatio);
            int width = (int)Math.Round(panel.Width * pack.MainStatLabelWidthRatio);
            Rectangle source = new Rectangle(panel.X + left, panel.Y + start, width, stop - start);
            if (source.Width <= 0 || !new Rectangle(0, 0, originalImage.Width, originalImage.Height).Contains(source))
                return null;

            using Bitmap sourceRow = new Bitmap(source.Width, source.Height);
            using (Graphics graphics = Graphics.FromImage(sourceRow))
                graphics.DrawImage(originalImage, new Rectangle(0, 0, source.Width, source.Height), source, GraphicsUnit.Pixel);

            var legalLabels = new HashSet<string>(pack.Stats.Values.Select(pack.Normalize));
            string ReadExactLabel(Bitmap image)
            {
                using var page = tessEngine.Process(image, (PageSegMode)pack.RowPageSegMode);
                string text = pack.Normalize(page.GetText());
                return legalLabels.Contains(text) ? text : null;
            }

            // Small colored labels can lose the distinguishing first glyph
            // during black/white filtering. Require two exact reads at
            // different scales before using the original colors as evidence.
            List<string> colorLabels = new();
            string nativeLabel = ReadExactLabel(sourceRow);
            if (nativeLabel != null)
                colorLabels.Add(nativeLabel);
            foreach (int scale in new[] { 2, 3 })
            {
                using Bitmap enlarged = new Bitmap(sourceRow.Width * scale, sourceRow.Height * scale);
                using (Graphics graphics = Graphics.FromImage(enlarged))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(sourceRow, 0, 0, enlarged.Width, enlarged.Height);
                }
                string scaledLabel = ReadExactLabel(enlarged);
                if (scaledLabel != null)
                    colorLabels.Add(scaledLabel);
            }
            var consensus = colorLabels.GroupBy(label => label).Where(group => group.Count() >= 2).ToList();
            if (consensus.Count == 1)
                return consensus[0].Key;

            List<string> exactLabels = new();
            foreach (int threshold in pack.MainStatLabelThresholds)
            {
                using Bitmap thresholded = new Bitmap(sourceRow);
                for (int y = 0; y < thresholded.Height; y++)
                for (int x = 0; x < thresholded.Width; x++)
                {
                    Color pixel = thresholded.GetPixel(x, y);
                    int brightness = (pixel.R + pixel.G + pixel.B) / 3;
                    thresholded.SetPixel(x, y, brightness >= threshold ? Color.Black : Color.White);
                }
                using var page = tessEngine.Process(thresholded, (PageSegMode)pack.RowPageSegMode);
                string label = pack.Normalize(page.GetText());
                if (legalLabels.Contains(label))
                    exactLabels.Add(label);
            }
            return exactLabels.Count >= 2 && exactLabels.Distinct().Count() == 1 ? exactLabels[0] : null;
        }

        private static ArtifactMainStatData? ReadMainStatValueFromOriginal(Bitmap originalImage,
            Rectangle? originalArea, int start, int stop, string exactLabel,
            List<ArtifactMainStatData> legalStats, TesseractEngine tessEngine)
        {
            if (originalImage == null || stop <= start)
                return null;
            Rectangle panel = originalArea ?? new Rectangle(0, 0, originalImage.Width, originalImage.Height);
            LanguagePack pack = LanguagePack.Current;
            var legalByText = legalStats.GroupBy(stat => pack.Normalize(stat.Text))
                .Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => group.First());
            // A narrower retry removes decoration near short numeric values.
            foreach ((double leftRatio, double widthRatio) in new[] { (0.035, 0.30), (0.05, 0.25) })
            {
                int left = (int)Math.Round(panel.Width * leftRatio);
                int width = (int)Math.Round(panel.Width * widthRatio);
                Rectangle source = new Rectangle(panel.X + left, panel.Y + start, width, stop - start);
                if (source.Width <= 0 || !new Rectangle(0, 0, originalImage.Width, originalImage.Height).Contains(source))
                    continue;

                using Bitmap sourceRow = new Bitmap(source.Width, source.Height);
                using (Graphics graphics = Graphics.FromImage(sourceRow))
                    graphics.DrawImage(originalImage, new Rectangle(0, 0, source.Width, source.Height),
                        source, GraphicsUnit.Pixel);
                foreach (int threshold in new[] { -1 }.Concat(pack.MainStatLabelThresholds))
                {
                    List<(ArtifactMainStatData Stat, int Scale)> readings = new();
                    foreach (int scale in new[] { 1, 2, 3 })
                    {
                        using Bitmap scan = new Bitmap(sourceRow.Width * scale, sourceRow.Height * scale);
                        using (Graphics graphics = Graphics.FromImage(scan))
                        {
                            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            graphics.DrawImage(sourceRow, 0, 0, scan.Width, scan.Height);
                        }
                        if (threshold >= 0)
                        {
                            for (int y = 0; y < scan.Height; y++)
                            for (int x = 0; x < scan.Width; x++)
                            {
                                Color pixel = scan.GetPixel(x, y);
                                int brightness = (pixel.R + pixel.G + pixel.B) / 3;
                                scan.SetPixel(x, y, brightness >= threshold ? Color.Black : Color.White);
                            }
                        }
                        using var page = tessEngine.Process(scan, PageSegMode.SingleWord);
                        string value = Regex.Replace(pack.Normalize(page.GetText()), @"[^0-9.%]", "");
                        if (!Regex.IsMatch(value, @"^\d+(?:\.\d+)?%?$")) continue;
                        // Thousands separators can be read as a dot in the game font.
                        var values = new List<string> { value };
                        if (Regex.IsMatch(value, @"^\d\.\d{3}$"))
                            values.Add(value.Replace(".", ""));
                        foreach (string candidate in values)
                        {
                            if (legalByText.TryGetValue(exactLabel + candidate, out ArtifactMainStatData stat))
                            {
                                readings.Add((stat, scale));
                                break;
                            }
                        }
                        var consensus = readings.GroupBy(read => (read.Stat.StatKey, read.Stat.Level))
                            .Where(group => group.Select(read => read.Scale).Distinct().Count() >= 2).ToList();
                        if (consensus.Count == 1)
                            return consensus[0].First().Stat;
                    }
                }
            }
            return null;
        }

        private static bool OriginalLevelConfirms(Bitmap originalImage, Rectangle? originalArea,
            int start, int stop, int expectedLevel, TesseractEngine tessEngine)
        {
            if (originalImage == null || stop <= start)
                return false;
            Rectangle panel = originalArea ?? new Rectangle(0, 0, originalImage.Width, originalImage.Height);
            Rectangle source = new Rectangle(panel.X, panel.Y + start,
                Math.Min(panel.Width, (int)Math.Round(panel.Width * 0.23)), stop - start);
            if (source.Width <= 0 || !new Rectangle(0, 0, originalImage.Width, originalImage.Height).Contains(source))
                return false;
            using Bitmap row = new Bitmap(source.Width, source.Height);
            using (Graphics graphics = Graphics.FromImage(row))
                graphics.DrawImage(originalImage, new Rectangle(0, 0, source.Width, source.Height), source, GraphicsUnit.Pixel);
            using var page = tessEngine.Process(row, PageSegMode.SingleWord);
            string text = page.GetText().Normalize(System.Text.NormalizationForm.FormKC);
            Match levelMatch = Regex.Match(text, @"\+\s*(\d{1,2})(?!\d)");
            return levelMatch.Success && int.TryParse(levelMatch.Groups[1].Value, out int level)
                && level == expectedLevel;
        }

        private static CharacterNameData? ReadEquippedCharacterFromOriginal(Bitmap originalImage,
            Rectangle? originalArea, Rectangle charArea, TesseractEngine tessEngine)
        {
            if (originalImage == null || charArea.Width <= 0 || charArea.Height <= 0)
                return null;
            Rectangle panel = originalArea ?? new Rectangle(0, 0, originalImage.Width, originalImage.Height);
            int left = (int)Math.Round(panel.Width * 0.15); // exclude the character portrait
            // Saved rejected panels may have black padding below the footer.
            // The visible equipment banner is about one eighth of panel width.
            int footerHeight = Math.Min(charArea.Height, (int)Math.Ceiling(panel.Width * 0.115));
            Rectangle source = new Rectangle(panel.X + left, panel.Y + charArea.Top,
                panel.Width - left, footerHeight);
            if (source.Width <= 0 || !new Rectangle(0, 0, originalImage.Width, originalImage.Height).Contains(source))
                return null;

            using Bitmap sourceRow = new Bitmap(source.Width, source.Height);
            using (Graphics graphics = Graphics.FromImage(sourceRow))
                graphics.DrawImage(originalImage, new Rectangle(0, 0, source.Width, source.Height),
                    source, GraphicsUnit.Pixel);

            List<CharacterNameData> exactReads = new();
            List<CharacterNameData> nearReads = new();
            List<(CharacterNameData Match, int Scale, int Distance, string Raw)> allReads = new();
            foreach (int scale in new[] { 1, 2, 3 })
            {
                using Bitmap scan = new Bitmap(sourceRow.Width * scale, sourceRow.Height * scale);
                using (Graphics graphics = Graphics.FromImage(scan))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(sourceRow, 0, 0, scan.Width, scan.Height);
                }
                using var page = tessEngine.Process(scan, (PageSegMode)LanguagePack.Current.RowPageSegMode);
                string raw = page.GetText();
                Database.FindClosestMatch(raw, Database.Characters,
                    out CharacterNameData? match, out int distance);
                if (match.HasValue)
                    allReads.Add((match.Value, scale, distance, raw));
                if (match.HasValue && distance == 0)
                    exactReads.Add(match.Value);
                else if (match.HasValue && distance == 1)
                    nearReads.Add(match.Value);
            }
            var consensus = exactReads.GroupBy(read => read.Key).Where(group => group.Count() >= 2).ToList();
            if (consensus.Count == 1)
                return consensus[0].First();
            // A short name can lose one glyph at native size. One exact read
            // supported by two independent one-glyph reads is still specific.
            if (exactReads.Count == 1 && nearReads.Count >= 2 &&
                nearReads.All(read => read.Key == exactReads[0].Key))
                return exactReads[0];

            // Some fonts lose different glyph strokes at different thresholds.
            // Probe only unresolved labels, then require agreement across scales
            // and either a near-exact read or a unique name prefix.
            foreach (int scale in new[] { 1, 2, 3 })
            foreach (int threshold in LanguagePack.Current.OwnerLabelThresholds)
            {
                if (threshold <= 0 || threshold >= 255) continue;
                using Bitmap scan = new Bitmap(sourceRow.Width * scale, sourceRow.Height * scale);
                using (Graphics graphics = Graphics.FromImage(scan))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(sourceRow, 0, 0, scan.Width, scan.Height);
                }
                for (int y = 0; y < scan.Height; y++)
                for (int x = 0; x < scan.Width; x++)
                {
                    Color pixel = scan.GetPixel(x, y);
                    int brightness = (pixel.R + pixel.G + pixel.B) / 3;
                    scan.SetPixel(x, y, brightness >= threshold ? Color.Black : Color.White);
                }
                using var page = tessEngine.Process(scan, PageSegMode.SingleLine);
                string raw = page.GetText();
                Database.FindClosestMatch(raw, Database.Characters,
                    out CharacterNameData? match, out int distance);
                if (match.HasValue)
                {
                    allReads.Add((match.Value, scale, distance, raw));
                    if (distance == 0) exactReads.Add(match.Value);
                }
            }
            consensus = exactReads.GroupBy(read => read.Key).Where(group => group.Count() >= 2).ToList();
            if (consensus.Count == 1)
                return consensus[0].First();

            string suffix = LanguagePack.Current.Normalize(LanguagePack.Current.EquippedSuffix);
            var supported = allReads.Where(read => read.Distance <= 3 &&
                (suffix.Length == 0 || LanguagePack.Current.Normalize(read.Raw).Contains(suffix)))
                .GroupBy(read => read.Match.Key)
                .Where(group => group.Count() >= 3 && group.Select(read => read.Scale).Distinct().Count() >= 2)
                .ToList();
            if (supported.Count != 1)
                return null;
            var winner = supported[0];
            bool nearExact = winner.Any(read => read.Distance <= 1);
            string name = LanguagePack.Current.Normalize(winner.First().Match.GetPlainText());
            string prefix = LanguagePack.Current.Normalize(LanguagePack.Current.EquippedPrefix);
            if (name.StartsWith(prefix)) name = name.Substring(prefix.Length);
            if (suffix.Length > 0 && name.EndsWith(suffix))
                name = name.Substring(0, name.Length - suffix.Length);
            string observedName = string.Concat(winner.Select(read =>
            {
                string normalized = LanguagePack.Current.Normalize(read.Raw);
                return suffix.Length > 0 ? normalized.Replace(suffix, "") : normalized;
            }));
            int distinctNameGlyphs = name.Distinct().Count();
            bool nameEvidence = distinctNameGlyphs > 0 &&
                name.Distinct().Count(glyph => observedName.Contains(glyph)) >= Math.Min(2, distinctNameGlyphs);
            string nameStart = name.Substring(0, Math.Min(2, name.Length));
            bool uniquePrefix = nameStart.Length == 2 &&
                Database.Characters.Where(character =>
                    LanguagePack.Current.Normalize(character.GetPlainText()).StartsWith(prefix + nameStart))
                    .Select(character => character.Key).Distinct().Count() == 1 &&
                winner.Where(read => LanguagePack.Current.Normalize(read.Raw).Contains(nameStart))
                    .Select(read => read.Scale).Distinct().Count() >= 2;
            if ((nearExact && nameEvidence) || uniquePrefix)
                return winner.First().Match;
            return null;
        }

        public static bool HasMainStatLabelEvidence(string rawText, ArtifactMainStatData candidate)
        {
            // Several legal main stats share the same displayed value. A row
            // containing only "46.6%" must not become "HP 46.6%" because HP
            // has the shortest label in the dictionary.
            static string Label(string text)
            {
                string normalized = LanguagePack.Current.Normalize(text);
                return new string(normalized.TakeWhile(c => !char.IsDigit(c))
                    .Where(char.IsLetter).ToArray());
            }
            string observed = Label(rawText);
            string expected = Label(candidate.Text);
            if (observed.Length == 0 || expected.Length == 0)
                return false;
            int maximumDistance = (int)Math.Floor(Math.Max(observed.Length, expected.Length)
                * (1.0 - LanguagePack.Current.MinSimilarity));
            return Database.LevenshteinDistance(observed, expected) <= maximumDistance;
        }

        /// <summary>
        /// Extract stats from image to window text boxes
        /// </summary>
        /// <param name="img">Image of artifact area, filtered</param>
        /// <param name="rows">Filter results per row</param>
        public static Artifact getArtifacts(Bitmap img, int[] rows, bool saveImages, TesseractEngine tessEngine, bool locked, bool astralMark, bool elixirCrafted, int rarity, Rectangle typeMainArea, Rectangle levelArea, Rectangle subArea, Rectangle setArea, Rectangle charArea, Bitmap originalImage = null, Rectangle? originalArea = null)
        {
            //get all potential text rows
            List<Tuple<int, int>> textRows = new List<Tuple<int, int>>();
            int i = 0;
            int height = img.Height;
            int width = img.Width;
            while (i + 1 < img.Height)
            {
                while (i + 1 < height && rows[i] == 0)
                    i++;
                int rowTop = i;
                while (i + 1 < height && !(rows[i] == 0))
                    i++;
                int padding = LanguagePack.Current.TextRowPadding;
                textRows.Add(Tuple.Create(Math.Max(0, rowTop - padding), Math.Min(height - 1, i + padding)));
            }

            Artifact foundArtifact = new Artifact();
            foundArtifact.locked = locked;
            foundArtifact.astralMark = astralMark;
            foundArtifact.elixirCrafted = elixirCrafted;
            foundArtifact.rarity = rarity;
            if (rarity < 1 || rarity > 5)
                return foundArtifact;
            i = 0;
            //Piece type
            while (i < textRows.Count && textRows[i].Item2 <= typeMainArea.Top)
                i++;
            for (; i < textRows.Count && textRows[i].Item1 < typeMainArea.Bottom; i++)
            {
                string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.Pieces, out PieceData? bestMatch, out int dist, out string rawText, "", saveImages, tessEngine);
                if (bestMatch.HasValue && LanguagePack.Current.AcceptMatch(rawText, result, dist, 3))
                {
                    foundArtifact.piece = bestMatch.Value;
                    i++;
                    break;
                }
            }

            //Main stat
            string previousLine = "";
            int previousRowStart = 0;
            int previousRowStop = 0;
            i = 0; // A missed slot label must not skip the remaining name and stat rows.
            while (i < textRows.Count && textRows[i].Item2 <= typeMainArea.Top)
                i++;
            for (; i < textRows.Count && textRows[i].Item1 < typeMainArea.Bottom; i++)
            {
                string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.rarityData[rarity-1].MainStats, out ArtifactMainStatData? bestMatch, out int dist, out string rawText, "", saveImages, tessEngine);
                if (!Regex.IsMatch(rawText, @"\d"))
                {
                    previousLine = rawText;
                    previousRowStart = textRows[i].Item1;
                    previousRowStop = textRows[i].Item2;
                    continue;
                }
                if (previousLine.Length > 0)
                {
                    string combined = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.rarityData[rarity-1].MainStats, out ArtifactMainStatData? combinedMatch, out int combinedDist, out string combinedRaw, previousLine, saveImages, tessEngine);
                    if (combinedMatch.HasValue && HasMainStatLabelEvidence(combinedRaw, combinedMatch.Value)
                        && LanguagePack.Current.AcceptMatch(combinedRaw, combined, combinedDist, Math.Max(2, combinedRaw.Length - 2)))
                    {
                        foundArtifact.main = combinedMatch.Value;
                        i++;
                        break;
                    }
                }
                if (bestMatch.HasValue && HasMainStatLabelEvidence(rawText, bestMatch.Value)
                    && LanguagePack.Current.AcceptMatch(rawText, result, dist, Math.Max(2, rawText.Length - 2)))
                {
                    foundArtifact.main = bestMatch.Value;
                    i++;
                    break;
                }
                string rereadLabel = ReadMainStatLabelFromOriginal(originalImage, originalArea,
                    previousRowStart, previousRowStop, tessEngine);
                if (rereadLabel != null)
                {
                    ArtifactMainStatData? rereadMain = ReadMainStatValueFromOriginal(originalImage,
                        originalArea, textRows[i].Item1, textRows[i].Item2, rereadLabel,
                        Database.rarityData[rarity - 1].MainStats, tessEngine);
                    if (rereadMain.HasValue)
                    {
                        foundArtifact.main = rereadMain.Value;
                        i++;
                        break;
                    }
                    string rereadText = rereadLabel + rawText;
                    Database.FindClosestMatch(rereadText,
                        Database.rarityData[rarity - 1].MainStats, out ArtifactMainStatData? rereadMatch,
                        out int rereadDistance);
                    if (rereadMatch.HasValue && rereadDistance == 0
                        && HasMainStatLabelEvidence(rereadText, rereadMatch.Value))
                    {
                        foundArtifact.main = rereadMatch.Value;
                        i++;
                        break;
                    }
                }
                previousLine = "";
            }

            //Level
            int matchedLevelRowStart = 0;
            int matchedLevelRowStop = 0;
            while (i < textRows.Count && textRows[i].Item2 <= levelArea.Top)
                i++;
            for (; i < textRows.Count && textRows[i].Item1 < levelArea.Bottom; i++)
            {
                string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.ArtifactLevels, out ArtifactLevelData? bestMatch, out int dist, out string rawText, "", saveImages, tessEngine);
                if (bestMatch.HasValue && dist == 0 && rawText.Length != 0)
                {
                    foundArtifact.level = bestMatch.Value;
                    matchedLevelRowStart = textRows[i].Item1;
                    matchedLevelRowStop = textRows[i].Item2;
                    i++;
                    break;
                }
            }
            if (foundArtifact.level.HasValue && foundArtifact.main.HasValue
                && foundArtifact.level.Value.Key != foundArtifact.main.Value.Level
                && OriginalLevelConfirms(originalImage, originalArea, matchedLevelRowStart,
                    matchedLevelRowStop, foundArtifact.main.Value.Level, tessEngine))
            {
                foundArtifact.level = Database.ArtifactLevels.First(x => x.Key == foundArtifact.main.Value.Level);
            }

            //Substats
            foundArtifact.subs = new List<ArtifactSubStatData>();
            int substat = 0;
            string prevRaw = "";
            while (i < textRows.Count && textRows[i].Item2 <= subArea.Top)
                i++;
            for (; i < textRows.Count && textRows[i].Item1 < subArea.Bottom; i++)
            {
                const int activeArtifactDistLimit = 3;
                const int inactiveArtifactDistLimit = 6;
                const int artifactJunkRowLengthLimit = 5;

                string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.rarityData[rarity-1].Substats, out ArtifactSubStatData? bestMatch, out int dist, out string rawText, prevRaw, saveImages, tessEngine);

                int currentLimit = bestMatch.HasValue && bestMatch.Value.IsUnactivated ? inactiveArtifactDistLimit : activeArtifactDistLimit;
                if (LanguagePack.Current.RetrySubstatsOnOriginalImage && originalImage != null
                    && (!bestMatch.HasValue || !LanguagePack.Current.AcceptMatch(rawText, result, dist, currentLimit)))
                {
                    Rectangle panel = originalArea ?? new Rectangle(0, 0, originalImage.Width, originalImage.Height);
                    Rectangle source = new Rectangle(panel.X, panel.Y + textRows[i].Item1,
                        panel.Width, textRows[i].Item2 - textRows[i].Item1);
                    if (source.Width > 0 && source.Height > 0
                        && new Rectangle(0, 0, originalImage.Width, originalImage.Height).Contains(source))
                    {
                        using Bitmap originalRow = new Bitmap(source.Width, source.Height);
                        using (Graphics graphics = Graphics.FromImage(originalRow))
                            graphics.DrawImage(originalImage, new Rectangle(0, 0, source.Width, source.Height), source, GraphicsUnit.Pixel);
                        string retry = OCRRow(originalRow, 0, originalRow.Height,
                            Database.rarityData[rarity-1].Substats, out ArtifactSubStatData? retryMatch,
                            out int retryDist, out string retryRaw, prevRaw, saveImages, tessEngine);
                        int retryLimit = retryMatch.HasValue && retryMatch.Value.IsUnactivated ? inactiveArtifactDistLimit : activeArtifactDistLimit;
                        if (retryMatch.HasValue && LanguagePack.Current.AcceptMatch(retryRaw, retry, retryDist, retryLimit))
                        {
                            result = retry;
                            bestMatch = retryMatch;
                            dist = retryDist;
                            rawText = retryRaw;
                        }
                    }
                }

                if (substat < 3 || rarity != 5)
                {
                    // basic case, no need to account for unactivated substats
                    if (bestMatch.HasValue && LanguagePack.Current.AcceptMatch(rawText, result, dist, activeArtifactDistLimit))
                    {
                        foundArtifact.subs.Add(bestMatch.Value);
                        substat++;
                    }
                    else if (rawText.Length > artifactJunkRowLengthLimit)
                    {
                        break;
                    }
                }
                else if (substat == 3)
                {
                    if (bestMatch.HasValue 
                        && (LanguagePack.Current.AcceptMatch(rawText, result, dist, activeArtifactDistLimit)
                            || (bestMatch.Value.IsUnactivated && LanguagePack.Current.AcceptMatch(rawText, result, dist, inactiveArtifactDistLimit))))
                    {
                        foundArtifact.subs.Add(bestMatch.Value);
                        substat++;

                        if (bestMatch.Value.IsUnactivated || bestMatch.Value.MinRolls > 1)
                        {
                            // safe to assume it's not an unactivated substat
                            i++;
                            break;
                        }
                        else
                        {
                            // could still be an unactivated substat
                            prevRaw = rawText;
                        }
                    }
                    else
                    {
                        // This is still a fourth substat if OCR saw a value but
                        // matching it to a legal roll was ambiguous or failed.
                        // Reject the item instead of silently dropping that row.
                        if (Regex.IsMatch(rawText, @"\+\s*\d|\d[\d.,．]*\s*[%％]"))
                            foundArtifact.unresolvedSubstat = true;
                        if (rawText.Length > artifactJunkRowLengthLimit)
                            break;
                    }
                }
                else if (substat == 4)
                {
                    // we have all 4 substats, but "(unactivated)" might be on a separate row
                    if (rawText.Length > prevRaw.Length + 2)
                    {
                        // something new was read (with slight junk margin), so we're done with substats either way
                        if (bestMatch.HasValue && bestMatch.Value.IsUnactivated && LanguagePack.Current.AcceptMatch(rawText, result, dist, inactiveArtifactDistLimit))
                        {
                            // replace previous sub
                            foundArtifact.subs[3] = bestMatch.Value;
                            i++;
                        }
                        // if we didn't replace sub, this row should be the set name
                        break;
                    }
                }
            }

            //Set
            int startRow = i;
            prevRaw = "";
            while (i < textRows.Count && textRows[i].Item2 <= setArea.Top)
                i++;
            for (; i < textRows.Count && textRows[i].Item1 < setArea.Bottom; i++)
            {
                string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.rarityData[rarity-1].Sets, out ArtifactSetData? bestMatch, out int dist, out string rawText, prevRaw, saveImages, tessEngine);
                if (bestMatch.HasValue && LanguagePack.Current.AcceptMatch(rawText, result, dist, 5))
                {
                    foundArtifact.set = bestMatch.Value;
                    break;
                }
                else
                {
                    prevRaw = rawText;
                    if (startRow - i > 4)
                        break;
                }
            }

            //Character
            for (i = textRows.Count - 1; i > Math.Max(0, textRows.Count - 6) && textRows[i].Item1 > charArea.Top - 10  ; i--)
            {
                string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.Characters, out CharacterNameData? bestMatch, out int dist, out string rawText, "", saveImages, tessEngine);
                if (bestMatch.HasValue && LanguagePack.Current.AcceptMatch(rawText, result, dist, 5))
                {
                    foundArtifact.character = bestMatch.Value;
                    break;
                }
            }
            if (!foundArtifact.character.HasValue && charArea.Height > 0)
                foundArtifact.character = ReadEquippedCharacterFromOriginal(originalImage, originalArea,
                    charArea, tessEngine);
            foundArtifact.unresolvedCharacter = charArea.Height > 0 && !foundArtifact.character.HasValue;

            // The first artifact-name line may wrap. Use its stable set/slot mapping
            // only as a fallback when a normal field was not recognized.
            if ((foundArtifact.piece == null || foundArtifact.set == null) && Database.ArtifactNames.Count > 0)
            {
                string previous = "";
                int examined = 0;
                foreach (var row in textRows)
                {
                    if (row.Item1 >= typeMainArea.Bottom || examined++ >= 3) break;
                    string matched = OCRRow(img, row.Item1, row.Item2, Database.ArtifactNames,
                        out ArtifactNameData? name, out int distance, out string raw, previous, saveImages, tessEngine);
                    if (name.HasValue && LanguagePack.Current.AcceptMatch(raw, matched, distance, 5))
                    {
                        bool conflict = (foundArtifact.piece.HasValue && foundArtifact.piece.Value.StatKey != name.Value.SlotKey)
                            || (foundArtifact.set.HasValue && foundArtifact.set.Value.Key != name.Value.SetKey);
                        if (conflict)
                        {
                            foundArtifact.piece = null;
                            foundArtifact.set = null;
                        }
                        else
                        {
                            PieceData piece = Database.Pieces.FirstOrDefault(x => x.StatKey == name.Value.SlotKey);
                            ArtifactSetData set = Database.rarityData[rarity - 1].Sets.FirstOrDefault(x => x.Key == name.Value.SetKey);
                            if (piece.StatKey != null) foundArtifact.piece = piece;
                            if (set.Key != null) foundArtifact.set = set;
                        }
                        break;
                    }
                    previous = raw;
                }
            }

            return foundArtifact;
        }

        public static Weapon getWeapon(Bitmap img, int[] rows, bool saveImages, TesseractEngine tessEngine, bool locked, Rectangle nameArea, Rectangle statArea, Rectangle refinementArea, Rectangle charArea, Bitmap originalImage = null)
        {
            //get all potential text rows
            List<Tuple<int, int>> textRows = new List<Tuple<int, int>>();
            int i = 0;
            int height = img.Height;
            int width = img.Width;
            while (i + 1 < img.Height)
            {
                while (i + 1 < height && rows[i] == 0)
                    i++;
                int rowTop = i;
                while (i + 1 < height && !(rows[i] == 0))
                    i++;
                int padding = LanguagePack.Current.TextRowPadding;
                textRows.Add(Tuple.Create(Math.Max(0, rowTop - padding), Math.Min(height - 1, i + padding)));
            }

            Weapon foundWeapon = new Weapon();
            foundWeapon.locked = locked;
            i = 0;

            WeaponNameData? MatchWeaponName(string raw)
            {
                string closest = Database.FindClosestMatch(raw, Database.WeaponNames,
                    out WeaponNameData? match, out int distance);
                if (match.HasValue && LanguagePack.Current.AcceptMatch(raw, closest, distance, 3))
                    return match;
                string aliasKey = LanguagePack.Current.WeaponAlias(raw);
                if (aliasKey != null)
                    foreach (WeaponNameData weapon in Database.WeaponNames)
                        if (weapon.Key == aliasKey)
                            return weapon;
                return null;
            }

            //Name
            while (i < textRows.Count && textRows[i].Item2 <= nameArea.Top)
                i++;

            var prevRaw = string.Empty;
            for (; i < textRows.Count && textRows[i].Item1 < nameArea.Bottom; i++)
            {
                string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.WeaponNames, out WeaponNameData? bestMatch, out int dist, out string rawText, prevRaw, saveImages, tessEngine);
                if (bestMatch.HasValue && LanguagePack.Current.AcceptMatch(rawText, result, dist, 3))
                {
                    foundWeapon.name = bestMatch.Value;
                    i++;
                    break;
                }
                WeaponNameData? alias = MatchWeaponName(rawText);
                if (alias.HasValue)
                {
                    foundWeapon.name = alias.Value;
                    i++;
                    break;
                }
                prevRaw = rawText;
            }

            // Japanese game fonts can turn a short weapon name into an ambiguous
            // match after the color filter. Retry the original name strip, then
            // require the same unique dictionary and similarity checks.
            if (foundWeapon.name == null && originalImage != null && nameArea.Height > 0)
            {
                int top = Math.Max(0, nameArea.Top - 5);
                foreach (int margin in new[] { 0, 5 })
                {
                    Rectangle source = new Rectangle(margin, top, originalImage.Width - margin * 2,
                        Math.Min(originalImage.Height - top, nameArea.Height + 10));
                    if (source.Width <= 0 || source.Height <= 0)
                        continue;
                    using Bitmap strip = originalImage.Clone(source, originalImage.PixelFormat);
                    using Bitmap enlarged = new Bitmap(strip, new Size(strip.Width * 2, strip.Height * 2));
                    enlarged.SetResolution(96, 96);
                    using var page = tessEngine.Process(enlarged, PageSegMode.SingleLine);
                    string rawName = Regex.Replace(page.GetText().Trim(), @"^\P{L}+|\P{L}+$", "");
                    WeaponNameData? bestMatch = MatchWeaponName(rawName);
                    if (bestMatch.HasValue)
                    {
                        foundWeapon.name = bestMatch.Value;
                        i = 0;
                        while (i < textRows.Count && textRows[i].Item1 < nameArea.Bottom)
                            i++;
                        break;
                    }
                }
            }

            if (foundWeapon.name != null)
            {
                WeaponNameData name = foundWeapon.name.Value;
                //Level (base attack)
                while (i < textRows.Count && textRows[i].Item2 <= statArea.Top)
                    i++;
                for (; i < textRows.Count && textRows[i].Item2 > statArea.Top; i++)
                {
                    string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.WeaponLevels[name], out WeaponLevelAndAscensionData? bestMatch, out int dist, out string rawText, "", saveImages, tessEngine);
                    if (bestMatch.HasValue && dist == 0)
                    {
                        // secondary stat value at some level *might* match base atk at some other level
                        // so remember result but keep checking
                        foundWeapon.level = bestMatch.Value;
                    } 
                    else if (foundWeapon.level.HasValue)
                    {
                        // non-result after getting a result. This should be after base ATK row, so don't increment
                        break;
                    }
                }
            }

            //Based on name, level and ascension

            //Refinement, filter to just 12345. Last character in the raw result should be the refinement number
            while (i < textRows.Count && textRows[i].Item2 <= refinementArea.Top)
                i++;
            tessEngine.SetVariable("tessedit_char_whitelist", "12345");
            for (; i < textRows.Count && textRows[i].Item2 > refinementArea.Top; i++)
            {
                if (refinementArea.Equals(Rectangle.Empty))
                    break;
                string result = OCRRowSimple(img, textRows[i].Item1, textRows[i].Item2, out string rawText, "", saveImages, tessEngine);
                if (rawText.Length != 0)
                {
                    string lastNum = rawText.Substring(rawText.Length - 1);
                    foundWeapon.refinement = int.Parse(lastNum);
                    i++;
                    break;
                }
            }
            tessEngine.SetVariable("tessedit_char_whitelist", "");

            //Character
            for (i = textRows.Count - 1; i > Math.Max(0, textRows.Count - 6) && textRows[i].Item1 > charArea.Top - 10; i--)
            {
                string result = OCRRow(img, textRows[i].Item1, textRows[i].Item2, Database.Characters, out CharacterNameData? bestMatch, out int dist, out string rawText, "", saveImages, tessEngine);
                if (bestMatch.HasValue && LanguagePack.Current.AcceptMatch(rawText, result, dist, 5))
                {
                    foundWeapon.character = bestMatch.Value;
                    break;
                }
            }

            return foundWeapon;
        }

        private enum GameColor
        {
            TextWhiteIsh, // artifact area background color
            TextBrightWhite, // used for artifact level
            TextBlackIsh, // substats, equipped status
            TextGreen, // set text
            TextGold, // weapon refinement text
            TextSubstatUnactivated,

            BackgroundCharacterArea, // character label background
            BackgroundWhiteIsh, // background of area with substats, description etc
            BackgroundArtifactName, // background for artifact name, 5 star or 4 star
            BackgroundGridLabel, // label with white background and black text below items in inventory

            WhiteWindowHeader, // White windows window header

            StarYellow, // rarity star
            AstralMarkYellow, // Astral Mark star, separate from StarYellow due to fading
            LockRed, // lock icon
            SanctifyingElixirBackground, // light purple background

        }

        /// <summary>
        /// Check pixel against a defined color profile
        /// </summary>
        /// <param name="pixel">span of size 4, containing the BGRA color bytes of a pixel</param>
        /// <param name="color"></param>
        /// <returns></returns>
        private static bool PixelIsColor(Span<byte> pixel, GameColor color)
        {
            switch (color)
            {
                case GameColor.TextWhiteIsh:
                    return pixel[0] > 140 && pixel[1] > 140 && pixel[2] > 140 && (Math.Abs(pixel[0] - pixel[1]) < 50); // allow color diff, but avoid SanctifyingElixirBackground
                case GameColor.TextBrightWhite:
                    return pixel[0] > 225 && pixel[1] > 225 && pixel[2] > 225;
                case GameColor.TextBlackIsh:
                    return pixel[0] < 150 && pixel[1] < 150 && pixel[2] < 150;
                case GameColor.TextGreen:
                    return (pixel[0] < 130 && pixel[1] > 160 && pixel[2] < 130);
                case GameColor.TextGold:
                    return (pixel[0] is > 100 and < 160 && pixel[1] > 160 && pixel[2] is > 200 and < 230);
                case GameColor.TextSubstatUnactivated:
                    return (pixel[0] is > 150 and < 200 && pixel[1] is > 150 and < 200 && pixel[2] is > 150 and < 200) && (Math.Abs(pixel[0] - pixel[1]) < 8 && Math.Abs(pixel[1] - pixel[2]) < 8);

                case GameColor.BackgroundCharacterArea:
                    return pixel[0] is > 180 and < 200 && pixel[1] > 220 && pixel[2] > 240;
                case GameColor.BackgroundWhiteIsh:
                    return pixel[0] is > 200 and < 240 && pixel[1] is > 200 and < 240 && pixel[2] is > 200 and < 240;
                case GameColor.BackgroundArtifactName:
                    return (pixel[0] is > 40 and < 60 && pixel[1] is > 90 and < 110 && pixel[2] is > 180 and < 200)
                        || (pixel[0] is > 220 and < 230 && pixel[1] is > 80 and < 90 && pixel[2] is > 155 and < 165);
                case GameColor.BackgroundGridLabel:
                    return (pixel[0] > 200 && pixel[1] > 200 && pixel[2] > 200)
                        || (pixel[0] is > 65 and < 110 && pixel[1] is > 65 and < 110 && pixel[2] is > 65 and < 110 && pixel[3] is > 65 and < 100);

                case GameColor.WhiteWindowHeader:
                    return pixel[0] > 220 && pixel[1] > 220 && pixel[2] > 220;

                case GameColor.StarYellow:
                    return pixel[0] < 60 && pixel[1] > 190 && pixel[2] > 240;
                case GameColor.AstralMarkYellow:
                    return pixel[0] < 150 && pixel[1] > 120 && pixel[2] > 200 && Math.Abs(pixel[1] - pixel[2]) < 55;
                case GameColor.LockRed:
                    return pixel[0] < 150 && pixel[1] > 120 && pixel[2] > 200;
                case GameColor.SanctifyingElixirBackground:
                    return pixel[0] > 250 && pixel[1] is > 180 and < 200 && pixel[2] is > 210 and < 230;
            }
            
            throw new NotImplementedException("No filter defined for GameColor " + color);
        }
    }
}
