using Content.Arcane.Shared.Fishing.Logistics;
using Content.Shared.Lathe;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Test-only; records normal requests and may veto an ordinary assembly-open attempt.</summary>
[RegisterComponent]
public sealed partial class FishingAssemblyEntranceProbeComponent : Component
{
    public int Requests;
    public long LastToken;
    public bool DenyAssemblyOpen;
    public int Denials;
    public int Grants;
    public long LastGrantToken;
}

public sealed partial class FishingAssemblyEntranceProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<FishingAssemblyEntranceProbeComponent, FishingAssemblyRequestMessage>(OnRequest);
        SubscribeLocalEvent<FishingAssemblyEntranceProbeComponent, BoundUserInterfaceMessageAttempt>(OnAttempt);
        SubscribeLocalEvent<FishingAssemblyEntranceProbeComponent, FishingAssemblyGrantedMessage>(OnGrant);
    }

    private static void OnRequest(Entity<FishingAssemblyEntranceProbeComponent> probe, ref FishingAssemblyRequestMessage message)
    {
        if (!Equals(message.UiKey, LatheUiKey.Key))
            return;

        probe.Comp.Requests++;
        probe.Comp.LastToken = message.Token;
    }

    private static void OnGrant(Entity<FishingAssemblyEntranceProbeComponent> probe, ref FishingAssemblyGrantedMessage message)
    {
        if (!Equals(message.UiKey, LatheUiKey.Key))
            return;

        probe.Comp.Grants++;
        probe.Comp.LastGrantToken = message.Token;
    }

    private static void OnAttempt(Entity<FishingAssemblyEntranceProbeComponent> probe, ref BoundUserInterfaceMessageAttempt attempt)
    {
        if (!probe.Comp.DenyAssemblyOpen || !Equals(attempt.UiKey, FishingDepotUiKey.Workbench) ||
            attempt.Message is not OpenBoundInterfaceMessage)
            return;

        probe.Comp.Denials++;
        attempt.Cancel();
    }
}
