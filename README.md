# Info Display — a small stats overlay for The Long Drive (RevaMP / BepInEx)

Version **0.1.1** · Target: The Long Drive beta **2024.11.26b_test**, TLD RevaMP **0.69.5**, BepInEx **5.4.23.5**
Plugin GUID: `keijqk.infodisplay` · Licence: GPL-3.0 · [Changelog](CHANGELOG.md)

A five-line overlay that stays out of the way:

```
Day 3
Distance: 128.4 km
Deaths: 2
Munkas: 7
Rabbits: 15
```

Every row can be switched off, the whole panel can sit in any of six places, and the colour and the
size are yours. Everything is set from **Mods → Info Display → Settings** in RevaMP's mod list.

![Overlay, top left](screenshots/world-top-left.png)

Size and colour are yours, too:

![Large yellow overlay](screenshots/world-large.png)

## Settings

Open **Mods → Info Display → Settings**. The card is RevaMP's own; this mod replaces the controls
that a HUD needs with its own:

![Info Display in RevaMP's mod list](screenshots/mod-list.png)

| Setting | What it does | Default |
| --- | --- | --- |
| `Enabled` | Shows or hides the whole overlay. The counters keep counting while it is off. | On |
| `Position` | Six preset buttons (top left, top right, bottom left, bottom right, top centre, bottom centre) **and a preview box you can drag** to put the overlay anywhere. | Top left |
| `Outline` | A thin black outline around the letters, so they read over a bright noon sky. | On |
| `Remember` | Keeps day/death/kill counts for each world between sessions (see below). | On |
| `Color` | Three 0-255 sliders (R, G, B) and the resulting `#RRGGBB` in the TEXT header. | `#FFFFFF` |
| `FontSize` | Slider, 8-96 px at 1080p. The overlay scales with the resolution. | 22 |
| `Margin` | Slider, 0-160 px from the chosen screen edge. | 12 |
| `ShowDays` … `ShowRabbits` | One switch per row. | On |

A **Reset counters** button sits in the card's top right corner and starts the current world again at
day 1 with zero deaths and kills.

![The settings card](screenshots/settings.png)

![Colour, size and the reset button](screenshots/settings-text.png)

## Position: presets, or drag it where you want

The Position row is both: the six presets are buttons, and the 16:9 box under them is a live preview
of the screen. Pick a preset and the overlay jumps to that corner (the margin setting is respected);
or grab the small plate inside the preview and drag it anywhere, and the overlay follows exactly —
the plate is the centre of the overlay, so it is easy to place it next to the speedometer, above the
inventory prompt or anywhere else. The plate's four corners are kept inside the preview, and the
overlay itself is nudged back so its whole block stays on screen even at 96 px. A drag switches the
setting to `Custom` and stores the position as two fractions (0-1 across and down) in the config
file; clicking a preset switches it back. The two fraction entries are hidden from the card, so it
stays one tidy row.

![Free placement](screenshots/settings-drag.png)

Dragged all the way into a corner, the plate stops at the edge instead of hanging out:

![Clamped at the corner](screenshots/settings-clamped.png)

The six presets, on the same save:

![All six positions](screenshots/positions.png)

Changes apply live: drag a slider and the overlay on screen changes before you let go. The values are
saved in `BepInEx\config\keijqk.infodisplay.cfg`; a slider drag writes the file once, when the drag
ends, not on every pixel.

## What the five numbers are

The game keeps **no day count and no statistics**, so this mod has to define its numbers. This is
exactly how each one is taken:

| Row | Source | Scope |
| --- | --- | --- |
| `Day N` | The day/night cycle (`napszakvaltakozas.t`). The mod counts a day each time the cycle passes dawn, and remembers the total per world. | Per world |
| `Distance` | `saveproperties.driven` — the same km figure the load/save screen prints (`!0000 km`). One decimal here so you can see it move. | Per save |
| `Deaths` | `fpscontroller.Death2`, the real death path after the god-mode check, and only for the local player. | Per world |
| `Munkas` | `breakablescript.Break` on anything that has the zombie AI (`newAiScript`), i.e. a Munkas whose health reached zero — shot, run over, blown up. | Per world |
| `Rabbits` | The same `Break`, on a breakable whose animal AI owns a `nyulscript`. | Per world |

Kills are counted at `Break`, not at the creature's `Die`, for a reason: loading a save calls `Die`
on every Munkas that was already dead in it (`save_newai.Load`), so a `Die` hook would add the
corpses again on every load. `Break` is never called by a save load, and its own `destroyed` flag
tells a second call from the first, so a ragdoll never counts twice.

### "Per world" and Remember

Deaths and kills have to live somewhere, and the save has no room for them, so the mod writes one
small text file per world:

```
BepInEx\config\InfoDisplay\seed-123456789.txt
```

The world is named by its seed, which every autosave of the same playthrough shares — so dying and
being reloaded into the autosave does not wipe the count. A world with seed 0 (an empty seed field)
has no seed to go by: a new one gets its own file (`new-<date>-<time>.txt`), and `saves.txt` records
which saves belong to it as the game makes them (the autosaves' rotation included), so loading any of
them later finds its counts. The seed is taken from the world the moment it starts (`DataFromMenuScript.seed`): a new game
generates one, a loaded save copies its own in, and a player joining a host receives the host's. That
matters in two places: a brand-new world counts from its first minute, before any save exists, and a
multiplayer guest gets a file too, instead of nothing. The file holds the day, deaths, Munkas and
rabbits; it is written at most every two seconds, and at once for a death. **No save file is
modified.** Deleting the folder resets every world's counters; turning `Remember` off makes every
world load start again at day 1. Turning it back on in the middle of a world adds that world's saved
counts to the ones made since, so nothing already saved is lost.

The day count starts at 1 the first time the mod sees a world: the game has no day count to read, so
a save that was already months old when the mod was installed starts from 1.

## Install

Unzip `InfoDisplay-0.1.1.zip` into the game root (the folder containing `TheLongDrive.exe`), or
install it from **RevaMP's mod browser** (its paths are plain forward slashes, which is what the
browser's archive check expects). It adds:

```
<game folder>\BepInEx\plugins\InfoDisplay\InfoDisplay.dll
```

You can also drop the DLL into any one subfolder of `BepInEx\plugins\`. No separate Harmony download
is needed: the patches use the `0Harmony.dll` that ships with BepInEx 5.

Check `BepInEx\LogOutput.log` for:

```
[Info   :Info Display] position buttons, colour/size sliders and the counter reset installed into the RevaMP settings card
[Info   :Info Display] Info Display 0.1.1 loaded
[Info   :Info Display] world seed-123456789 (TLDsaveData_TEST.tlds): day 1, 0 deaths, 0 munkas, 0 rabbits
```

Without RevaMP the overlay still works and is configured from the cfg file; only the special
controls in the settings card need RevaMP.

## Multiplayer

The overlay is local: nothing is sent, no RevaMP multiplayer API is registered, and other players do
not need the mod. Each player's numbers are their own — the day cycle and the local player's deaths;
kills are counted from the `Break` calls this machine processed, which usually means the creatures
your own client saw die. A player who joins late is sent every kill made earlier in the session
(that is how the corpses show up there); with TLD RevaMP's multiplayer API 8 (`MpApi.BreakIsPast`)
the mod tells those from new kills and doesn't count them again. With an older RevaMP each join
still counts them.

## Performance and memory

The overlay is a screen-space canvas with one TextMeshPro label and eight dark copies of it (the
outline). It is not IMGUI, so nothing is laid out or allocated per frame.

- **Update** does one clock comparison. Four times a second it reads a few fields, rebuilds a short
  string, and only when a number actually changed does it touch the label — TMP then rebuilds its
  mesh. Standing still on the TEST save: no mesh rebuild at all.
- **Menus**: the canvas is disabled while the pause menu, save/load, settings, inventory, dev console
  or RevaMP's mod screens are open, so a paused game draws and updates nothing.
- **No per-frame allocation**: the string is only built when the panel is visible, into a reused
  `StringBuilder`, four times a second at most; the nine labels share one font atlas and material, so
  they batch.
- **Harmony**: three bare prefixes — a null/test and an integer bump — on `Death2` and `Break`, which
  run only when someone actually dies.
- **Files**: one small text file per world, written on a change, never per frame.

Measured on the TEST save, 1920×1080, windowed, idle (two 10-second windows in the same scene):

| | Average frame | gen0 collections | Managed memory delta |
| --- | --- | --- | --- |
| Overlay off | 8.85 ms (113.0 fps) | 0 | +4.3 MB (the game's own) |
| Overlay on | 8.83 ms (113.3 fps) | 0 | +3.3 MB |

The overlay is inside the noise, and no garbage collection happened in either window.

After loading the same save twice, the scene still holds exactly one overlay canvas and one HUD
component — nothing is leaked per scene load.

## Limits

- The game has no day counter, so `Day N` is this mod's own count of dawns, starting when the mod
  first saw the world (see above).
- `Distance` follows the save's odometer, which is what you drive in that save; a brand-new game
  starts at 0.0 km.
- A custom position is exact: the overlay's centre sits at the chosen fraction of the screen, so
  `Margin` (which insets a preset from the edge) does not apply to it. If the block would hang off
  an edge it is nudged back until all four corners are on screen.
- Munkas and rabbits are recognised by their AI components, not by name, so a custom creature built
  on `newAiScript` or on an animal `aiscript` with a `nyulscript` would be counted in the same row.
- Counters are per world, not per character; two saves with the same seed share one file.
- English only, on purpose.

## Build

```
powershell -ExecutionPolicy Bypass -File build.ps1 -Deploy
```

Uses the .NET Framework `csc.exe` (C# 5), references the game's `Managed` assemblies, BepInEx and
Harmony. `-Deploy` stops a running The Long Drive first (it keeps the installed DLL locked). Sources:
`Plugin.cs` (settings, counters, Harmony), `Hud.cs` (the canvas overlay), `State.cs` (the per-world
file), `SettingsUi.cs` (the RevaMP card controls). `test\TestHarness.cs` is the in-game harness that
produced the screenshots and the measurements above (not shipped).

## Tested

TEST save, 2026-12-10: loaded from the main menu, pause menu opened and closed, all six positions,
colour and size changed live, Munkas and rabbit killed through the real `Break` path, a day rolled
over at dawn, `Reset counters` pressed, the same save reloaded twice, and the game restarted to read
the counts back. The TEST save files were hash-compared before and after; the mod never wrote them.

0.1.1, 2026-12-12: the release zip's entry names are checked against RevaMP's own `SafeEntry` rules
(no backslash, no drive letter, no leading slash) by the packager before it reports success. With
the save's seed forced to 0 and only `DataFromMenuScript.seed` set — the state a new world and a
joined game start in — the mod created `seed-424242.txt` and wrote its counters to it, then went
back to the save's seed when it was restored.

## Uninstall

Delete `BepInEx\plugins\InfoDisplay` and, if you want the counters gone too,
`BepInEx\config\keijqk.infodisplay.cfg` and `BepInEx\config\InfoDisplay`.
