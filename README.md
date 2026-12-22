# SE2ToolAreas

Space Engineers 2 prototype plugin: while you place blocks, every drill, grinder and welder shows
its working area as a coloured outline, so you can see the gaps and overlaps before you add another.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

## Try it

1. Unzip anywhere.
2. Double-click `launch.cmd`. It finds Space Engineers 2 through Steam and starts it with the plugin.
   If it can't find Steam, run `.\find-game.ps1 -SteamDir "<folder containing steam.exe>"` once in PowerShell.
3. Load a world with a ship or station that has a drill, grinder or welder, and pick any block to
   place (toolbar). The tool areas appear around those blocks.

Prefer starting from Steam? Add this to the game's Launch Options instead:
`-plugins:"C:\full\path\to\SE2ToolAreas.dll"`

## What it does

- With a block in hand, every drill (orange), grinder (red) and welder (cyan) within 250 m shows
  its working sphere: the outline as seen from you, plus three rings aligned with the block. A
  faint copy shows through walls. Drills also show their wider secondary brush, fainter.
- When the block in hand is itself a drill, grinder or welder, its sphere is drawn around the
  ghost too, brighter and thicker, with a bar to the nearest sphere of the same kind: **yellow**
  across an uncovered gap, **green** across an overlap.
- Sizes come from the game's own tool definitions, so they match what the tools really do.

## Keys

- `Numpad5` - cycle outlines: Auto (only with a block in hand) -> Always -> Off - id `mode`

To rebind, create `keys.json` next to `SE2ToolAreas.dll`, e.g. `{"mode": "Keyboard::F6"}`.

## Known limits

- The ghost's sphere comes from `learned-areas.json` next to the DLL. It ships with the stock
  drills, grinders and welders (both sizes); a new or modded tool type is learned the first time
  one is placed, and the ghost shows it from then on.
- Off mode stops all of the plugin's work (no scan, no drawing), so it also learns nothing new
  until you switch back to Auto or Always.
- The hand-held welder, grinder and drill don't trigger the outlines; only block placement does.
- Spheres refresh about 10 times a second, so outlines trail slightly on a fast-moving ship.

- Prototype: single player only unless stated otherwise.
- Built against Space Engineers 2 4.1.1.97 (Steam). A game update can break it.

## Logs

- Plugin: `%APPDATA%\SpaceEngineers2\ToolAreas\`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\` (search for "Plugin NOT loaded" if nothing happens)

## Third-party

Uses [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence - see
`0Harmony-LICENSE.txt`.

## Build from source

`run-game.ps1` builds, deploys a copy to `bin\Deploy` and launches the game.
`package.ps1` makes the shareable zip in `dist\`.

`SE2Core\`, `tools\` and the build scripts come from Keen Software House's
[prototype-engineers skill](https://github.com/KeenSoftwareHouse/Se2PrototypeHubandSkill), MIT licence - see
`SE2Core-LICENSE.txt`.
