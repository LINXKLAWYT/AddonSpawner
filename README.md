# Add-on Spawner 1.0

*[Español](README.es.md)*

**[Download](../../releases/latest)** · [All my GTA V mods](https://linxklawyt.github.io/klaw-gta-mods/)

Finds the add-on vehicles of GTA V, shows them by type with a photo, and creates them. You do not have to write their names.

Based on [Add-On Vehicle Spawner by ikt](https://github.com/ikt32/GTAVAddonLoader), written again in C# with other menus and functions.

## Requirements

- GTA V **Legacy**, story mode. Not for GTA Online or GTA V Enhanced.
- [ScriptHookV](https://www.dev-c.com/gtav/scripthookv/)
- [ScriptHookVDotNet 3](https://github.com/scripthookvdotnet/scripthookvdotnet-nightly/releases), 3.7 or newer
- [NativeUICompat](https://github.com/LINXKLAWYT/NativeUICompat) (included)

## Installation

1. Close the game.
2. Copy the `scripts` folder of the ZIP into the folder of GTA V, where `GTA5.exe` is.
3. Start the story mode and press **L**.

## How to use

- The vehicles are ordered by type, or by make if you change it in *Settings*. There is also a search.
- In *Settings*: get in when it appears, replace the current vehicle, maximum performance, and more.
- The language is in *Settings*: English and Spanish.

### Photos

- **Yours:** in `scripts/AddonSpawner/Photos`, named as the model: `mycar.jpg`. PNG, JPG and BMP of any size. The menu shows the name that each one needs. The images of the original mod (`AddonSpawner/img`) also work.
- **From the game:** in *Photos*, one by hand or all the missing ones automatically. The game has to be in borderless window.

The names are read from the dlcpacks. The encrypted ones also work, but they show a number instead of the name.

## Status

Works in the game with build **1.0.3889.0**.

## Build

With the [.NET SDK](https://dotnet.microsoft.com/download) and Git:

```
git clone https://github.com/LINXKLAWYT/NativeUICompat
git clone https://github.com/LINXKLAWYT/AddonSpawner
dotnet build -c Release AddonSpawner/src
```

`tests` has the checks.

## Made with AI

The code was written with an AI (Claude). The idea, the decisions and the tests in the game are by Klaw.

## Credits and licence

Based on the work of [ikt](https://github.com/ikt32). Mozilla Public License 2.0: see `LICENSE`. The files based on the original are `src/Catalogue.cs` and `src/AddonSpawner.cs`.
