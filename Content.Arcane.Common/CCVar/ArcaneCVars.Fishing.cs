using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCVars
{
    /// <summary>
    /// Allows ordinary wheel input to be claimed while fishing on the primary gameplay viewport.
    /// </summary>
    public static readonly CVarDef<bool> FishingMouseWheel =
        CVarDef.Create("fishing.mouse_wheel", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
