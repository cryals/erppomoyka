using System;
using System.Collections.Generic;
using System.Linq;

namespace Content.Arcane.Server.Fishing.Licenses;

public enum FishingLicenseTier : byte
{
    Basic = 1,
    Expanded,
}

public enum FishingLicenseTerm : byte
{
    One = 1,
    Three = 3,
    Seven = 7,
    Permanent = 255,
}

public enum FishingLicenseResult : byte
{
    Rejected,
    Conflict,
    Activated,
    AlreadyActivated,
    ActiveBalance,
    Exhausted,
    OverQuota,
    Busy,
    Reserved,
    AlreadyReserved,
    Cancelled,
    Committed,
    AlreadyCommitted,
}

public readonly record struct FishingLicenseVoucher(Guid Serial, Guid Account, string Waterway,
    FishingLicenseTier Tier, FishingLicenseTerm Term);

public readonly record struct FishingLicenseBalance(FishingLicenseTier Tier, int? RemainingRuns);

public readonly record struct FishingLicenseAttempt(Guid ExportId, Guid AttemptId);

/// <summary>
/// Inert, in-memory policy draft for a trusted, serialized server caller. This does not issue
/// vouchers, determine membership, move fish or provide a durable receipt.
/// </summary>
public sealed class FishingLicenseExportPolicy
{
    private const int BasicLimit = 8;
    private readonly HashSet<string> _waterways;
    private readonly Dictionary<Guid, FishingLicenseVoucher> _redeemed = new();
    private readonly Dictionary<AccountWaterway, FishingLicenseBalance> _balances = new();
    private readonly Dictionary<Guid, Run> _runs = new();
    private readonly Dictionary<Guid, CatchOrigin> _caught = new();
    private readonly HashSet<Guid> _claimed = new();
    private readonly Dictionary<Guid, Receipt> _receipts = new();
    private readonly Dictionary<AccountWaterway, Guid> _pending = new();

    public FishingLicenseExportPolicy(IEnumerable<string> canonicalWaterways)
    {
        _waterways = new HashSet<string>(canonicalWaterways.Where(id =>
            !string.IsNullOrWhiteSpace(id) && string.Equals(id, id.Trim(), StringComparison.Ordinal)),
            StringComparer.Ordinal);
    }

    public FishingLicenseBalance? GetBalance(Guid account, string waterway) =>
        _balances.TryGetValue(new AccountWaterway(account, waterway), out var balance) ? balance : null;

    public bool OpenRun(Guid runId, string waterway) =>
        runId != Guid.Empty && _waterways.Contains(waterway) && _runs.TryAdd(runId, new Run(waterway));

    public bool AdmitParticipant(Guid runId, Guid account) =>
        account != Guid.Empty && _runs.TryGetValue(runId, out var run) && run.Open && run.Members.Add(account);

    /// <summary>
    /// Records a server-observed original catch; duplicate events cannot overwrite its origin.
    /// </summary>
    public bool RecordCatch(Guid runId, Guid account, Guid catchId) =>
        catchId != Guid.Empty && _runs.TryGetValue(runId, out var run) && run.Open &&
        run.Members.Contains(account) && _caught.TryAdd(catchId, new CatchOrigin(runId, account));

    public void CloseRun(Guid runId)
    {
        if (!_runs.TryGetValue(runId, out var run) || !run.Open)
            return;

        run.Open = false;
        foreach (var exportId in run.Pending.ToArray())
            Release(_receipts[exportId], run);
    }

    /// <summary>
    /// Accepts only a voucher already verified by the caller. Refuses replacement of unused credit.
    /// </summary>
    public FishingLicenseResult Activate(Guid actor, FishingLicenseVoucher voucher)
    {
        if (actor == Guid.Empty || actor != voucher.Account || voucher.Serial == Guid.Empty ||
            !_waterways.Contains(voucher.Waterway) ||
            voucher.Tier is not (FishingLicenseTier.Basic or FishingLicenseTier.Expanded) ||
            voucher.Term is not (FishingLicenseTerm.One or FishingLicenseTerm.Three or FishingLicenseTerm.Seven or
                FishingLicenseTerm.Permanent))
        {
            return FishingLicenseResult.Rejected;
        }

        if (_redeemed.TryGetValue(voucher.Serial, out var used))
            return used == voucher ? FishingLicenseResult.AlreadyActivated : FishingLicenseResult.Conflict;

        var key = new AccountWaterway(actor, voucher.Waterway);
        if (_pending.ContainsKey(key))
            return FishingLicenseResult.Busy;

        if (_balances.TryGetValue(key, out var balance) && balance.RemainingRuns != 0)
            return FishingLicenseResult.ActiveBalance;

        _balances[key] = new FishingLicenseBalance(voucher.Tier,
            voucher.Term == FishingLicenseTerm.Permanent ? null : (int) voucher.Term);
        _redeemed.Add(voucher.Serial, voucher);
        return FishingLicenseResult.Activated;
    }

    public FishingLicenseResult Reserve(Guid actor, Guid runId, string waterway, Guid exportId,
        IReadOnlyCollection<Guid>? catchIds, out FishingLicenseAttempt attempt)
    {
        attempt = default;
        if (actor == Guid.Empty || exportId == Guid.Empty || !_waterways.Contains(waterway) ||
            !TryManifest(catchIds, out var manifest))
        {
            return FishingLicenseResult.Rejected;
        }

        var key = new AccountWaterway(actor, waterway);
        if (_receipts.TryGetValue(exportId, out var previous))
        {
            if (previous.Key != key || previous.RunId != runId || !previous.CatchIds.SequenceEqual(manifest))
                return FishingLicenseResult.Conflict;

            if (previous.Committed)
                return FishingLicenseResult.AlreadyCommitted;

            if (previous.Pending)
                return FishingLicenseResult.AlreadyReserved;
        }

        if (!_runs.TryGetValue(runId, out var run) || !run.Open || run.Waterway != waterway ||
            !run.Members.Contains(actor) ||
            manifest.Any(catchId => !_caught.TryGetValue(catchId, out var origin) ||
                origin.RunId != runId || origin.Account != actor || _claimed.Contains(catchId)))
        {
            return FishingLicenseResult.Rejected;
        }

        if (_pending.ContainsKey(key))
            return FishingLicenseResult.Busy;

        if (!_balances.TryGetValue(key, out var balance))
            return FishingLicenseResult.Rejected;

        var usedThisRun = run.Usage.TryGetValue(actor, out var usage);
        if (!usedThisRun && balance.RemainingRuns == 0)
            return FishingLicenseResult.Exhausted;

        var tier = usedThisRun ? usage.Tier : balance.Tier;
        if (tier == FishingLicenseTier.Basic && manifest.Length > BasicLimit - usage.Count)
            return FishingLicenseResult.OverQuota;

        attempt = new FishingLicenseAttempt(exportId, Guid.NewGuid());
        _receipts[exportId] = new Receipt(attempt, key, runId, tier, manifest);
        _pending.Add(key, exportId);
        run.Pending.Add(exportId);
        _claimed.UnionWith(manifest);
        return FishingLicenseResult.Reserved;
    }

    /// <summary>
    /// Caller must already have verified exact originals inside its destination escrow.
    /// IDs are cross-checked against the reservation; this is not physical delivery verification.
    /// </summary>
    public FishingLicenseResult ConfirmDelivery(FishingLicenseAttempt attempt, IReadOnlyCollection<Guid>? deliveredCatchIds)
    {
        if (!_receipts.TryGetValue(attempt.ExportId, out var receipt) || receipt.Attempt != attempt ||
            !TryManifest(deliveredCatchIds, out var manifest) || !receipt.CatchIds.SequenceEqual(manifest))
        {
            return FishingLicenseResult.Rejected;
        }

        if (receipt.Committed)
            return FishingLicenseResult.AlreadyCommitted;

        if (!receipt.Pending || !_runs.TryGetValue(receipt.RunId, out var run) || !run.Open ||
            !_pending.TryGetValue(receipt.Key, out var pendingExport) || pendingExport != attempt.ExportId ||
            !_balances.TryGetValue(receipt.Key, out var balance))
        {
            return FishingLicenseResult.Rejected;
        }

        var actor = receipt.Key.Account;
        if (!run.Usage.TryGetValue(actor, out var usage))
        {
            if (balance.Tier != receipt.Tier || balance.RemainingRuns == 0)
                return FishingLicenseResult.Rejected;

            if (balance.RemainingRuns is { } remaining)
                _balances[receipt.Key] = balance with { RemainingRuns = remaining - 1 };
        }

        run.Usage[actor] = new RunUsage(receipt.Tier, usage.Count + manifest.Length);
        receipt.Committed = true;
        // The global catch claims stay spent; no other export may reuse these identities.
        Release(receipt, run);
        return FishingLicenseResult.Committed;
    }

    public FishingLicenseResult Cancel(FishingLicenseAttempt attempt)
    {
        if (!_receipts.TryGetValue(attempt.ExportId, out var receipt) || receipt.Attempt != attempt ||
            !receipt.Pending || !_runs.TryGetValue(receipt.RunId, out var run))
        {
            return FishingLicenseResult.Rejected;
        }

        Release(receipt, run);
        return FishingLicenseResult.Cancelled;
    }

    private void Release(Receipt receipt, Run run)
    {
        receipt.Pending = false;
        _pending.Remove(receipt.Key);
        run.Pending.Remove(receipt.Attempt.ExportId);
        if (!receipt.Committed)
            _claimed.ExceptWith(receipt.CatchIds);
    }

    private static bool TryManifest(IReadOnlyCollection<Guid>? ids, out Guid[] sorted)
    {
        sorted = ids?.ToArray() ?? Array.Empty<Guid>();
        if (sorted.Length == 0)
            return false;

        Array.Sort(sorted);
        if (sorted[0] == Guid.Empty)
            return false;

        for (var i = 1; i < sorted.Length; i++)
        {
            if (sorted[i] == sorted[i - 1])
                return false;
        }

        return true;
    }

    private readonly record struct AccountWaterway(Guid Account, string Waterway);
    private readonly record struct CatchOrigin(Guid RunId, Guid Account);
    private readonly record struct RunUsage(FishingLicenseTier Tier, long Count);

    private sealed class Run(string waterway)
    {
        public readonly string Waterway = waterway;
        public bool Open = true;
        public readonly HashSet<Guid> Members = new();
        public readonly HashSet<Guid> Pending = new();
        public readonly Dictionary<Guid, RunUsage> Usage = new();
    }

    private sealed class Receipt(FishingLicenseAttempt attempt, AccountWaterway key, Guid runId,
        FishingLicenseTier tier, Guid[] catchIds)
    {
        public readonly FishingLicenseAttempt Attempt = attempt;
        public readonly AccountWaterway Key = key;
        public readonly Guid RunId = runId;
        public readonly FishingLicenseTier Tier = tier;
        public readonly Guid[] CatchIds = catchIds;
        public bool Pending = true;
        public bool Committed;
    }
}
