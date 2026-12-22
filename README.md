# SE2Shipyard (4.1 compatibility copy)

**This is only a version compatibility update. It is not a new plugin, and it is not my work.**
SE2Shipyard is Keen Software House's prototype for building ships in game from drag-and-drop modules.

## Why this copy exists

Keen's Prototype Hub lists SE2Shipyard 0.17.1 for Space Engineers 2 4.0 (4.0.0.3169) only, so it
refuses to start it on 4.1. The plugin itself still loads there. This copy starts it directly with
the game's `-plugins:` argument, which skips the Hub's version check.

- `SE2Shipyard.dll` is Keen's original 0.17.1 build. No plugin code was changed, and there is no source here.
- On 4.1.1.97, every game type and member it references still exists, and all 8 of its features turn on.
- Later game versions are untested. Once the Hub lists Shipyard for your game version, use the Hub instead.

## Run it

1. Back up any save you care about: Shipyard adds real ships to the world.
2. Close the game, then double-click `launch.cmd`. It finds Space Engineers 2 through Steam.
3. In a single player world, on foot, press **Ctrl+J** to open the shipyard.

All keys and settings are in `SE2Shipyard.cfg`. A plugin is unsigned code with full access to your PC;
only run it if you trust where it came from.

## Source and licence

- Original: `SE2Shipyard-64ec79d0.zip` from
  [KeenSoftwareHouse/PrototypeHubCatalogPublic](https://github.com/KeenSoftwareHouse/PrototypeHubCatalogPublic/releases),
  MIT licence - see `LICENSE.txt`.
- [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence - see `0Harmony-LICENSE.txt`.
