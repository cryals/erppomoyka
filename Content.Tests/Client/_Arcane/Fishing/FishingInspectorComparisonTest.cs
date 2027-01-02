using System.Linq;
using Content.Arcane.Client.Fishing.Workbench;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.Tests.Client._Arcane.Fishing;

[TestFixture]
public sealed class FishingInspectorComparisonTest
{
    private const string Wood = "ArcaneFishingBodyWood", Tele = "ArcaneFishingBodyFloatTele",
        Reel = "ArcaneFishingTackleReelOpenSpin", Mono = "ArcaneFishingTackleLineMono",
        Pear = "ArcaneFishingTackleFloatPear", Pencil = "ArcaneFishingTackleFloatPencil",
        Rear = "ArcaneFishingTackleReelRearSpin", Fine = "ArcaneFishingTackleReelFineSpin",
        Thicker = "ArcaneFishingTackleLineMono018", Braid = "ArcaneFishingTackleLineBraid";

    [Test]
    public void FittingLongerBlankChangesCastNotLineLimitAndDoesNotMutateDraft()
    {
        var stock = Stock();
        var before = FishingDepotInspectorModel.MeasurePlan(stock, false);
        var candidate = Option(FishingRigSlot.Body, Tele, Wire(Tele, Reel, Mono, FishingDepotFloatSupport.Supported));
        var preview = Preview(stock, candidate);
        Assert.That((before.LimitKgf, before.LimitPart), Is.EqualTo(((double?)0.9d, FishingDepotLimitPart.Line)));
        Assert.That((preview.LimitKgf, preview.LimitPart), Is.EqualTo((before.LimitKgf, before.LimitPart)));
        Assert.That(before.BaseCastTiles, Is.EqualTo(7d));
        Assert.That(before.LoadedLineM, Is.EqualTo(65));
        Assert.That(preview.LoadedLineM, Is.EqualTo(65));
        Assert.That(preview.BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(stock, true).BaseCastTiles, Is.EqualTo(7d));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(stock, true, candidate), Is.EqualTo(default(FishingDepotRigStats)),
            "A caller cannot make a row outside the authoritative snapshot into a preview.");
    }

    [Test]
    public void PartRatingsDoNotPromiseACastOrAReelDependentBreakingStrength()
    {
        var stock = Stock();
        var tele = Draft(stock, Wire(Tele, Reel, Mono, FishingDepotFloatSupport.Supported), (FishingRigSlot.Body, Tele));
        // Real Float-compatible rear reel has an unknown 0.12 mm capacity.
        var rear = Option(FishingRigSlot.Reel, Rear, Wire(Tele, Rear, Mono, FishingDepotFloatSupport.UnknownSpoolCapacity));
        var p = Preview(tele, rear);
        Assert.That((p.LimitKgf, p.LimitPart), Is.EqualTo(((double?)0.9d, FishingDepotLimitPart.Line)));
        Assert.That(p.BaseCastTiles, Is.Null);
        // Model unavailable on a real structurally compatible reel, not a fictional cast.
        var unrated = Option(FishingRigSlot.Reel, Fine, Wire(Tele, Fine, Mono, FishingDepotFloatSupport.UnknownRatings,
            modelOverride: (FishingWikiReelModel)byte.MaxValue));
        p = Preview(tele, unrated);
        Assert.That((p.LimitKgf, p.LimitPart), Is.EqualTo(((double?)0.9d, FishingDepotLimitPart.Line)));
        Assert.That(p.MaxDragKgf, Is.Null);
        Assert.That(p.BaseCastTiles, Is.Null);

        const string heat = "ArcaneFishingTackleLineHeat";
        var missing = Preview(tele, Option(FishingRigSlot.Line, heat,
            Wire(Tele, Reel, heat, FishingDepotFloatSupport.UnknownRatings)));
        Assert.That(missing.LimitKgf, Is.Null);
        Assert.That(missing.BaseCastTiles, Is.Null);
        var lowCast = Option(FishingRigSlot.Reel, "ArcaneFishingTackleReelLowCast", null,
            FishingDepotResult.Incompatible);
        var blockedStock = stock with { Inventory = [lowCast] };
        Assert.That(FishingDepotInspectorModel.MeasurePlan(blockedStock, true, lowCast), Is.EqualTo(default(FishingDepotRigStats)));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(blockedStock, true).BaseCastTiles, Is.EqualTo(7d));
        var missingFloat = stock with
        {
            Slots = stock.Slots.Where(x => x.Slot != FishingRigSlot.Float).ToArray(),
            DraftStats = Wire(Wood, Reel, Mono, FishingDepotFloatSupport.IncompleteOrIncompatible, complete: false),
        };
        Assert.That(FishingDepotInspectorModel.MeasurePlan(missingFloat, true).BaseCastTiles, Is.Null);
        var occupied = Draft(stock, Wire(Wood, Reel, Mono, FishingDepotFloatSupport.UnsupportedAttachment),
            (FishingRigSlot.Accessory, "ArcaneFishingTackleSinkerSplitShot"));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(occupied, true).BaseCastTiles, Is.Null);
        Assert.That(FishingDepotInspectorModel.MeasurePlan(occupied, true).LoadedLineM, Is.EqualTo(65),
            "Known reference line capacity is not proof of a working cast with the unsupported accessory.");
    }

    [Test]
    public void RearDragPairShowsOnlyVerifiedCapacityAndDoesNotMutateDraft()
    {
        var stock = Stock();
        var original = FishingDepotInspectorModel.MeasurePlan(stock, false);
        var tele = Draft(stock, Wire(Tele, Reel, Mono, FishingDepotFloatSupport.Supported), (FishingRigSlot.Body, Tele));
        var unknown = Wire(Tele, Rear, Mono, FishingDepotFloatSupport.UnknownSpoolCapacity);
        var mixed = Preview(tele, Option(FishingRigSlot.Reel, Rear, unknown));
        Assert.That(mixed.RatedPairInvolved, Is.True);
        Assert.That(mixed.LoadedLineM, Is.Null);
        Assert.That(mixed.BaseCastTiles, Is.Null);
        Assert.That((mixed.LimitKgf, mixed.LimitPart), Is.EqualTo((original.LimitKgf, original.LimitPart)));

        var drafted = Draft(stock, unknown, (FishingRigSlot.Body, Tele), (FishingRigSlot.Reel, Rear));
        var candidate = Option(FishingRigSlot.Line, Thicker, Wire(Tele, Rear, Thicker, FishingDepotFloatSupport.Supported));
        var paired = Preview(drafted, candidate);
        Assert.That(paired.RatedPairInvolved, Is.True);
        Assert.That(paired.LoadedLineM, Is.EqualTo(75));
        Assert.That((paired.LimitKgf, paired.LimitPart), Is.EqualTo(((double?)1.40d, FishingDepotLimitPart.Line)));
        Assert.That(paired.BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(drafted, true).LoadedLineM, Is.Null);
        Assert.That(FishingDepotInspectorModel.MeasurePlan(drafted, false), Is.EqualTo(original));
        Assert.That(FishingDepotInspectorModel.Rating(Rear, FishingDepotSortField.ReelPickup), Is.EqualTo(70));
        Assert.That(FishingDepotInspectorModel.Rating(Thicker, FishingDepotSortField.LineBreak), Is.EqualTo(1.40));
    }

    [Test]
    public void BraidFloatPreviewIsExactTeleFineSpinAndDoesNotMutateDraft()
    {
        var stock = Stock();
        var original = FishingDepotInspectorModel.MeasurePlan(stock, false);
        var drafted = Draft(stock, Wire(Tele, Fine, Mono, FishingDepotFloatSupport.Supported),
            (FishingRigSlot.Body, Tele), (FishingRigSlot.Reel, Fine));
        var candidate = Option(FishingRigSlot.Line, Braid, Wire(Tele, Fine, Braid, FishingDepotFloatSupport.Supported));
        var pair = Preview(drafted, candidate);
        Assert.That(pair.RatedPairInvolved, Is.True);
        Assert.That(pair.LoadedLineM, Is.EqualTo(100));
        Assert.That((pair.LimitKgf, pair.LimitPart), Is.EqualTo(((double?)1.80d, FishingDepotLimitPart.Line)));
        Assert.That(pair.BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(drafted, false), Is.EqualTo(original));
        var current = FishingDepotInspectorModel.MeasurePlan(drafted, true);
        Assert.That((current.LimitKgf, current.LimitPart), Is.EqualTo((original.LimitKgf, original.LimitPart)));
        Assert.That(current.LoadedLineM, Is.EqualTo(100));

        var wrong = Draft(stock, Wire(Tele, Reel, Mono, FishingDepotFloatSupport.Supported), (FishingRigSlot.Body, Tele));
        var blocked = candidate with { StageResult = FishingDepotResult.Incompatible, CandidateStats = null };
        wrong = wrong with { Inventory = [blocked] };
        // A stale caller copy cannot grant Float permission from another reel: the current
        // server row, not its client-supplied prototype or stats, controls the preview.
        Assert.That(FishingDepotInspectorModel.MeasurePlan(wrong, true, candidate), Is.EqualTo(default(FishingDepotRigStats)));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(wrong, true, blocked), Is.EqualTo(default(FishingDepotRigStats)));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(wrong, true),
            Is.EqualTo(wrong.DraftStats!.Value));
    }

    [Test]
    public void ActualPaidTeleFineMonoPencilHasVerifiedCapacityAndNeutralCast()
    {
        var starter = Stock();
        var draft = Draft(starter, Wire(Tele, Reel, Mono, FishingDepotFloatSupport.Supported),
            (FishingRigSlot.Body, Tele), (FishingRigSlot.Float, Pencil));
        var option = Option(FishingRigSlot.Reel, Fine, Wire(Tele, Fine, Mono, FishingDepotFloatSupport.Supported));
        var proposed = Preview(draft, option);
        Assert.That((proposed.LimitKgf, proposed.LimitPart), Is.EqualTo(((double?)0.9d, FishingDepotLimitPart.Line)));
        Assert.That(proposed.LoadedLineM, Is.EqualTo(100));
        Assert.That(proposed.BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(draft, false),
            Is.EqualTo(FishingDepotInspectorModel.MeasurePlan(starter, false)));

        // These are also actual supported Float layouts, not a hard-coded UI whitelist.
        var woodPencil = Draft(starter, Wire(Wood, Reel, Mono, FishingDepotFloatSupport.Supported),
            (FishingRigSlot.Float, Pencil));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(woodPencil, true).BaseCastTiles, Is.EqualTo(7d));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(draft, true).BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        var telePear = Draft(starter, Wire(Tele, Reel, Mono, FishingDepotFloatSupport.Supported), (FishingRigSlot.Body, Tele));
        Assert.That(Preview(telePear, option).BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));

        // The grade-two fine reel on a grade-one Wood blank is now a real, measured
        // Float configuration. An earlier Tele preview of the same UID must read
        // the refreshed Wood row (100 m spool, but only 7 tiles of base cast).
        var crossGrade = option with { CandidateStats = Wire(Wood, Fine, Mono, FishingDepotFloatSupport.Supported) };
        var woodFine = woodPencil with { Inventory = [crossGrade] };
        var woodStats = FishingDepotInspectorModel.MeasurePlan(woodFine, true, option);
        Assert.That(woodStats.LoadedLineM, Is.EqualTo(100));
        Assert.That(woodStats.BaseCastTiles, Is.EqualTo(7d));
        Assert.That(woodStats.RetrieveTilesPerSecond, Is.EqualTo(2.04).Within(1e-8));
        Assert.That((woodStats.LimitKgf, woodStats.LimitPart), Is.EqualTo(((double?)0.9d, FishingDepotLimitPart.Line)));

        // A genuine Bottom/Spin reel is still blocked on a Float rig; the stale
        // caller row, wrong slot or different UID cannot preview it.
        var blocked = Option(FishingRigSlot.Reel, "ArcaneFishingTackleReelLowCast", null, FishingDepotResult.Incompatible);
        var wrongBody = woodPencil with { Inventory = [blocked] };
        Assert.That(FishingDepotInspectorModel.MeasurePlan(wrongBody, true, option), Is.EqualTo(default(FishingDepotRigStats)));
        var current = draft with { Inventory = [option] };
        Assert.That(FishingDepotInspectorModel.MeasurePlan(current, true, option with { Item = new NetEntity(98) }),
            Is.EqualTo(default(FishingDepotRigStats)));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(current, true, option with { FitSlot = FishingRigSlot.Line }),
            Is.EqualTo(default(FishingDepotRigStats)));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(current, true, option with
        {
            CandidateStats = Wire(Tele, Reel, Mono, FishingDepotFloatSupport.Supported),
        }), Is.EqualTo(proposed), "Only the server snapshot row supplies the actual aggregate.");
    }

    private static FishingDepotEntry Option(FishingRigSlot slot, string model, FishingDepotRigStats? stats,
        FishingDepotResult result = FishingDepotResult.Success)
        => new(new NetEntity(99), model, model, FishingDepotKind.Part, 1, slot,
            FishingDepotAvailability.Free, result, stats);

    private static FishingDepotRigStats Preview(FishingDepotSnapshot stock, FishingDepotEntry candidate)
        => FishingDepotInspectorModel.MeasurePlan(stock with { Inventory = [candidate] }, true, candidate);

    private static FishingDepotSnapshot Draft(FishingDepotSnapshot stock, FishingDepotRigStats stats,
        params (FishingRigSlot Slot, string Prototype)[] changes)
    {
        var slots = stock.Slots.ToArray();
        foreach (var (slot, prototype) in changes)
        {
            var index = System.Array.FindIndex(slots, x => x.Slot == slot);
            slots[index] = slots[index] with { Proposed = new(new NetEntity(101 + (int)slot), prototype, prototype) };
        }
        return stock with { Slots = slots, DraftStats = stats, Inventory = [], Revision = stock.Revision + 1 };
    }

    // Only builds test wire DTOs from the shared measured ratings; real fitting and support
    // are tested on actual server parts in FishingDepotTest, not guessed by the UI model.
    private static FishingDepotRigStats Wire(string blank, string reel, string line,
        FishingDepotFloatSupport support, bool complete = true, FishingWikiReelModel? modelOverride = null)
    {
        var rod = FishingGearWikiRatings.Rod(blank);
        var filament = FishingGearWikiRatings.Line(line);
        var model = modelOverride ?? FishingGearWikiRatings.ResolveReelModel(reel);
        var reelRating = model is { } actual ? FishingGearWikiRatings.Reel(actual) : null;
        var balance = FishingGearWikiRatings.ResolveWithReelModel(blank, model, line);
        if (support == FishingDepotFloatSupport.UnknownSpoolCapacity)
            Assert.That(balance?.LoadedLineM, Is.Null);
        if (support == FishingDepotFloatSupport.UnknownRatings)
            Assert.That(balance, Is.Null);
        (double Kgf, FishingRodFailure Part)? limit = rod is { } r && filament is { } l
            ? FishingRigBalance.BreakThreshold(r, l) : null;
        var limitPart = limit?.Part switch
        {
            FishingRodFailure.Rod => FishingDepotLimitPart.Blank,
            FishingRodFailure.Line => FishingDepotLimitPart.Line,
            FishingRodFailure.RodAndLine => FishingDepotLimitPart.Both,
            _ => FishingDepotLimitPart.Unknown,
        };
        var supported = support == FishingDepotFloatSupport.Supported;
        if (supported)
            Assert.That(balance?.FloatCastTiles(0), Is.Not.Null);
        const int steps = 8; // Existing measured Float gameplay uses eight exact drag steps.
        int? click = supported ? balance?.HighestSafeDragClick(steps) : null;
        return new FishingDepotRigStats(support, complete, limit?.Kgf, limitPart,
            balance?.LoadedLineM, model == FishingWikiReelModel.CallistoXsr1400 || line is Thicker or Braid,
            reelRating?.MaxDragKgf, reelRating?.PickupCm, supported ? balance?.FloatCastTiles(0) : null,
            supported ? balance?.RetrieveTilesPerSecond : null, click, steps,
            click is { } c ? balance?.DragKgf(c, steps) : null);
    }

    private static FishingDepotSnapshot Stock()
    {
        var n = 2;
        FishingDepotSlotPreview Slot(FishingRigSlot kind, string? id)
        {
            FishingDepotPartPreview? p = id == null ? null : new(new NetEntity(++n), id, id);
            return new(kind, p, p);
        }
        var stats = Wire(Wood, Reel, Mono, FishingDepotFloatSupport.Supported);
        return new(FishingDepotResult.Success, new NetEntity(1), 1, 1, 0, new NetEntity(2), [],
        [
            Slot(FishingRigSlot.Body, Wood), Slot(FishingRigSlot.Reel, Reel), Slot(FishingRigSlot.Line, Mono),
            Slot(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed"), Slot(FishingRigSlot.Float, Pear),
            Slot(FishingRigSlot.Accessory, null),
        ], null, DraftComplete: true, InstalledStats: stats, DraftStats: stats);
    }
}
