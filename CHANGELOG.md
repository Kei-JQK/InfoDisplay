# Changelog

## 0.1.0 — 2026-12-10

First release.

- Five-row overlay: day, driven distance, deaths, Munkas kills, rabbit kills; each row switchable.
- Six position **presets** (top left, top right, bottom left, bottom right, top centre, bottom
  centre) as buttons in RevaMP's settings card, plus a **16:9 preview box you drag with the mouse**
  to place the overlay anywhere (stored as two fractions; the preset buttons switch back to an exact
  edge position). The dragged plate is clamped to the preview and the overlay to the screen, so
  neither can be left partly off-screen.
- Font colour on three 0-255 RGB sliders with a live swatch and hex in the TEXT section header, and
  a size slider (8-96 px) and margin slider (0-160 px), all applied live.
- Black outline around the letters (eight offset copies, no shader dependency) so the text reads
  over a bright noon sky; switchable.
- Counts are kept per world (by save seed) in `BepInEx/config/InfoDisplay`, never in the save, and
  survive restarts; a **Reset counters** button starts the current world again.
- Kills are counted at `breakablescript.Break`, so corpses loaded from a save are not counted again.
- The overlay hides in every game menu, the inventory and RevaMP's mod screens, and stops drawing
  entirely while hidden.
