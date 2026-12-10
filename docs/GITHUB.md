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

## Release v0.1.0

Title:

```
Info Display 0.1.0 — day, distance, deaths and kills on screen
```

Body:

```
Five lines, no fuss: the day you are on, the kilometres you have driven, your deaths, and how many Munkas and rabbits you have killed.

- Six position presets, or drag the 16:9 preview in the settings card to put the overlay anywhere (the plate and the overlay are both kept on screen)
- Font colour on R/G/B sliders with a live swatch and hex, size 8-96 px, margin 0-160 px, switchable black outline
- Counters are per world (by save seed) and survive restarts; a Reset counters button starts the world again
- Kills are counted at Break, so corpses loaded from a save are never counted twice
- Hides itself in every game menu, the inventory and RevaMP's screens

Install: unzip into the game folder (BepInEx/plugins/InfoDisplay). Tested on the TEST save with RevaMP 0.69.5 / BepInEx 5.4.23.5.
```

Release asset: `InfoDisplay-0.1.0.zip` (built by `package.ps1`; not committed to the repository).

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
