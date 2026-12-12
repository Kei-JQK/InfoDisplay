# Publishing notes

Ready-to-paste text for the GitHub repository page. Nothing here is part of the mod.

## Repository

Name:

```
TLD-InfoDisplay
```

About (GitHub's 350-character field):

```
A small stats HUD for The Long Drive (RevaMP/BepInEx): day, distance, deaths, Munkas and rabbit kills. Six presets or drag it anywhere, custom colour and size, and counters that survive restarts.
```

Topics:

```
the-long-drive  tld  revamp  bepinex  bepinex-plugin  mod  hud  overlay  unity  csharp
```

Social preview: `screenshots/world-top-left.png` (or `screenshots/positions.png` for the six presets).

## Release v0.1.1

Title:

```
Info Display 0.1.1 — install from the mod browser, and counters that start on day one
```

Body:

```
Two fixes.

- The release zip now stores its paths with forward slashes. RevaMP's mod browser rejected the 0.1.0 zip with "Unsafe archive path" and refused to install it; installing from the mod browser works now.
- Counters are no longer lost at the start of a new world, and multiplayer guests get their own counters. The world seed is read from DataFromMenuScript.seed as soon as the world starts, instead of waiting for a loaded save, so a brand-new world counts from its first minute and a player joining a host gets a file too.

Plus everything from 0.1.0: five rows (day, distance, deaths, Munkas, rabbits), six position presets and a drag-anywhere preview, RGB colour, size, outline, per-world counters and a Reset counters button.

Install: unzip into the game folder (BepInEx/plugins/InfoDisplay), or install it straight from the RevaMP mod browser.
```

Release asset: `InfoDisplay-0.1.1.zip` (built by `package.ps1`; not committed to the repository).

## Repository layout

```
Plugin.cs        settings, counters, Harmony patches
Hud.cs           the on-screen canvas overlay
State.cs         per-world counter file
SettingsUi.cs    the RevaMP settings card controls
build.ps1        compiles the DLL against the installed game
package.ps1      builds the release zip and SHA256SUMS.txt
screenshots/     the images used by README.md
test/            the in-game harness used for the tests (not shipped)
```
