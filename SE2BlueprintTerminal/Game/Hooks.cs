using SE2Core;

namespace SE2BlueprintTerminal.Game;

/// <summary>
/// The plugin's features and every game hook/member each one needs. SE2Core runs Declare() once
/// the engine is up, checks EVERYTHING exists before patching anything, then patches only the
/// features that are complete. A game update that removes something switches off just the feature
/// that needed it, with a log line naming what's gone, and scripts\compat-check.ps1 finds it
/// before anyone launches the new build.
/// </summary>
[FeatureDeclarations]
internal static class Hooks
{
    public static Feature Block = null!, Unlock = null!, NoContainer = null!, SaveRepair = null!, Network = null!, Tab = null!;

    public static void Declare()
    {
        Block = Feature.Define("Blueprint Terminal block", NewBlock.Declare);
        Unlock = Feature.Define("Blueprint Terminal buildable in survival", NewBlock.DeclareUnlock);
        NoContainer = Feature.Define("Blueprint Terminal not listed as a container", NewBlock.DeclareNoContainer);
        SaveRepair = Feature.Define("Worlds saved without the plugin load again", NewBlock.DeclareSaveRepair);
        Network = Feature.Define("Storage count and production queue", Production.Declare);
        Tab = Feature.Define("Blueprint Terminal tab", TerminalTab.Declare, Network);
    }

    /// <summary>Engine thread, 1 Hz (called by the plugin's pump).</summary>
    public static void Tick()
    {
        Block?.Run(NewBlock.ConfirmLoaded);
        Tab?.Run(TerminalTab.Tick);
    }
}
