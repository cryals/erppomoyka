using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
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
        => GetFloatPlanSupport(GetInstalledPart(rig, FishingRigSlot.Body), GetInstalledPart(rig, FishingRigSlot.Reel),
            GetInstalledPart(rig, FishingRigSlot.Line), GetInstalledPart(rig, FishingRigSlot.Terminal),
            GetInstalledPart(rig, FishingRigSlot.Float), GetInstalledPart(rig, FishingRigSlot.Accessory),
            rig, out snapshot, out measured);

    // One authoritative validator for both a mounted rig and a read-only station draft.
    // The station projection supplies no private E3 hook authority.
    private FishingFloatRigSupport GetFloatPlanSupport(EntityUid? bodyItem, EntityUid? reelItem, EntityUid? lineItem,
        EntityUid? terminalItem, EntityUid? floatItem, EntityUid? accessoryItem, EntityUid? actualRig,
        out FishingFloatRigSnapshot snapshot, out FishingRigBalance? measured)
    {
        snapshot = default;
        measured = null;
        if (bodyItem is not { } blank ||
            TerminatingOrDeleted(blank) ||
            !TryComp<FishingRodBodyComponent>(blank, out var body) ||
            body.Grade < 1 || !body.Techniques.Contains(FishingTechnique.Float) ||
            !TryGetFloatPart(reelItem, FishingRigSlot.Reel, body.Grade, out var reel) ||
            !TryGetFloatPart(lineItem, FishingRigSlot.Line, body.Grade, out var line, blank, reel) ||
            !TryGetFloatPart(terminalItem, FishingRigSlot.Terminal, body.Grade, out var terminal) ||
            !TryGetFloatPart(floatItem, FishingRigSlot.Float, body.Grade, out var floatPart))
        {
            return FishingFloatRigSupport.PartsMissingOrIncompatible;
        }

        // This vertical slice uses B2's implicit bait and standard lure. Do not ignore a
        // mounted unimplemented accessory or pretend an unspecified hook modifies a catch.
        if (accessoryItem is not null ||
            !(HasPrototype(terminal, "ArcaneFishingTackleHookBarbed") ||
              actualRig is { } e3Rig && EntityManager.System<PrivateEmeraldE3LeaseSystem>().IsE3OriginalHook(e3Rig, terminal)) ||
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


    /// <summary>Read actual server part metadata without mounting, reserving, or consuming anything.</summary>
    internal FishingDepotRigStats MeasureDepotRig(EntityUid?[] plan, bool complete)
    {
        var blankItem = plan[(int) FishingRigSlot.Body];
        var reelItem = plan[(int) FishingRigSlot.Reel];
        var lineItem = plan[(int) FishingRigSlot.Line];
        var support = GetFloatPlanSupport(blankItem, reelItem, lineItem, plan[(int) FishingRigSlot.Terminal],
            plan[(int) FishingRigSlot.Float], plan[(int) FishingRigSlot.Accessory], null, out _, out var measured);

        var blankId = blankItem is { } blank && !TerminatingOrDeleted(blank) && HasComp<FishingRodBodyComponent>(blank)
            ? MetaData(blank).EntityPrototype?.ID : null;
        var lineId = lineItem is { } line && !TerminatingOrDeleted(line) &&
            TryComp<FishingTackleComponent>(line, out var linePart) && linePart.Slot == FishingRigSlot.Line
            ? MetaData(line).EntityPrototype?.ID : null;
        FishingWikiReelModel? model = null;
        if (reelItem is { } reel && !TerminatingOrDeleted(reel) &&
            TryComp<FishingTackleComponent>(reel, out var reelPart) && reelPart.Slot == FishingRigSlot.Reel)
            model = reelPart.WikiReelModel ?? FishingGearWikiRatings.ResolveReelModel(MetaData(reel).EntityPrototype?.ID);

        // Independent, known component ratings remain useful on an incomplete plan, but no
        // live Float metrics are advertised unless the exact same mounted-rig validator passes.
        var rodRating = FishingGearWikiRatings.Rod(blankId);
        var lineRating = FishingGearWikiRatings.Line(lineId);
        var reelRating = model is { } reelModel ? FishingGearWikiRatings.Reel(reelModel) : null;
        (double Kgf, FishingRodFailure Part)? limit = rodRating is { } rod && lineRating is { } filament
            ? FishingRigBalance.BreakThreshold(rod, filament) : null;
        var balance = measured ?? FishingGearWikiRatings.ResolveWithReelModel(blankId, model, lineId);
        var supported = support == FishingFloatRigSupport.Supported;
        var steps = FloatCycleSystem.GearPreviewDragSteps;
        int? safeClick = supported && balance is { } actual ? actual.HighestSafeDragClick(steps) : null;
        var status = support switch
        {
            FishingFloatRigSupport.Supported => FishingDepotFloatSupport.Supported,
            FishingFloatRigSupport.UnknownRatings => FishingDepotFloatSupport.UnknownRatings,
            FishingFloatRigSupport.UnknownSpoolCapacity => FishingDepotFloatSupport.UnknownSpoolCapacity,
            FishingFloatRigSupport.UnsupportedAttachment => FishingDepotFloatSupport.UnsupportedAttachment,
            _ => complete ? FishingDepotFloatSupport.OtherTechnique : FishingDepotFloatSupport.IncompleteOrIncompatible,
        };
        var limitPart = limit?.Part switch
        {
            FishingRodFailure.Rod => FishingDepotLimitPart.Blank,
            FishingRodFailure.Line => FishingDepotLimitPart.Line,
            FishingRodFailure.RodAndLine => FishingDepotLimitPart.Both,
            _ => FishingDepotLimitPart.Unknown,
        };
        return new FishingDepotRigStats(status, complete, limit?.Kgf, limitPart,
            balance?.LoadedLineM, model == FishingWikiReelModel.CallistoXsr1400 ||
                lineId is "ArcaneFishingTackleLineMono018" or "ArcaneFishingTackleLineBraid",
            reelRating?.MaxDragKgf, reelRating?.PickupCm,
            supported ? balance?.FloatCastTiles(0) : null,
            supported ? balance?.RetrieveTilesPerSecond : null,
            safeClick, steps, safeClick is { } click ? balance?.DragKgf(click, steps) : null);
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

    private bool TryGetFloatPart(EntityUid? part, FishingRigSlot slot, int grade, out EntityUid uid,
        EntityUid? body = null, EntityUid? reel = null)
    {
        uid = default;
        if (part is not { } candidate || TerminatingOrDeleted(candidate) ||
            !TryComp<FishingTackleComponent>(candidate, out var tackle) || tackle.Slot != slot ||
            grade < 1 || tackle.MinimumBodyGrade < 1 ||
            !SupportsPartTechnique(candidate, tackle, FishingTechnique.Float, body, reel))
        {
            return false;
        }

        uid = candidate;
        return true;
    }

    private bool HasPrototype(EntityUid uid, string prototype) => MetaData(uid).EntityPrototype?.ID == prototype;
}
