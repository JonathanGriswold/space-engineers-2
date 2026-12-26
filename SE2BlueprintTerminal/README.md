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
gone from that save. To get it back, quit without saving (the game offers to save when you leave: say
no), start the game with the plugin, and load the save again. If you already saved, start the game
with the plugin and pick an older version of the save in the game's Load menu.

## Try it

1. Unzip anywhere. Keep the `Content` folder next to `SE2BlueprintTerminal.dll`: it holds the terminals' models.
2. Double-click `launch.cmd`. It finds Space Engineers 2 through Steam and starts it with the plugin.
   If it can't find Steam, run `.\find-game.ps1 -SteamDir "<folder containing steam.exe>"` once in PowerShell.
3. Load a world with a cargo container and some production blocks (smelter, assembler...) joined by conveyors.
4. In the block picker, take **Blueprint Terminal** from Production > Components. Press R to switch between the
   full size terminal and the wall insert. Place it with the conveyor port on its back on the same conveyor network.
5. Open it with the use key (F) on the screen. The Blueprint Terminal tab comes up first.
6. Pick a blueprint, set the number of copies, and press **Queue missing**.
7. Press F on the **Storage Access** drawer to open the connected inventories. It is left of the screen on the
   full size terminal and below the screen on the wall insert.

Prefer starting from Steam? Add this to the game's Launch Options instead:
`-plugins:"C:\full\path\to\SE2BlueprintTerminal.dll"`

## What it does

- A new block with its own models, in two sizes: a full size terminal (2.5 m) and a wall insert (1.5 m). They do the
  same. The game's own blocks are not changed.
- The full size terminal costs 22 Steel Plates, 10 Motors and 4 Electronic Parts; the wall insert 6 Steel Plates,
  2 Motors and 4 Electronic Parts.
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
- While being built or when broken, the terminals look like the Trade Terminal and the Wall Insert Conveyor they are based on.
- If the `Content` folder is missing, the terminals still work but look like the Contract Terminal and the Wall Insert Conveyor.
  A fresh copy of the repository has no `Content` folder, see [The models are not in the repository](#the-models-are-not-in-the-repository).
- Counts block components only. Items inside a blueprint's containers are not included.
- Your own backpack is not counted as storage.
- Contract rewards can't be claimed at this terminal. Use a normal Contract Terminal.
- Terminals placed with the first version keep the Trade Terminal look and are named "Blueprint Terminal (old)". They still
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
`Art\build.ps1` makes the models in `Content\` from `Art\source\`. Needed once after downloading the source, and after changing
the art.

### The models are not in the repository

**What is left out:** the `Content` folder, which holds the finished models of both terminals (`Full.vrm`, `FullFractured.vrm`,
`FullDeformed.vrm`, `Insert.vrm`), their two icons, and the index the game finds them by (`contentcache.vrb`).

**Why:** the models are not all our own work. The two terminals are Keen Software House's Trade Terminal and Wall Insert Conveyor
meshes from the Space Engineers 2 Mod SDK, cut up and combined with new parts, and the half-built and broken stages are Keen's
meshes unchanged. This repository is public, and nobody has checked that Keen's terms allow publishing those meshes here. The
scripts that make the models are our own, so those are included. A zip made with `package.ps1` does contain the `Content` folder
if you have one, so the same question applies before you share it.

**Without them:** everything builds and works. The terminals just look like the game's Contract Terminal and Wall Insert Conveyor.

**To make them yourself:**

1. Install [Blender](https://www.blender.org/) 5 and "Space Engineers 2 - Mod SDK" (free on Steam).
2. Run `Art\build.ps1`. If it can't find one of them, pass `-Blender "<path to blender.exe>"` or `-Sdk "<Mod SDK folder>"`.
3. Run `run-game.ps1`, which copies the new `Content` folder next to the plugin.

`SE2Core\`, `tools\` and the build scripts come from Keen Software House's
[prototype-engineers skill](https://github.com/KeenSoftwareHouse/Se2PrototypeHubandSkill), MIT licence - see
`SE2Core-LICENSE.txt`.
