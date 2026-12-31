using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.Emag.Components;

namespace Content.Arcane.Server.Bitrunning.Systems;

public sealed partial class QuantumServerSystem
{
    /// <summary>
    /// The current non-mutating prerequisites for the console display only.
    /// TryColdBoot remains the authority, including its later real environment, map and stock validation.
    /// No name, hidden threshold, cost, map, receipt or grant is emitted by this projection.
    /// </summary>
    internal QuantumDeployAvailability GetDeployAvailability(EntityUid serverUid, string domainId)
    {
        if (!TryComp<QuantumServerComponent>(serverUid, out var server))
            return QuantumDeployAvailability.Unavailable;
        if (!_power.IsPowered(serverUid))
            return QuantumDeployAvailability.NoServerPower;
        if (server.State != BitrunningServerState.Ready || server.CurrentDomain != null)
            return QuantumDeployAvailability.ServerBusy;
        if (!_domains.TryGetDomain(domainId, out var domain))
            return QuantumDeployAvailability.Unavailable;
        if (!CanAccessDomain(server, domain))
            return QuantumDeployAvailability.ScannerRequired;
        if (domain.Difficulty == BitrunningDifficulty.Extreme && !HasComp<EmaggedComponent>(serverUid))
            return QuantumDeployAvailability.Restricted;
        if (server.Points < domain.Cost)
            return QuantumDeployAvailability.InsufficientPoints;
        return QuantumDeployAvailability.Available;
    }
}
