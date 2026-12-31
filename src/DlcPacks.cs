using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace SpawnerMod
{
    /// <summary>A vehicle written in a dlcpack.</summary>
    internal sealed class PackVehicle
    {
        public string Name, Pack;
    }

    /// <summary>
    /// Reads the names of the vehicles from the dlcpacks, which the game only keeps as numbers.
    /// Only the archives that OpenIV leaves open can be read; the ones of the game are encrypted and are skipped.
    /// </summary>
    internal static class DlcPacks
    {
        private const uint Magic = 0x52504637, Open = 0x4E45504F, Folder = 0x7FFFFF00;
        private const int MaxText = 20000000;

        /// <summary>The hash that the game uses for the names of the models.</summary>
        public static uint Hash(string name)
        {
            uint h = 0;
            foreach (byte b in Encoding.UTF8.GetBytes(name.ToLowerInvariant()))
            {
                h += b;
                h += h << 10;
                h ^= h >> 6;
            }
            h += h << 3;
            h ^= h >> 11;
            return h + (h << 15);
        }

        public static Dictionary<uint, PackVehicle> Read(IEnumerable<string> folders)
        {
            var found = new Dictionary<uint, PackVehicle>();
            foreach (string folder in folders)
            {
                if (!Directory.Exists(folder))
                    continue;
                foreach (string pack in Directory.GetDirectories(folder))
                {
                    string file = Path.Combine(pack, "dlc.rpf");
                    try
                    {
                        if (File.Exists(file))
                            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536))
                                ReadArchive(stream, 0, Path.GetFileName(pack), found, 0);
                    }
                    catch (Exception) { /* damaged or in use: its vehicles still appear, without this name */ }
                }
            }
            return found;
        }

        private static byte[] Bytes(Stream s, long at, int count)
        {
            if (at < 0 || count < 0 || at + count > s.Length)
                throw new InvalidDataException();
            var data = new byte[count];
            s.Position = at;
            for (int done = 0; done < count;)
            {
                int n = s.Read(data, done, count - done);
                if (n <= 0)
                    throw new EndOfStreamException();
                done += n;
            }
            return data;
        }

        private static void ReadArchive(Stream s, long start, string pack, Dictionary<uint, PackVehicle> found, int depth)
        {
            byte[] head = Bytes(s, start, 16);
            uint encryption = BitConverter.ToUInt32(head, 12);
            if (depth > 4 || BitConverter.ToUInt32(head, 0) != Magic || (encryption != Open && encryption != 0))
                return;
            int entries = BitConverter.ToInt32(head, 4), namesLength = BitConverter.ToInt32(head, 8) & 0xFFFFFFF;
            if (entries < 0 || entries > 1000000)
                return;
            byte[] table = Bytes(s, start + 16, entries * 16), names = Bytes(s, start + 16 + entries * 16L, namesLength);
            for (int i = 0; i < entries; i++)
            {
                int e = i * 16;
                if (BitConverter.ToUInt32(table, e + 4) == Folder)
                    continue;
                ulong packed = BitConverter.ToUInt64(table, e);
                long offset = (long)(packed >> 40);
                if ((offset & 0x800000) != 0)
                    continue;                       // models and textures
                string name = Name(names, (int)(packed & 0xFFFF));
                bool archive = name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
                if (!archive && !name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    continue;
                int stored = (int)(packed >> 16 & 0xFFFFFF);
                uint real = BitConverter.ToUInt32(table, e + 8), encrypted = BitConverter.ToUInt32(table, e + 12);
                try
                {
                    if (archive)
                        ReadArchive(s, start + offset * 512, pack, found, depth + 1);
                    else if (encrypted == 0 && real < MaxText)
                        Find(Text(s, start + offset * 512, stored, (int)real), pack, found);
                }
                catch (InvalidDataException) { /* only this file is damaged */ }
            }
        }

        private static string Name(byte[] names, int at)
        {
            int end = at;
            while (end < names.Length && names[end] != 0)
                end++;
            return at < names.Length ? Encoding.UTF8.GetString(names, at, end - at) : "";
        }

        private static string Text(Stream s, long at, int stored, int real)
        {
            byte[] data = Bytes(s, at, stored == 0 ? real : stored);
            if (stored == 0)
                return Encoding.UTF8.GetString(data);
            using (var reader = new StreamReader(new DeflateStream(new MemoryStream(data), CompressionMode.Decompress), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        internal static void Find(string text, string pack, Dictionary<uint, PackVehicle> found)
        {
            if (text.IndexOf("CVehicleModelInfo__InitDataList", StringComparison.Ordinal) < 0)
                return;
            foreach (Match m in Regex.Matches(text, @"<modelName>\s*([^<\s]+)\s*</modelName>"))
            {
                string name = m.Groups[1].Value;
                uint hash = Hash(name);
                if (!found.ContainsKey(hash))
                    found[hash] = new PackVehicle { Name = name, Pack = pack };
            }
        }
    }
}
