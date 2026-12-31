// Tests.exe <src folder> <empty folder> [folder with dlcpacks] [file with the names expected in them]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using SpawnerMod;

internal static class Tests
{
    private static int _checks, _failed;
    private static void Check(bool ok, string what)
    {
        _checks++;
        if (ok) return;
        _failed++;
        Console.WriteLine("FAILED: " + what);
    }

    private static int Main(string[] args)
    {
        Check(DlcPacks.Hash("adder") == 0xB779A091 && DlcPacks.Hash("ADDER") == 0xB779A091, "hash of a name");
        Lists();
        PhotoFiles(args[1]);
        Framing();
        Languages(args[0]);
        if (args.Length > 3)
            Packs(args[2], args[3]);
        Console.WriteLine(_checks + " checks, " + _failed + " failed");
        return _failed;
    }

    private static void Lists()
    {
        Dictionary<uint, string> stock = Catalogue.ReadStock();
        Check(stock.Count == 936 && stock[0xB779A091] == "adder", "vehicles of the game: " + stock.Count);
        var list = new List<Entry>
        {
            new Entry { Make = "BMW", Title = "M4", Name = "f82", Pack = "kfbmods1" }, new Entry { Make = "BMW", Title = "M4", Name = "f82st" },
            new Entry { Title = "Zeta", Name = "z" }, new Entry { Make = "Audi", Title = "R8", Name = "adr8" },
        };
        Catalogue.Arrange(list);
        Check(string.Join("|", list.Select(e => e.FullTitle)) == "Zeta|Audi R8|BMW M4 (f82)|BMW M4 (f82st)", "order and repeated names");
        Check(list.Count(e => Catalogue.Matches(e, "bmw m4")) == 2 && list.Count(e => Catalogue.Matches(e, "KFB")) == 1 && !list.Any(e => Catalogue.Matches(e, "bmw r8")), "search");
    }

    private static void PhotoFiles(string folder)
    {
        string own = Path.Combine(folder, "Photos"), other = Path.Combine(folder, "img"), cache = Path.Combine(folder, "cache");
        Directory.CreateDirectory(own);
        Directory.CreateDirectory(other);
        void Image(string path, int w, int h, Color c)
        {
            using (var b = new Bitmap(w, h)) { using (Graphics g = Graphics.FromImage(b)) g.Clear(c); b.Save(path); }
        }
        Image(Path.Combine(own, "M2G87.png"), 1920, 1080, Color.Red);
        Image(Path.Combine(other, "m2g87.png"), 100, 100, Color.Blue);
        Image(Path.Combine(other, "0xB779A091.jpg"), 300, 600, Color.Blue);
        File.WriteAllText(Path.Combine(own, "bad.jpg"), "this is not an image");
        File.WriteAllText(Path.Combine(own, "notes.txt"), "x");
        var photos = new Photos(own, cache, other, Path.Combine(folder, "missing"));
        photos.Scan();
        Check(photos.Count == 3 && photos.FileOf(DlcPacks.Hash("m2g87")).StartsWith(own), "files found, and the own folder wins: " + photos.Count);
        Photo Wait(string name)
        {
            for (int i = 0; ; i++)
            {
                Photo p = photos.Get(DlcPacks.Hash(name));
                if (p == null || p.Ready || p.Failed || i > 200) return p;
                Thread.Sleep(20);
            }
        }
        Photo big = Wait("m2g87"), tall = Wait("adder"), bad = Wait("bad");
        Check(big.Ready && big.Width == 640 && big.Height == 360 && File.Exists(big.Path), "a big photo is reduced");
        Check(tall.Ready && tall.Width == 240 && tall.Height == 480, "a tall photo keeps its proportions");
        Check(bad.Failed && Wait("nothing") == null, "a damaged file and a missing one");
        Thread.Sleep(20);
        using (var b = new Bitmap(640, 360)) photos.Store(b, "m2g87");
        Photo now = Wait("m2g87");
        Check(now.Ready && now.Path != big.Path && photos.FileOf(DlcPacks.Hash("m2g87")).EndsWith("m2g87.jpg"), "a new photo is seen at once");
        Check(Directory.GetFiles(Path.Combine(own, "Replaced")).Length == 1 && !File.Exists(Path.Combine(own, "M2G87.png")), "the old photo is kept apart");
        photos.Scan();
        Check(photos.Count == 3, "the replaced ones are not read");
        using (var b = new Bitmap(640, 360))
        {
            Check(Photos.IsBlack(b), "black image");
            using (Graphics g = Graphics.FromImage(b)) g.FillRectangle(Brushes.White, 300, 100, 60, 60);
            Check(!Photos.IsBlack(b), "dark image with something");
        }
        Check(Photos.Crop(2560, 1080) == new Rectangle(320, 0, 1920, 1080) && Photos.Crop(1280, 1024) == new Rectangle(0, 152, 1280, 720), "crop to 16:9");
        photos.CleanCache();
        Check(Directory.GetFiles(cache).Length == 0, "cache");
    }

    /// <summary>Projects the corners of vehicles of every size, to see that they are inside the photo and fill it.</summary>
    private static void Framing()
    {
        foreach (float[] s in new[] { new[] { 0.8f, 2.2f, 1.2f }, new[] { 2f, 4.6f, 1.4f }, new[] { 2.6f, 6f, 2.2f }, new[] { 3f, 9f, 4f }, new[] { 3f, 18f, 4f }, new[] { 14f, 16f, 5f } })
        {
            float d = Studio.Distance(s[0], s[1], s[2], 40f);
            double a = 38 * Math.PI / 180, up = s[2] * 0.35 + d * 0.08, tilt = Math.Atan2(up, d), most = 0;
            foreach (int x in new[] { -1, 1 })
                foreach (int y in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 })
                    {
                        double px = x * s[0] / 2, py = y * s[1] / 2, pz = z * s[2] / 2;
                        double right = px * Math.Cos(a) + py * Math.Sin(a), near = py * Math.Cos(a) - px * Math.Sin(a);
                        double ahead = d - near, high = pz - up;
                        double depth = ahead * Math.Cos(tilt) - high * Math.Sin(tilt), v = high * Math.Cos(tilt) + ahead * Math.Sin(tilt);
                        double t = Math.Tan(20 * Math.PI / 180);
                        most = Math.Max(most, Math.Max(Math.Abs(right / depth / t / (16 / 9.0)), Math.Abs(v / depth / t)));
                    }
            Check(most < 1 && most > 0.5, "framing of " + string.Join("x", s) + ": " + most.ToString("0.00"));
        }
    }

    private static void Languages(string source)
    {
        Dictionary<string, string> spanish = Language.Parse(File.ReadAllText(Path.Combine(source, "Shared", "Languages", "Spanish.txt")));
        var used = new HashSet<string>();
        foreach (string file in Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("\\obj\\")))
            foreach (string pattern in new[] { @"\bT\(""([^""]+)""", @"Begin\(""([^""]+)""", @"new KeySetting\(""\w+"", ""\w*"", ""([^""]+)""" })
                foreach (Match m in Regex.Matches(File.ReadAllText(file), pattern))
                    used.Add(m.Groups[1].Value);
        foreach (string text in used)
        {
            Check(spanish.ContainsKey(text), "without translation: " + text);
            if (spanish.TryGetValue(text, out string translated))
                Check(Regex.Matches(text, @"\{\d\}").Count == Regex.Matches(translated, @"\{\d\}").Count, "values in: " + text);
        }
        foreach (string text in spanish.Keys)
            Check(used.Contains(text), "translation never used: " + text);
        Console.WriteLine(used.Count + " texts");
    }

    private static void Packs(string folder, string expected)
    {
        Stopwatch time = Stopwatch.StartNew();
        Dictionary<uint, PackVehicle> found = DlcPacks.Read(new[] { folder, folder + "-missing" });
        Dictionary<uint, string> stock = Catalogue.ReadStock();
        List<string> addons = found.Where(f => !stock.ContainsKey(f.Key)).Select(f => f.Value.Name.ToLowerInvariant()).ToList();
        List<string> wanted = Regex.Matches(File.ReadAllText(expected), @"""([^""]+)""").Cast<Match>().Select(m => m.Groups[1].Value.ToLowerInvariant()).ToList();
        Console.WriteLine(addons.Count + " add-ons in the dlcpacks, " + time.ElapsedMilliseconds + " ms");
        Check(wanted.All(addons.Contains), "missing: " + string.Join(", ", wanted.Except(addons)));
        Console.WriteLine("others: " + string.Join(", ", addons.Except(wanted)));
    }
}
