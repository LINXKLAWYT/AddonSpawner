using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace SpawnerMod
{
    /// <summary>A photo ready to be drawn.</summary>
    internal sealed class Photo
    {
        public string Path;
        public int Width, Height;
        public volatile bool Ready, Failed;
    }

    /// <summary>
    /// The photos of the vehicles: image files named as the model. The game draws a small copy, prepared in another
    /// thread, so big images do not stop it and a photo that is replaced is seen at once.
    /// </summary>
    internal sealed class Photos
    {
        public const int MaxWidth = 640, MaxHeight = 480;
        private static readonly string[] Types = { ".png", ".jpg", ".jpeg", ".bmp" };
        private readonly string _cache;
        private readonly string[] _others;
        private Dictionary<uint, string> _files = new Dictionary<uint, string>();
        private readonly Dictionary<string, Photo> _ready = new Dictionary<string, Photo>();
        private uint _lastHash;
        private Photo _last;
        private int _lastCheck;

        /// <summary>Where new photos go.</summary>
        public string Folder { get; }

        public Photos(string folder, string cache, params string[] others)
        {
            Folder = folder;
            _cache = cache;
            _others = others;
        }

        public int Count => _files.Count;
        public bool Has(uint model) => _files.ContainsKey(model);
        public string FileOf(uint model) => _files.TryGetValue(model, out string file) ? file : null;

        /// <summary>The model that a file name stands for: its name, or its number as 0x1234ABCD.</summary>
        public static uint ModelOf(string file)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(file).Trim();
            return name.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && name.Length == 10 &&
                uint.TryParse(name.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hash) ? hash : DlcPacks.Hash(name);
        }

        /// <summary>Looks for new files.</summary>
        public void Scan()
        {
            var files = new Dictionary<uint, string>();
            // The own folder goes last, because it wins.
            foreach (string folder in _others.Concat(new[] { Folder }))
                try
                {
                    if (Directory.Exists(folder))
                        foreach (string file in Directory.GetFiles(folder).Where(f => Types.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())))
                            files[ModelOf(file)] = file;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            _files = files;
            _last = null;
        }

        /// <summary>The photo of a model, or null if it has none. Call it every frame.</summary>
        public Photo Get(uint model)
        {
            if (_last != null && model == _lastHash && unchecked(Environment.TickCount - _lastCheck) < 1000)
                return _last;
            _lastHash = model;
            _lastCheck = Environment.TickCount;
            _last = null;
            string file = FileOf(model);
            if (file == null)
                return null;
            string key;
            try
            {
                var info = new FileInfo(file);
                if (!info.Exists)
                    return null;
                key = model.ToString("X8") + "-" + (info.LastWriteTimeUtc.Ticks ^ info.Length).ToString("X");
            }
            catch (IOException) { return null; }
            if (!_ready.TryGetValue(key, out Photo photo))
            {
                photo = _ready[key] = new Photo { Path = System.IO.Path.Combine(_cache, key + ".jpg") };
                Photo p = photo;
                ThreadPool.QueueUserWorkItem(state => Prepare(file, p));
            }
            return _last = photo;
        }

        internal static void Prepare(string file, Photo photo)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(photo.Path));
                using (var stream = new MemoryStream(File.ReadAllBytes(file)))
                using (Image image = Image.FromStream(stream))
                {
                    float scale = Math.Min(1f, Math.Min(MaxWidth / (float)image.Width, MaxHeight / (float)image.Height));
                    photo.Width = Math.Max(1, (int)(image.Width * scale));
                    photo.Height = Math.Max(1, (int)(image.Height * scale));
                    using (Bitmap small = Resize(image, new Rectangle(0, 0, image.Width, image.Height), photo.Width, photo.Height))
                        SaveJpeg(small, photo.Path);
                }
                photo.Ready = true;
            }
            catch (Exception) { photo.Failed = true; }      // not an image, or damaged
        }

        internal static Bitmap Resize(Image image, Rectangle part, int width, int height)
        {
            var small = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(small))
            using (var edges = new ImageAttributes())
            {
                edges.SetWrapMode(WrapMode.TileFlipXY);
                g.Clear(Color.FromArgb(24, 26, 30));        // behind transparent images
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(image, new Rectangle(0, 0, width, height), part.X, part.Y, part.Width, part.Height, GraphicsUnit.Pixel, edges);
            }
            return small;
        }

        private static void SaveJpeg(Image image, string path)
        {
            string temporary = path + ".tmp";
            using (var options = new EncoderParameters(1))
            {
                options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                image.Save(temporary, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), options);
            }
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temporary, path);
        }

        /// <summary>Removes the prepared copies of other days.</summary>
        public void CleanCache()
        {
            try
            {
                if (Directory.Exists(_cache))
                    foreach (string file in Directory.GetFiles(_cache, "*.jpg"))
                        File.Delete(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        // ---------------------------------------------------------------- taking photos

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point point);

        /// <summary>False while the player is in another window: the photo would be of that one.</summary>
        public static bool GameInFront
        {
            get
            {
                GetWindowThreadProcessId(GetForegroundWindow(), out uint process);
                return process == (uint)Process.GetCurrentProcess().Id;
            }
        }

        /// <summary>The middle of the image with the proportions of the photos.</summary>
        internal static Rectangle Crop(int width, int height)
        {
            int w = Math.Min(width, height * 16 / 9), h = Math.Min(height, width * 9 / 16);
            return new Rectangle((width - w) / 2, (height - h) / 2, w, h);
        }

        /// <summary>Saves what the game shows now as the photo of a model. Returns false if Windows gives a black image.</summary>
        public bool Take(string name)
        {
            IntPtr window = GetForegroundWindow();
            var corner = new Point();
            if (!GameInFront || !GetClientRect(window, out Rect r) || !ClientToScreen(window, ref corner) || r.Right < 16 || r.Bottom < 16)
                return false;
            using (var screen = new Bitmap(r.Right, r.Bottom, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(screen))
                    g.CopyFromScreen(corner, Point.Empty, screen.Size);
                using (Bitmap photo = Resize(screen, Crop(r.Right, r.Bottom), 640, 360))
                {
                    if (IsBlack(photo))
                        return false;
                    Store(photo, name);
                }
            }
            return true;
        }

        internal static bool IsBlack(Bitmap image)
        {
            for (int y = 4; y < image.Height; y += 12)
                for (int x = 4; x < image.Width; x += 12)
                {
                    Color c = image.GetPixel(x, y);
                    if (c.R + c.G + c.B > 24)
                        return false;
                }
            return true;
        }

        /// <summary>Saves the photo. The one that was there before goes to the folder Replaced.</summary>
        internal void Store(Image photo, string name)
        {
            Directory.CreateDirectory(Folder);
            uint model = ModelOf(name + ".jpg");
            foreach (string old in Directory.GetFiles(Folder).Where(f => Types.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()) && ModelOf(f) == model))
            {
                string replaced = System.IO.Path.Combine(Folder, "Replaced");
                Directory.CreateDirectory(replaced);
                File.Move(old, System.IO.Path.Combine(replaced, System.IO.Path.GetFileNameWithoutExtension(old) + " " +
                    DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture) + System.IO.Path.GetExtension(old)));
            }
            string file = System.IO.Path.Combine(Folder, name + ".jpg");
            SaveJpeg(photo, file);
            _files[model] = file;
            _last = null;
        }
    }
}
