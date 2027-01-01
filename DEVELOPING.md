# Developing Occular Mutation

Caves of Qud compiles a mod's C# files itself when it loads them, so the release ships source files, not a DLL. The build here only checks that the code compiles against your copy of the game.

## What you need

- Caves of Qud installed.
- The .NET SDK 8 or later. The installer and the programs in `dev` also need the .NET Framework 4.8 targeting pack. Windows has it; elsewhere, Mono's reference assemblies work.
- PowerShell 7.4 or later, to package a release.
- Python 3 with NumPy, only to regenerate the sounds.

## Layout

| Path | What it is |
| --- | --- |
| `OccularMutation/` | The mod: C# sources, the game's XML for commands, options and the help topic, `Strings.xml` with everything that is said and `Settings.xml` with how much, `manifest.json` and the sounds. |
| `OccularMutation.csproj` | A compile check against the game's assemblies. |
| `installer/` | The Windows installer, a .NET Framework 4.8 program that carries the mod files, and its checks in `installer/tests`. |
| `linux/setup.sh` | The Linux installer. |
| `scripts/Enable-ScriptingMods.ps1` | Turns on Qud's scripting-mods option. The Accessibility Mod Manager runs it after installing. |
| `scripts/Package-Release.ps1` | Builds all release downloads. |
| `dev/make_sounds.py` | Generates the footstep, splash and wall sounds. |
| `dev/SurroundingsChecks.csproj` | A console program that checks the wording and rules of the surroundings and aiming announcements without starting the game. |
| `dev/WordingChecks.csproj` | A console program that checks the wording of menus, status, messages, popups and aiming without starting the game. |
| `dev/SpeechCheck.csproj` | A console program that speaks one sentence through Prism without starting the game. |

## Building

```sh
dotnet build OccularMutation.csproj -p:QudDir="path/to/Caves of Qud"
```

`QudDir` defaults to the usual Steam folder on Windows. The build references the game's own assemblies, its runtime libraries included, and copies none of them.

### Game versions

The mod supports two versions of the game: the default branch, 2.0.211, and the `diaspora` beta branch, 2.0.213. When Qud compiles a mod it defines a symbol for its version, such as `BUILD_2_0_211`, and the build here defines the same symbol from your copy of the game. Code that differs between the two sits under `#if BUILD_2_0_211`, with the code for 2.0.213 and later under `#else`. A build checks only the version you have installed, so build against both when you change such code.

To try the mod, copy the `OccularMutation` folder into Qud's mods folder, with a `Native` folder inside it holding Prism: `prism.dll` on Windows or `libprism.so` on Linux. `scripts/Package-Release.ps1` downloads the right versions into `obj/prism`. Qud's mods folder is `%USERPROFILE%\AppData\LocalLow\Freehold Games\CavesOfQud\Mods` on Windows and `~/.config/unity3d/Freehold Games/CavesOfQud/Mods` on Linux. Turn on "Allow scripting mods" in Qud's options. Compile errors appear in the game's `Player.log` and in the Mods screen.

## How it fits together

Every feature is a set of Harmony patches on the game's screens and systems, one file per area: menus, character creation, exploration, the world map, targeting, Sifrah games, the tutorial and so on. `SpeechWish.cs` owns the speech session. It loads Prism once, queues and deduplicates announcements, and keeps separate channels so that a health warning isn't cut off by the next message. `SpokenText.cs` turns the game's markup and font glyphs into words. `KeyNames.cs` names keys from the player's current bindings.

The code holds no words itself. `Strings.xml` has every text, under a root of its own, for what stands under the game's root `<strings>` would replace words of the game; and the code asks for one by its ID through `Wording.cs`: `_S("Place", 2, 5)` is "2 of 5", and `Count("Drams", 1)` takes `Drams.1` where the file has it. A file of another mod or a translation can replace any of them. The numbers and lists that are a choice stand in `Settings.xml` in the same form, for `Settings.cs`.

`SurroundingsSpeech.cs` describes the world as the player moves. Qud calls its start-of-turn callbacks before it works out light and sight for the turn, so `TurnSpeech.cs` only marks a reading as due, and the reading runs in a callback after the next redraw. `LightSpeech.cs` reads the light and `ThingSpeech.cs` finds and ranks what is near, and `GroundSpeech.cs` follows the ground underfoot. The rules are in `SurroundingsText.cs`, `LightText.cs`, `PathText.cs`, `SightText.cs`, `SpaceText.cs` and `SpaceTracker.cs`, which use none of the game's types so that they can be checked on their own.

`TargetSpeech.cs` reads the ability picker and Look, and `MissileSpeech.cs` the separate picker for firing and throwing. Each picker is one long loop, so transpilers send its calls for the aiming line and for key presses through the mod. `AimSpeech.cs` works out who is in an ability's area, and `AimText.cs` holds the wording, again without the game's types. `TargetBarSpeech.cs` reads the bar above the map.

The key bindings in `Commands.xml` follow the convention of other screen reader mods, with the locator on Page Up, Page Down, Home, End and Delete, and F1 left to the game's help. Never bind Insert, which screen readers use.

## Surroundings checks

```sh
dotnet build dev/SurroundingsChecks.csproj
dev/bin/Debug/net48/OccularMutation-SurroundingsChecks.exe
```

It lists each check and ends with "All checks passed" or the number that failed.

## Wording checks

```sh
dotnet build dev/WordingChecks.csproj -p:QudDir="path/to/Caves of Qud"
dotnet run --project dev/GameRuntime.csproj -- "path/to/Caves of Qud" dev/bin/Debug/netstandard2.1/OccularMutation-WordingChecks.dll
```

The same for menus, the status keys, messages, popups, aiming and places. It doesn't start the game, but runs on the Mono that comes with it: since 2.0.213 no .NET can load the game's assemblies.

## Speech check

```sh
dotnet build dev/SpeechCheck.csproj -c Release
```

Copy `prism.dll` next to `dev/bin/Release/net48/OccularMutation-SpeechCheck.exe` and run it. It names the screen reader that Prism chose and speaks a test sentence.

## Sounds

```sh
python dev/make_sounds.py
```

This overwrites the WAV files in `OccularMutation/Sounds`. Qud plays a random variant when names end in `-1`, `-2` and so on.

## Packaging a release

1. Set `Version` in `OccularMutation/manifest.json`.
2. Run:

   ```sh
   pwsh -File scripts/Package-Release.ps1 -Version 1.2.3
   ```

   The script downloads the pinned Prism releases and checks their hashes, builds the installer around the mod files, runs the installer checks, and writes the installer and three ZIP files to `dist/`: the manual-install ZIP, the Linux ZIP and the Accessibility Mod Manager ZIP. It prints their SHA-256 hashes at the end.

`linux/setup.sh` must keep LF line endings, which `.gitattributes` enforces.

The installer checks can also be run alone, against an installer the packaging script has built:

```sh
dotnet build installer/tests/InstallerChecks.csproj -c Release
installer/tests/bin/Release/net48/InstallerChecks.exe installer/bin/Release/net48/OccularMutation-Installer.exe
```

## Pull requests

Keep `README.md` a manual for players. Explain changes that matter to developers in the pull request or in this file.
