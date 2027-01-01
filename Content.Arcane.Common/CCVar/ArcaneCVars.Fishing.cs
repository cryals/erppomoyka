using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCVars
{
    /// <summary>
    /// Allows ordinary wheel input to be claimed while fishing on the primary gameplay viewport.
    /// </summary>
    public static readonly CVarDef<bool> FishingMouseWheel =
        CVarDef.Create("fishing.mouse_wheel", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Real minutes per simulated UTC day, captured once at round start for every waterway.</summary>
    public static readonly CVarDef<int> FishingWorldClockCycleMinutes =
        CVarDef.Create("fishing.world_clock_cycle_minutes", 36, CVar.SERVERONLY);
}
