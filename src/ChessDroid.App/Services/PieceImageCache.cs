namespace ChessDroid.Services
{
    /// <summary>A piece set's twelve images as loaded, large: what any board size is scaled from.</summary>
    internal sealed class PieceSources : IDisposable
    {
        private const int RenderSize = 256;

        // Letter -> file stem: colour, then the piece ("wK", "bP").
        internal static readonly (char Piece, string Stem)[] Stems =
        {
            ('K', "wK"), ('Q', "wQ"), ('R', "wR"), ('B', "wB"), ('N', "wN"), ('P', "wP"),
            ('k', "bK"), ('q', "bQ"), ('r', "bR"), ('b', "bB"), ('n', "bN"), ('p', "bP"),
        };

        public Dictionary<char, Image?> Images { get; } = new();

        public PieceSources(string folder)
        {
            foreach (var (piece, stem) in Stems)
                Images[piece] = PieceImageLoader.LoadPieceImage(folder, stem, RenderSize);
        }

        public void Dispose()
        {
            foreach (var image in Images.Values) image?.Dispose();
            Images.Clear();
        }
    }

    /// <summary>
    /// Piece sets at the size boards draw them. Reading and drawing a set's SVG files takes 35 to 200 ms,
    /// and it was done again for every change and every set hovered in the list. Callers get copies of
    /// their own, to use on their thread and dispose. A set whose files changed is loaded again.
    /// </summary>
    internal static class PieceImageCache
    {
        private const long MaxBytes = 48L * 1024 * 1024;   // the 22 sets take 5 MB on a 1080p screen, about 40 in 4K

        private sealed record Key(string Set, int Size, long Stamp);

        private static readonly object Gate = new();
        private static readonly Dictionary<Key, Dictionary<char, Bitmap?>> Sets = new();
        private static readonly LinkedList<Key> LeastRecentFirst = new();
        private static long _bytes;

        private static string Folder(string set) => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Templates", set);

        /// <summary>
        /// The set's pieces, <paramref name="size"/> pixels square. <paramref name="sources"/> is the caller's
        /// to keep and dispose: filled when the images have to be made, so a window being resized doesn't
        /// read the files at every step.
        /// </summary>
        public static Dictionary<char, Bitmap?> Get(string set, int size, ref PieceSources? sources)
        {
            var key = new Key(set, size, Stamp(set));
            if (Copy(key) is { } cached) return cached;
            sources ??= new PieceSources(Folder(set));
            var made = Scale(sources, size);
            Add(key, made.ToDictionary(p => p.Key, p => Clone(p.Value)));
            return made;
        }

        /// <summary>Makes the sets that aren't there yet, on a low-priority thread.</summary>
        public static void Preload(IEnumerable<string> sets, int size)
        {
            var wanted = sets.ToList();
            new Thread(() =>
            {
                foreach (string set in wanted)
                {
                    try
                    {
                        var key = new Key(set, size, Stamp(set));
                        lock (Gate) if (Sets.ContainsKey(key)) continue;
                        using var sources = new PieceSources(Folder(set));
                        Add(key, Scale(sources, size));
                    }
                    catch (Exception ex) { CrashLogger.LogHandled(ex, "Piece set preload", set); }
                }
            })
            { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Piece sets" }.Start();
        }

        // When the set's files last changed: someone drawing a set sees the new files without a restart.
        private static long Stamp(string set)
        {
            try
            {
                var folder = new DirectoryInfo(Folder(set));
                return folder.Exists ? folder.EnumerateFiles().Aggregate(0L, (stamp, f) => unchecked(stamp * 31 + f.LastWriteTimeUtc.Ticks)) : 0;
            }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }

        private static Dictionary<char, Bitmap?> Scale(PieceSources sources, int size)
        {
            var scaled = new Dictionary<char, Bitmap?>();
            foreach (var (piece, image) in sources.Images)
            {
                if (image == null) { scaled[piece] = null; continue; }
                var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var gfx = Graphics.FromImage(bmp);
                gfx.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                gfx.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                gfx.DrawImage(image, 0, 0, size, size);
                scaled[piece] = bmp;
            }
            return scaled;
        }

        // A real copy: Clone() without a rectangle shares the pixels, and GDI+ refuses two threads on one image.
        private static Bitmap? Clone(Bitmap? image)
            => image?.Clone(new Rectangle(0, 0, image.Width, image.Height), image.PixelFormat);

        private static Dictionary<char, Bitmap?>? Copy(Key key)
        {
            lock (Gate)
            {
                if (!Sets.TryGetValue(key, out var set)) return null;
                LeastRecentFirst.Remove(key);
                LeastRecentFirst.AddLast(key);
                return set.ToDictionary(p => p.Key, p => Clone(p.Value));
            }
        }

        private static void Add(Key key, Dictionary<char, Bitmap?> set)
        {
            lock (Gate)
            {
                if (Sets.ContainsKey(key)) { Release(set); return; }   // made twice, by the board and the preload
                Sets[key] = set;
                LeastRecentFirst.AddLast(key);
                _bytes += Bytes(set);
                while (_bytes > MaxBytes && LeastRecentFirst.First is { } oldest && oldest.Value != key)
                {
                    LeastRecentFirst.RemoveFirst();
                    _bytes -= Bytes(Sets[oldest.Value]);
                    Release(Sets[oldest.Value]);
                    Sets.Remove(oldest.Value);
                }
            }
        }

        private static long Bytes(Dictionary<char, Bitmap?> set) => set.Values.Sum(b => b == null ? 0L : 4L * b.Width * b.Height);

        private static void Release(Dictionary<char, Bitmap?> set)
        {
            foreach (var image in set.Values) image?.Dispose();
        }
    }
}
