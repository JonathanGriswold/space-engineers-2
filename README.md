# SE2BlueprintTerminal

Space Engineers 2 prototype plugin. Adds a new block, the Blueprint Terminal: pick a saved blueprint,
see which components your connected storage is missing, and queue them on connected production blocks.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

**Always load worlds that contain the terminal with the plugin.** Without it the world still loads,
but the game reports missing items and leaves the terminal out. If you then save, the terminal is
gone from that save. To get it back, quit without saving, start the game with the plugin, and load
the save again. If you already saved, pick an older version of the save in the game's Load menu.

## Try it

1. Unzip anywhere.
2. Double-click `launch.cmd`. It finds Space Engineers 2 through Steam and starts it with the plugin.
   If it can't find Steam, run `.\find-game.ps1 -SteamDir "<folder containing steam.exe>"` once in PowerShell.
3. Load a world with a cargo container and some production blocks (smelter, assembler...) joined by conveyors.
4. In the block picker, take **Blueprint Terminal** from Production > Components and place it with its
   conveyor port on the same conveyor network.
5. Open it with the use key (F) on the screen. The Blueprint Terminal tab comes up first.
6. Pick a blueprint, set the number of copies, and press **Queue missing**.
7. Press F on the drawer below the screen to open the connected inventories.

Prefer starting from Steam? Add this to the game's Launch Options instead:
`-plugins:"C:\full\path\to\SE2BlueprintTerminal.dll"`

## What it does

- A new block that looks like the Contract Terminal. The Contract Terminal itself is not changed.
- Costs 22 Steel Plates, 10 Motors and 4 Electronic Parts.
- Lists your local blueprints, then your Workshop ones.
- For the picked blueprint and number of copies, shows each component: required, used for making
  other parts, in storage, already queued, and missing. Refreshes every second.
- **Queue missing** queues the missing components, including the simpler parts they are made from,
  split over the connected production blocks that can make them. Pressing it twice doesn't queue twice.
- Says when raw material will run out, and which components nothing connected can make.
- The **Blueprints** sub-tab next to Components is the game's own blueprint manager (the one in the G menu): search,
  sort, details, rename, publish, delete, place. **Manage blueprints...** opens it too.
- The drawer is an access point to the connected inventories. The terminal holds no items itself.
- Without a conveyor connection it counts the whole ship or station instead, and says so.

## Keys

None of its own.

## Known limits

- Single player only.
- Counts block components only. Items inside a blueprint's containers are not included.
- Your own backpack is not counted as storage.
- Contract rewards can't be claimed at this terminal. Use a normal Contract Terminal.
- Terminals placed with an earlier version keep the Trade Terminal look and are named "Blueprint Terminal (old)". They still
  work; replace them to get the drawer.
- Making a new blueprint, or retaking the picture of one, closes the terminal, as it does in the G menu, and the game then reopens the G menu.
- The drawer's "deposit" key does nothing: the game puts those items into the block itself, and this one holds none.
- Production queues are short (10 to 20 entries). What doesn't fit is listed; press the button again later.
- Production blocks also order ingredients from each other on their own, so a few extra parts may be made.
- Built against Space Engineers 2 4.1.1.97 (Steam). A game update can break it.

## Logs

- Plugin: `%APPDATA%\SpaceEngineers2\BlueprintTerminal\`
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
