// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, you can obtain one at https://mozilla.org/MPL/2.0/.
// Based on Add-On Vehicle Spawner by ikt: https://github.com/ikt32/GTAVAddonLoader
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using GTA;
using GTA.Native;
using static SpawnerMod.Language;

namespace SpawnerMod
{
    /// <summary>A vehicle that can be created.</summary>
    internal sealed class Entry
    {
        public uint Id;
        /// <summary>Name of the model, or its number if it is not known.</summary>
        public string Name;
        public string Pack = "", Make = "", Title = "";
        public int Class;
        public bool Addon;
        public string FullTitle => Make.Length == 0 ? Title : Make + " " + Title;
    }

    /// <summary>The vehicles that the game has, separated in add-ons and its own.</summary>
    internal sealed class Catalogue
    {
        public readonly List<Entry> Addons = new List<Entry>(), Stock = new List<Entry>();
        public Entry Find(uint hash) => Addons.Concat(Stock).FirstOrDefault(m => m.Id == hash);

        public static string ClassName(int number)
        {
            string text = TextData.Clean(Game.GetLocalizedString("VEH_CLASS_" + number));
            return text.Length == 0 || text == "NULL" ? T("Others") : text;
        }

        public static bool Exists(uint hash) =>
            Function.Call<bool>(Hash.IS_MODEL_IN_CDIMAGE, hash) && Function.Call<bool>(Hash.IS_MODEL_A_VEHICLE, hash);

        /// <summary>Names and numbers of the vehicles of the game.</summary>
        internal static Dictionary<uint, string> ReadStock()
        {
            var stock = new Dictionary<uint, string>();
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("StockVehicles")))
                for (string line; (line = reader.ReadLine()) != null;)
                    if (line.Length > 0 && line[0] != ';')
                        stock[uint.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) ? number : DlcPacks.Hash(line)] = line;
            return stock;
        }

        /// <summary>Every vehicle that the game has loaded. Only the current versions of ScriptHookVDotNet have it.</summary>
        private static IEnumerable<uint> FromGame()
        {
            try
            {
                var all = typeof(Vehicle).GetMethod("GetAllModelValues", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null)?.Invoke(null, null) as int[];
                return (all ?? new int[0]).Select(h => unchecked((uint)h));
            }
            catch (TargetInvocationException) { return new uint[0]; }
        }

        public void Fill(Dictionary<uint, PackVehicle> packs)
        {
            Addons.Clear();
            Stock.Clear();
            Dictionary<uint, string> stock = ReadStock();
            // Some add-ons use the name of a car of the game, and would look like that one.
            var stockLabels = new HashSet<string>(stock.Keys.Where(Exists).Select(Label), StringComparer.OrdinalIgnoreCase);
            foreach (uint hash in FromGame().Concat(packs.Keys).Concat(stock.Keys).Distinct().Where(Exists))
            {
                bool own = stock.TryGetValue(hash, out string name);
                packs.TryGetValue(hash, out PackVehicle pack);
                string label = Label(hash);
                var m = new Entry { Id = hash, Addon = !own, Class = Function.Call<int>(Hash.GET_VEHICLE_CLASS_FROM_NAME, hash), Pack = own ? "" : pack?.Pack ?? "" };
                m.Name = own ? name : pack?.Name ?? (DlcPacks.Hash(label) == hash ? label.ToLowerInvariant() : "0x" + hash.ToString("X8"));
                if (!own && stockLabels.Contains(label))
                    m.Title = m.Name;
                else
                {
                    m.Title = Text(label);
                    if (m.Title.Length == 0)
                        m.Title = label.Length == 0 || label == "CARNOTFOUND" ? m.Name : TextData.Clean(label);
                    m.Make = Text(Function.Call<string>(Hash.GET_MAKE_NAME_FROM_VEHICLE_MODEL, hash));
                }
                (own ? Stock : Addons).Add(m);
            }
            foreach (List<Entry> list in new[] { Addons, Stock })
                Arrange(list);
        }

        /// <summary>By make and name, telling apart the ones that have the same.</summary>
        internal static void Arrange(List<Entry> list)
        {
            foreach (IGrouping<string, Entry> same in list.GroupBy(m => m.FullTitle, StringComparer.CurrentCultureIgnoreCase).Where(g => g.Count() > 1).ToList())
                foreach (Entry m in same)
                    m.Title += " (" + m.Name + ")";
            list.Sort((a, b) =>
            {
                int make = string.Compare(a.Make, b.Make, StringComparison.CurrentCultureIgnoreCase);
                return make != 0 ? make : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
            });
        }

        internal static bool Matches(Entry m, string text) => text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .All(word => new[] { m.FullTitle, m.Name, m.Pack }.Any(t => t.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0));

        private static string Label(uint hash) => Function.Call<string>(Hash.GET_DISPLAY_NAME_FROM_VEHICLE_MODEL, hash) ?? "";
        private static string Text(string label)
        {
            string text = string.IsNullOrEmpty(label) ? "" : TextData.Clean(Game.GetLocalizedString(label));
            return text == "NULL" ? "" : text;
        }
    }
}
