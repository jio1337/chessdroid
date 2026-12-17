using System.Diagnostics;

namespace ChessDroid.Services
{
    /// <summary>
    /// Reads one piece image, PNG or SVG. Boards get theirs through <see cref="PieceImageCache"/>; the
    /// position editor's palette reads its own, at its own size.
    /// </summary>
    internal static class PieceImageLoader
    {
        private static readonly object SvgGate = new();

        private static readonly System.Text.RegularExpressions.Regex SvgFilterAttr =
            new(@"\s+filter=""url\([^)]+\)""", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// Loads one piece image: PNG if present, else SVG (Lichess "wK.svg" or PyChess
        /// "wk.svg" naming), rendered at renderSize×renderSize. Null if neither exists or
        /// loading failed — callers already treat a missing piece image as non-fatal.
        /// </summary>
        internal static Image? LoadPieceImage(string baseDir, string stem, int renderSize)
        {
            string png = Path.Combine(baseDir, stem + ".png");
            if (File.Exists(png))
            {
                try { return Image.FromFile(png); }
                catch (Exception ex) { CrashLogger.LogHandled(ex, "PNG piece load", png); }
            }

            string svg = Path.Combine(baseDir, stem + ".svg");
            if (File.Exists(svg))
                return RenderSvg(svg, renderSize);

            string svgLower = Path.Combine(baseDir, stem.ToLowerInvariant() + ".svg");
            if (File.Exists(svgLower))
                return RenderSvg(svgLower, renderSize);

            Debug.WriteLine($"Piece not found: {stem} in {baseDir}");
            return null;
        }

        private static Bitmap? RenderSvg(string path, int renderSize)
        {
            try
            {
                // Strip filter="url(#...)" attributes before rendering — the Svg library
                // mishandles chained filter primitives (feComposite/feFlood/feOffset) and
                // produces garbage output. Pieces render correctly without the drop-shadow filters.
                string xml = File.ReadAllText(path);
                xml = SvgFilterAttr.Replace(xml, "");
                // One at a time: the preload thread and the window may both be here, and the Svg library
                // makes no promise about threads.
                lock (SvgGate)
                {
                    var doc = Svg.SvgDocument.FromSvg<Svg.SvgDocument>(xml);
                    return doc.Draw(renderSize, renderSize);
                }
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "SVG piece render", path);
                return null;
            }
        }
    }
}
