using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Examine;

namespace Content.Arcane.Server.Fishing;

/// <summary>Immutable authoritative Float session gear and its actual mounted part entities.</summary>
internal readonly record struct FishingFloatRigSnapshot(
    EntityUid Body, EntityUid Reel, EntityUid Line, EntityUid Terminal, EntityUid Float, FishingRigBalance Balance);

internal enum FishingFloatRigSupport
{
    PartsMissingOrIncompatible,
    UnsupportedAttachment,
    UnknownRatings,
    UnknownSpoolCapacity,
    Supported,
}

public sealed partial class FishingRigSystem
{
    /// <summary>
    /// Captures the supported pilot Float configuration. This checks native slot occupants
    /// and their current components, not a held candidate or client-supplied profile.
    /// </summary>
    internal bool TryCaptureFloatRig(EntityUid rig, out FishingFloatRigSnapshot snapshot)
        => GetFloatRigSupport(rig, out snapshot, out _) == FishingFloatRigSupport.Supported;

    private FishingFloatRigSupport GetFloatRigSupport(EntityUid rig, out FishingFloatRigSnapshot snapshot,
        out FishingRigBalance? measured)
    {
        snapshot = default;
        measured = null;
        if (GetInstalledPart(rig, FishingRigSlot.Body) is not { } blank ||
            TerminatingOrDeleted(blank) ||
            !TryComp<FishingRodBodyComponent>(blank, out var body) ||
            body.Grade < 1 || !body.Techniques.Contains(FishingTechnique.Float) ||
            !TryGetFloatPart(rig, FishingRigSlot.Reel, body.Grade, out var reel) ||
            !TryGetFloatPart(rig, FishingRigSlot.Line, body.Grade, out var line, blank, reel) ||
            !TryGetFloatPart(rig, FishingRigSlot.Terminal, body.Grade, out var terminal) ||
            !TryGetFloatPart(rig, FishingRigSlot.Float, body.Grade, out var floatPart))
        {
            return FishingFloatRigSupport.PartsMissingOrIncompatible;
        }

        // This vertical slice uses B2's implicit bait and standard lure. Do not ignore a
        // mounted unimplemented accessory or pretend an unspecified hook modifies a catch.
        if (GetInstalledPart(rig, FishingRigSlot.Accessory) is not null ||
            !(HasPrototype(terminal, "ArcaneFishingTackleHookBarbed") ||
              EntityManager.System<PrivateEmeraldE3LeaseSystem>().IsE3OriginalHook(rig, terminal)) ||
            MetaData(floatPart).EntityPrototype?.ID is not
                ("ArcaneFishingTackleFloatPencil" or "ArcaneFishingTackleFloatPear"))
        {
            return FishingFloatRigSupport.UnsupportedAttachment;
        }

        var reelModel = Comp<FishingTackleComponent>(reel).WikiReelModel ??
            FishingGearWikiRatings.ResolveReelModel(MetaData(reel).EntityPrototype?.ID);
        if (FishingGearWikiRatings.ResolveWithReelModel(
                MetaData(blank).EntityPrototype?.ID, reelModel, MetaData(line).EntityPrototype?.ID) is not { } balance)
        {
            return FishingFloatRigSupport.UnknownRatings;
        }

        measured = balance;
        if (balance.FloatLineTiles is null)
            return FishingFloatRigSupport.UnknownSpoolCapacity;

        snapshot = new FishingFloatRigSnapshot(blank, reel, line, terminal, floatPart, balance);
        return FishingFloatRigSupport.Supported;
    }

    private void InitializeFloatExamine()
        => SubscribeLocalEvent<FishingRigComponent, ExaminedEvent>(OnFloatRigExamined);

    private void OnFloatRigExamined(Entity<FishingRigComponent> rig, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !TryComp<FishingRodComponent>(rig.Owner, out var rod) || !rod.ExternalCycle)
            return;

        var support = GetFloatRigSupport(rig.Owner, out _, out var measured);
        args.PushMarkup(Loc.GetString(support switch
        {
            FishingFloatRigSupport.Supported => "fishing-rig-examine-float-supported",
            FishingFloatRigSupport.UnsupportedAttachment => "fishing-rig-examine-float-attachment",
            FishingFloatRigSupport.UnknownRatings => "fishing-rig-examine-float-ratings",
            FishingFloatRigSupport.UnknownSpoolCapacity => "fishing-rig-examine-float-capacity",
            _ => "fishing-rig-examine-float-parts",
        }));

        if (measured is not { } balance)
            return;

        args.PushMarkup(Loc.GetString("fishing-rig-examine-float-range",
            ("min", balance.Rod.LineMinKgf), ("max", balance.Rod.LineMaxKgf),
            ("line", balance.Line.BreakKgf), ("limit", balance.FailureLimitKgf)));
        if (balance.LineOutsideRecommendation)
            args.PushMarkup(Loc.GetString("fishing-rig-examine-float-range-advice"));
    }

    /// <summary>Invalidates an in-flight cast if even an identical replacement alters the real mounted identities.</summary>
    internal bool MatchesFloatRig(EntityUid rig, FishingFloatRigSnapshot expected)
        => TryCaptureFloatRig(rig, out var current) && current == expected;

    private bool TryGetFloatPart(EntityUid rig, FishingRigSlot slot, int grade, out EntityUid uid,
        EntityUid? body = null, EntityUid? reel = null)
    {
        uid = default;
        if (GetInstalledPart(rig, slot) is not { } candidate || TerminatingOrDeleted(candidate) ||
            !TryComp<FishingTackleComponent>(candidate, out var tackle) || tackle.Slot != slot ||
            tackle.MinimumBodyGrade < 1 || tackle.MinimumBodyGrade > grade ||
            !SupportsPartTechnique(candidate, tackle, FishingTechnique.Float, body, reel))
        {
            return false;
        }

        uid = candidate;
        return true;
    }

    private bool HasPrototype(EntityUid uid, string prototype) => MetaData(uid).EntityPrototype?.ID == prototype;
}
