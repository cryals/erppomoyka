using Content.Arcane.Shared.Fishing.Logistics;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem
{
    /// <summary>
    /// Trusted UI entry. Power is deliberately not checked here: an already finished
    /// output remains collectible to its owner; all editing commands check live power.
    /// </summary>
    internal ICommonSession? GetUiActor(EntityUid actor, EntityUid bench)
        => HasComp<FishingDepotBenchComponent>(bench) && CanReach(actor, bench) ? GetSession(actor) : null;

    internal bool CanOpenRecipeUi(EntityUid actor, EntityUid bench)
        => !_moving && CanOperate(actor, bench) && !_drafts.ContainsKey(actor);
}
