using System;
using System.Collections.Generic;

namespace AdeptiScanner_GI
{
    public sealed class ArtifactScanProgress
    {
        private readonly HashSet<string> seen = new(StringComparer.Ordinal);
        private int newThisPage;
        private int emptyPages;

        public int SeenCount => seen.Count;

        public void BeginPage()
        {
            newThisPage = 0;
        }

        public bool TryRecord(string imageHash)
        {
            if (!seen.Add(imageHash))
                return false;
            newThisPage++;
            return true;
        }

        public bool EndPage()
        {
            emptyPages = newThisPage == 0 ? emptyPages + 1 : 0;
            return emptyPages >= 2;
        }
    }
}
