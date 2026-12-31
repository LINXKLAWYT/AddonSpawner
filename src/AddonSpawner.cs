// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, you can obtain one at https://mozilla.org/MPL/2.0/.
// Based on Add-On Vehicle Spawner by ikt: https://github.com/ikt32/GTAVAddonLoader
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using NativeUI;
using SpawnerMod;
using static SpawnerMod.Language;
using Font = GTA.UI.Font;

/// <summary>Finds the add-on vehicles, shows them by type with a photo, and creates them.</summary>
public class AddonSpawner : ModBase
{
    private const int Train = 21, PhotoWidth = 480;

    private readonly Catalogue _catalogue = new Catalogue();
    private readonly List<int> _created = new List<int>();
    private readonly Page _list, _photosPage, _stock;
    private Photos _photos;
    private Task<Dictionary<uint, PackVehicle>> _reading;
    private Func<Entry, bool> _filter = e => true;
    private Func<string> _listTitle = () => "";
    private bool _inside = true, _replace, _maximum, _keep, _byMake, _showPhotos = true, _showStock;

    // While the photos are taken
    private Camera _camera;
    private int _model;

    public AddonSpawner()
    {
        KeyList.Add(new KeySetting("menu_key", "", "Open the menu", Keys.L));
        Begin("Add-on Spawner", "AddonSpawner");
        Main = NewPage(() => _reading != null ? T("Reading the vehicles...") : T("{0} add-on vehicles", _catalogue.Addons.Count), FillMain);
        _list = NewPage(() => _listTitle(), FillList);
        _stock = NewPage(() => T("Vehicles of the game"), page => Groups(page, _catalogue.Stock));
        _photosPage = NewPage(() => T("Photos"), FillPhotos);
        Main.Menu.OnMenuOpen += sender => _photos?.Scan();
    }

    internal override string MenuKeyId => "menu_key";
    private string SettingsFile => Path.Combine(Folder, "settings.txt");

    // ---------------------------------------------------------------- data

    internal override void Start()
    {
        Section s = TextData.Parse(TextData.Read(SettingsFile)).FirstOrDefault();
        if (s != null)
        {
            ReadCommonSettings(s, false);
            _inside = s.Flag("inside", true);
            _replace = s.Flag("replace");
            _maximum = s.Flag("maximum");
            _keep = s.Flag("keep");
            _byMake = s.Flag("by_make");
            _showPhotos = s.Flag("show_photos", true);
            _showStock = s.Flag("game_vehicles");
        }
        else
            Changed();                             // so that the file exists and can be edited
        string game = GameFolder;
        // The photos of the original mod also work.
        _photos = new Photos(Path.Combine(Folder, "Photos"), Path.Combine(Path.GetTempPath(), "AddonSpawner"), Path.Combine(game, "AddonSpawner", "img"));
        _photos.CleanCache();
        try { Directory.CreateDirectory(_photos.Folder); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        _photos.Scan();
        _reading = Task.Run(() => DlcPacks.Read(new[] { "mods", "" }.Select(f => Path.Combine(game, f, "update", "x64", "dlcpacks"))));
    }

    internal override void SaveAll()
    {
        Section s = CommonSettings();
        s.Set("inside", _inside); s.Set("replace", _replace); s.Set("maximum", _maximum); s.Set("keep", _keep);
        s.Set("by_make", _byMake); s.Set("show_photos", _showPhotos); s.Set("game_vehicles", _showStock);
        Disk.Save(SettingsFile, TextData.Format("Everything here can be changed from the menu of the mod.", new[] { s }));
    }

    internal override void Update()
    {
        if (_reading != null && _reading.IsCompleted)
        {
            Dictionary<uint, PackVehicle> packs = _reading.IsFaulted ? new Dictionary<uint, PackVehicle>() : _reading.Result;
            _reading = null;
            _catalogue.Fill(packs);
            RefreshCurrent();
        }
        if (_showPhotos && !Busy && _list.Menu.Visible && _list.Menu.SelectedItem?.Tag is Entry e)
            ShowPhoto(e);
    }

    internal override void KeyPressed(KeySetting key) { }

    internal override void CleanUp()
    {
        EndStudio();
        // They are left in the street; the game removes them when they are far away.
        foreach (int car in _created.Where(Exists))
            Release(car);
    }

    // ---------------------------------------------------------------- the photo beside the menu

    private void ShowPhoto(Entry e)
    {
        Point safe = UIScreen.SafezoneBounds;
        int x = safe.X + 431 + _list.Menu.WidthOffset + 12, y = safe.Y, width = PhotoWidth, height = 270;
        Photo photo = _photos.Get(e.Id);
        bool ready = photo != null && photo.Ready;
        if (ready)
        {
            float scale = Math.Min(PhotoWidth / (float)photo.Width, 360f / photo.Height);
            width = (int)(photo.Width * scale);
            height = (int)(photo.Height * scale);
        }
        UIResRectangle.Draw(x - 4, y - 4, PhotoWidth + 8, height + 80, Color.FromArgb(210, 12, 14, 18));
        if (ready)
            Sprite.DrawTexture(photo.Path, new Point(x + (PhotoWidth - width) / 2, y), new Size(width, height));
        else
        {
            string text = photo == null ? T("Without photo") : photo.Failed ? T("The photo cannot be read") : "...";
            Write(text, x + PhotoWidth / 2, y + 95, 0.5f, Color.White, UIResText.Alignment.Centered);
            if (photo == null)
                Write("Photos\\" + e.Name + ".jpg", x + PhotoWidth / 2, y + 140, 0.35f, Color.Silver, UIResText.Alignment.Centered);
        }
        Write(e.FullTitle, x + 6, y + height + 6, 0.45f, Color.White, UIResText.Alignment.Left);
        Write(Catalogue.ClassName(e.Class) + "  -  " + e.Name, x + 6, y + height + 42, 0.32f, Color.Silver, UIResText.Alignment.Left);
    }

    private static void Write(string text, int x, int y, float size, Color colour, UIResText.Alignment side) =>
        UIResText.Draw(text, x, y, Font.ChaletLondon, size, colour, side, true, false, 0);

    // ---------------------------------------------------------------- menus

    private void FillMain(Page page)
    {
        if (_reading != null)
        {
            page.Menu.AddItem(new UIMenuItem(T("Reading the vehicles...")) { Enabled = false });
            return;
        }
        Button(page, T("Search"), T("Part of the name, the make, the model or the dlcpack."), Search);
        Button(page, T("Create by model name"), T("For any vehicle that the game has."), CreateByName);
        page.Menu.AddItem(new UIMenuSeparatorItem());
        if (_catalogue.Addons.Count == 0)
            page.Menu.AddItem(new UIMenuItem(T("There are no add-on vehicles")) { Enabled = false });
        else
        {
            Button(page, T("All"), T("All the add-on vehicles."), () => OpenList(() => T("All"), e => e.Addon), _catalogue.Addons.Count.ToString());
            Groups(page, _catalogue.Addons);
        }
        page.Menu.AddItem(new UIMenuSeparatorItem());
        if (_showStock)
            Button(page, T("Vehicles of the game"), T("The ones that are not add-ons."), () => Open(_stock), _catalogue.Stock.Count.ToString());
        Button(page, T("Photos"), T("Take the photos from the game or add your own."), () => Open(_photosPage));
        _created.RemoveAll(c => !Exists(c));
        Button(page, T("Remove the created vehicles"), T("The ones created with this mod, except the one you are in."), RemoveCreated, _created.Count.ToString());
        Button(page, T("Settings"), T("Language, key, order and how the vehicles appear."), () => Open(SettingsPage));
    }

    /// <summary>One entry for each type, or for each make.</summary>
    private void Groups(Page page, List<Entry> from)
    {
        bool addon = from == _catalogue.Addons, byMake = _byMake;
        string NameOf(Entry e) => !byMake ? Catalogue.ClassName(e.Class) : e.Make.Length > 0 ? e.Make : T("Without make");
        foreach (IGrouping<string, Entry> group in from.GroupBy(NameOf).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            string name = group.Key;
            Button(page, name, string.Join(", ", group.Take(6).Select(e => e.FullTitle)) + (group.Count() > 6 ? "..." : ""),
                () => OpenList(() => name, e => e.Addon == addon && NameOf(e) == name), group.Count().ToString());
        }
    }

    private void OpenList(Func<string> title, Func<Entry, bool> filter)
    {
        _listTitle = title;
        _filter = filter;
        _list.Menu.Clear();                        // so that it starts from the first one
        Open(_list);
    }

    private void FillList(Page page)
    {
        foreach (Entry e in _catalogue.Addons.Concat(_catalogue.Stock).Where(_filter))
        {
            string help = T("Model: {0}", e.Name) + "~n~" + T("Type: {0}", Catalogue.ClassName(e.Class));
            if (e.Pack.Length > 0)
                help += "~n~" + T("Dlcpack: {0}", e.Pack);
            var item = new UIMenuItem(e.FullTitle, help) { Tag = e };
            item.Activated += (menu, i) => Create(e.Id, e.FullTitle);
            page.Menu.AddItem(item);
        }
        if (page.Menu.Size == 0)
            page.Menu.AddItem(new UIMenuItem(T("Nothing found")) { Enabled = false });
    }

    private void Search()
    {
        string text = Ask("");
        if (!string.IsNullOrEmpty(text))
            OpenList(() => T("Search: {0}", text), e => (e.Addon || _showStock) && Catalogue.Matches(e, text));
    }

    private void CreateByName()
    {
        string text = Ask("");
        if (string.IsNullOrEmpty(text))
            return;
        uint hash = Photos.ModelOf(text + ".x");
        Create(hash, _catalogue.Find(hash)?.FullTitle ?? text);
    }

    private void FillPhotos(Page page)
    {
        int missing = _catalogue.Addons.Count(e => !_photos.Has(e.Id));
        Button(page, T("Photo of this vehicle"), T("The one you are in, or the nearest. Move the camera as you like and press Enter."), PhotoByHand);
        Button(page, T("Automatic photos"), T("Photographs one by one the add-ons that have none. Do it on foot, by day and in an open and flat place. Press it twice."),
            PhotoOfAll, missing.ToString());
        Button(page, T("Open the folder"), T("Your own images go there, named as the model: {0}", "m2g87.jpg"), () =>
        {
            Directory.CreateDirectory(_photos.Folder);
            Process.Start("explorer.exe", "\"" + _photos.Folder + "\"")?.Dispose();
        });
    }

    internal override void AddSettings(Page page)
    {
        Check(page, T("Get in when it appears"), T("Without it, the vehicle appears beside you."), _inside, on => { _inside = on; Changed(); });
        Check(page, T("Replace the current one"), T("Removes the vehicle that you are driving and puts the new one in its place."), _replace, on => { _replace = on; Changed(); });
        Check(page, T("Maximum performance"), T("With the best engine, brakes, gearbox and turbo."), _maximum, on => { _maximum = on; Changed(); });
        Check(page, T("Do not let it disappear"), T("The game does not remove it when you go away, until it closes."), _keep, on => { _keep = on; Changed(); });
        Choice(page, T("Order by"), T("How the vehicles are separated in the menu."), new[] { T("Type"), T("Make") }, _byMake ? 1 : 0, n => { _byMake = n == 1; Changed(); });
        Check(page, T("Show the photos"), T("Beside the menu."), _showPhotos, on => { _showPhotos = on; Changed(); });
        Check(page, T("Vehicles of the game"), T("Adds a section with the ones that are not add-ons."), _showStock, on => { _showStock = on; Changed(); });
    }

    // ---------------------------------------------------------------- creating vehicles

    private static bool Exists(int entity) => entity != 0 && Function.Call<bool>(Hash.DOES_ENTITY_EXIST, entity);
    private static void Release(int car) => (Entity.FromHandle(car) as Vehicle)?.MarkAsNoLongerNeeded();

    /// <summary>Loads the model. False if it does not exist or takes too long.</summary>
    private bool Load(uint hash, int milliseconds, Func<bool> cancelled = null)
    {
        if (!Catalogue.Exists(hash))
            return false;
        Function.Call(Hash.REQUEST_MODEL, hash);
        PumpUntil(milliseconds, () => Function.Call<bool>(Hash.HAS_MODEL_LOADED, hash) || cancelled != null && cancelled());
        bool loaded = Function.Call<bool>(Hash.HAS_MODEL_LOADED, hash);
        if (!loaded)
            Function.Call(Hash.SET_MODEL_AS_NO_LONGER_NEEDED, hash);
        return loaded;
    }

    private static float WidthOf(int model)
    {
        (Vector3 a, Vector3 b) = new GTA.Model(model).Dimensions;
        return b.X - a.X;
    }

    private void Create(uint hash, string title)
    {
        if (Busy || Game.Player.Character.IsDead)
            return;
        if (!Catalogue.Exists(hash))
        {
            GameTools.Notify(T("The game does not have this vehicle: {0}", title));
            return;
        }
        if (Function.Call<bool>(Hash.IS_THIS_MODEL_A_TRAIN, hash))
        {
            GameTools.Notify(T("Trains cannot be created."));
            return;
        }
        Busy = true;
        try
        {
            GTA.UI.Screen.ShowSubtitle(T("Loading {0}...", title), 15000);
            bool loaded = Load(hash, 15000);
            GTA.UI.Screen.ShowSubtitle(" ", 1);
            Ped player = Game.Player.Character;
            if (!loaded)
                GameTools.Notify(T("{0} could not be loaded.", title));
            else if (!player.IsDead)
                Place(hash, title, player);
            Function.Call(Hash.SET_MODEL_AS_NO_LONGER_NEEDED, hash);
        }
        finally { Busy = false; }
    }

    private void Place(uint hash, string title, Ped player)
    {
        Vehicle old = player.CurrentVehicle;
        // Trailers have no seats.
        bool inside = _inside && Function.Call<int>(Hash.GET_VEHICLE_MODEL_NUMBER_OF_SEATS, hash) > 0;
        bool replace = inside && _replace && old != null && old.Driver == player && old.PassengerCount == 0;
        Vector3 position = player.Position, speed = Vector3.Zero;
        float heading = player.Heading;
        if (old != null)
        {
            position = old.Position;
            heading = old.Heading;
            speed = old.Velocity;
        }
        if (replace)
        {
            _created.Remove(old.Handle);
            old.IsPersistent = true;               // the game only lets a script delete what is its own
            old.Delete();
        }
        else if (old != null || !inside)
        {
            Entity from = (Entity)old ?? player;
            float side = WidthOf(unchecked((int)hash)) / 2f + 1f + (old != null ? WidthOf(old.Model.Hash) / 2f : 0.5f);
            position = from.GetOffsetPosition(new Vector3(side, 0f, 0f));
        }
        int car = Function.Call<int>(Hash.CREATE_VEHICLE, hash, position.X, position.Y, position.Z, heading, false, false, false);
        if (!Exists(car))
        {
            GameTools.Notify(T("{0} could not be created.", title));
            return;
        }
        _created.Add(car);
        Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, car, true, true);
        Function.Call(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, car, 5f);
        Function.Call(Hash.SET_VEHICLE_DIRT_LEVEL, car, 0f);
        Function.Call(Hash.SET_VEHICLE_HAS_BEEN_OWNED_BY_PLAYER, car, true);
        Function.Call(Hash.SET_VEHICLE_NEEDS_TO_BE_HOTWIRED, car, false);
        if (_maximum)
            Improve(car);
        if (inside)
        {
            Function.Call(Hash.SET_PED_INTO_VEHICLE, player, car, -1);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, car, true, true, false);
            if (replace)
                Function.Call(Hash.SET_ENTITY_VELOCITY, car, speed.X, speed.Y, speed.Z);
        }
        if (!_keep)
            Release(car);
        GTA.UI.Screen.ShowSubtitle(title, 2500);
        RefreshCurrent();
    }

    private static void Improve(int car)
    {
        Function.Call(Hash.SET_VEHICLE_MOD_KIT, car, 0);
        foreach (int part in new[] { 11, 12, 13, 15, 16 })     // engine, brakes, gearbox, suspension and armour
        {
            int count = Function.Call<int>(Hash.GET_NUM_VEHICLE_MODS, car, part);
            if (count > 0)
                Function.Call(Hash.SET_VEHICLE_MOD, car, part, count - 1, false);
        }
        Function.Call(Hash.TOGGLE_VEHICLE_MOD, car, 18, true); // turbo
    }

    private void RemoveCreated()
    {
        int current = Game.Player.Character.CurrentVehicle?.Handle ?? 0, removed = 0;
        foreach (int car in _created.Where(c => c != current && Exists(c)).ToList())
            if (Entity.FromHandle(car) is Vehicle v)
            {
                v.IsPersistent = true;
                v.Delete();
                removed++;
            }
        _created.RemoveAll(c => c != current);
        GameTools.Notify(T("Vehicles removed: {0}", removed));
        RefreshCurrent();
    }

    // ---------------------------------------------------------------- photos

    private enum Answer { None, Yes, No }

    /// <summary>One frame without the interface of the game, reading Enter and Backspace.</summary>
    private Answer PhotoFrame(string text, bool freeCamera)
    {
        if (freeCamera)
        {
            foreach (int control in new[] { 24, 25, 27, 68, 69, 70, 75, 140, 141, 142, 176, 177, 199, 200, 257 })
                Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, control, true);
        }
        else
            Function.Call(Hash.DISABLE_ALL_CONTROL_ACTIONS, 0);
        Function.Call(Hash.HIDE_HUD_AND_RADAR_THIS_FRAME);
        Function.Call(Hash.THEFEED_HIDE_THIS_FRAME);
        Function.Call(Hash.SET_ENTITY_LOCALLY_INVISIBLE, Game.Player.Character);
        if (text != null)
            Write(text, (int)(UIScreen.ResolutionMaintainRatio.Width / 2f), 960, 0.5f, Color.White, UIResText.Alignment.Centered);
        Pump();
        bool Pressed(int control) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, control);
        return Game.Player.Character.IsDead || Pressed(177) ? Answer.No : Pressed(176) ? Answer.Yes : Answer.None;
    }

    /// <summary>Waits until the texts are gone from the screen, and takes it.</summary>
    private bool Shoot(Entry e, bool freeCamera)
    {
        for (int i = 0; i < 12; i++)
            PhotoFrame(null, freeCamera);
        try { return _photos.Take(e.Name); }
        catch (Exception x) when (x is IOException || x is UnauthorizedAccessException || x is ExternalException || x is System.ComponentModel.Win32Exception) { return false; }
    }

    private static string WhyNot() => T("The photo could not be taken. Set the game to borderless window and try again.");

    private void PhotoByHand()
    {
        Ped player = Game.Player.Character;
        Vehicle v = player.CurrentVehicle ?? World.GetClosestVehicle(player.Position, 15f);
        Entry e = v == null ? null : _catalogue.Find(unchecked((uint)v.Model.Hash));
        if (e == null)
        {
            GameTools.Notify(T("Get in the vehicle or stay next to it."));
            return;
        }
        if (_photos.Has(e.Id) && !Confirmed(e.Id))
        {
            GTA.UI.Screen.ShowSubtitle(T("It already has a photo. Do it again to replace it: {0}", e.FullTitle), 4000);
            return;
        }
        Pool.CloseAllMenus();
        Busy = true;
        try
        {
            for (int end = Later(300); !Due(end);)
                PhotoFrame(null, true);            // the Enter of the menu is not for the photo
            Answer answer;
            while ((answer = PhotoFrame(T("{0}: Enter takes the photo, Backspace cancels", e.FullTitle), true)) == Answer.None) { }
            if (answer == Answer.Yes)
                GameTools.Notify(Shoot(e, true) ? T("Photo saved: {0}", e.FullTitle) : WhyNot());
        }
        finally { Busy = false; }
    }

    private void PhotoOfAll()
    {
        Ped player = Game.Player.Character;
        List<Entry> missing = _catalogue.Addons.Where(e => !_photos.Has(e.Id)).ToList();
        if (missing.Count == 0)
        {
            GameTools.Notify(T("Every add-on has its photo."));
            return;
        }
        if (player.IsInVehicle() || player.IsDead)
        {
            GameTools.Notify(T("Get out of the vehicle first."));
            return;
        }
        if (!Confirmed("photos"))
        {
            GTA.UI.Screen.ShowSubtitle(T("Do it again to take {0} photos.", missing.Count), 4000);
            return;
        }
        Pool.CloseAllMenus();
        Busy = true;
        int taken = 0, number = 0, failedInARow = 0;
        var skipped = new List<string>();
        try
        {
            Vector3 place = player.Position, forward = player.ForwardVector;
            player.IsPositionFrozen = true;
            _camera = World.CreateCamera(place, Vector3.Zero, 40f);
            for (int end = Later(300); !Due(end);)
                PhotoFrame(null, false);
            foreach (Entry e in missing)
            {
                number++;
                bool? result = PhotoOf(e, place, forward, T("Photo {0} of {1}: {2}. Backspace stops.", number, missing.Count, e.FullTitle));
                if (result == null)
                    break;
                failedInARow = result.Value ? 0 : failedInARow + 1;
                if (result.Value)
                    taken++;
                else
                    skipped.Add(e.Name);
                if (failedInARow == 3 && taken == 0)
                {
                    GameTools.Notify(WhyNot());
                    break;
                }
            }
        }
        finally
        {
            EndStudio();
            player.IsPositionFrozen = false;
            Busy = false;
        }
        GameTools.Notify(T("Photos taken: {0}", taken) + (skipped.Count == 0 ? "" : "~n~" + T("Without photo: {0}", TextData.Clean(string.Join(", ", skipped), 90))));
    }

    /// <summary>Puts the vehicle in front of the player and photographs it from a front corner. Null if it was cancelled.</summary>
    private bool? PhotoOf(Entry e, Vector3 place, Vector3 forward, string text)
    {
        bool cancelled = false;
        void Frames(int milliseconds, Func<bool> done)
        {
            for (int end = Later(milliseconds); !cancelled && !Due(end) && !done();)
                cancelled = PhotoFrame(text, false) == Answer.No;
        }
        if (e.Class == Train || !Catalogue.Exists(e.Id))
            return false;
        Function.Call(Hash.REQUEST_MODEL, e.Id);
        Frames(15000, () => Function.Call<bool>(Hash.HAS_MODEL_LOADED, e.Id));
        if (cancelled || !Function.Call<bool>(Hash.HAS_MODEL_LOADED, e.Id))
        {
            Function.Call(Hash.SET_MODEL_AS_NO_LONGER_NEEDED, e.Id);
            return cancelled ? (bool?)null : false;
        }
        (Vector3 low, Vector3 high) = new GTA.Model(unchecked((int)e.Id)).Dimensions;
        Vector3 size = high - low;
        Vector3 at = place + forward * (size.Y / 2f + 4f);
        // The nose points to one side of the player, so that the front and a side are seen.
        float heading = Function.Call<float>(Hash.GET_HEADING_FROM_VECTOR_2D, -forward.X, -forward.Y) + 38f;
        _model = Function.Call<int>(Hash.CREATE_VEHICLE, e.Id, at.X, at.Y, at.Z, heading, false, false, false);
        Function.Call(Hash.SET_MODEL_AS_NO_LONGER_NEEDED, e.Id);
        if (!Exists(_model))
            return false;
        try
        {
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, _model, true, true);
            Function.Call(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, _model, 5f);
            Function.Call(Hash.SET_VEHICLE_DIRT_LEVEL, _model, 0f);
            Function.Call(Hash.FREEZE_ENTITY_POSITION, _model, true);
            Vector3 centre = Function.Call<Vector3>(Hash.GET_OFFSET_FROM_ENTITY_IN_WORLD_COORDS, _model, 0f, (low.Y + high.Y) / 2f, (low.Z + high.Z) / 2f);
            float distance = Studio.Distance(size.X, size.Y, size.Z, 40f);
            _camera.Position = centre - forward * distance + new Vector3(0f, 0f, size.Z * 0.35f + distance * 0.08f);
            _camera.PointAt(centre);
            World.RenderingCamera = _camera;
            Frames(1200, () => false);             // the textures finish loading
            // Another window in front: wait for the player to come back.
            while (!cancelled && !Photos.GameInFront)
                cancelled = PhotoFrame(text, false) == Answer.No;
            return cancelled ? (bool?)null : Shoot(e, false);
        }
        finally { RemoveModel(); }
    }

    private void RemoveModel()
    {
        if (Exists(_model))
            Entity.FromHandle(_model)?.Delete();
        _model = 0;
    }

    private void EndStudio()
    {
        RemoveModel();
        if (_camera == null)
            return;
        World.RenderingCamera = null;
        _camera.Delete();
        _camera = null;
        Game.Player.Character.IsPositionFrozen = false;
    }
}
