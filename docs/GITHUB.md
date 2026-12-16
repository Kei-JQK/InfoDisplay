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

## Release v0.1.2

Title:

```
Info Display 0.1.2 — late joins, Remember, and seed-0 worlds
```

Body:

```
Four fixes, all in where the counters live.

- A player who joins late no longer counts the session's earlier kills again. RevaMP replays every earlier kill as a Break so the corpses show up; with RevaMP's multiplayer API 8 the mod reads MpApi.BreakIsPast and skips those. Without RevaMP, or with an older one, every Break counts as before.
- Turning Remember back on in the middle of a world now adds that world's saved counts to the session's, instead of overwriting them.
- Worlds with seed 0 (an empty seed field) are no longer filed under the last loaded save's name, which the game never clears. A new one gets its own key, and saves.txt records which saves belong to it (the autosaves' rotation included), so loading any of them later finds the counts.
- A new world's file and log line no longer carry the last loaded save's name; the name is used only when the world is that loaded save.

Install: unzip into the game folder (BepInEx/plugins/InfoDisplay), or install it straight from the RevaMP mod browser.
```

Release asset: `InfoDisplay-0.1.2.zip` (built by `package.ps1`; not committed to the repository).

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
