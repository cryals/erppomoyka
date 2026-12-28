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
        Reel = "ArcaneFishingTackleReelOpenSpin", Mono = "ArcaneFishingTackleLineMono";

    [Test]
    public void FittingLongerBlankChangesCastNotLineLimitAndDoesNotMutateDraft()
    {
        var stock = Stock();
        var before = FishingDepotInspectorModel.MeasurePlan(stock, false);
        var preview = FishingDepotInspectorModel.MeasurePlan(stock, true, Option(FishingRigSlot.Body, Tele));
        Assert.That(before.Limit, Is.EqualTo((0.9d, FishingRodFailure.Line)));
        Assert.That(preview.Limit, Is.EqualTo(before.Limit));
        Assert.That(before.BaseCastTiles, Is.EqualTo(7d));
        Assert.That(before.LoadedLineM, Is.EqualTo(65));
        Assert.That(preview.LoadedLineM, Is.EqualTo(65));
        Assert.That(preview.BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(stock, true).BaseCastTiles, Is.EqualTo(7d));
    }

    [Test]
    public void PartRatingsDoNotPromiseACastOrAReelDependentBreakingStrength()
    {
        var stock = Stock();
        foreach (var reel in new[] { "ArcaneFishingTackleReelLowCast", "UnratedReel" })
        {
            var p = FishingDepotInspectorModel.MeasurePlan(stock, true, Option(FishingRigSlot.Reel, reel));
            Assert.That(p.Limit, Is.EqualTo((0.9d, FishingRodFailure.Line)));
            Assert.That(p.BaseCastTiles, Is.Null);
        }
        var missing = FishingDepotInspectorModel.MeasurePlan(stock, true, Option(FishingRigSlot.Line, "UnratedLine"));
        Assert.That(missing.Limit, Is.Null);
        Assert.That(missing.BaseCastTiles, Is.Null);
        var blocked = Option(FishingRigSlot.Body, Tele) with { StageResult = FishingDepotResult.Incompatible };
        Assert.That(FishingDepotInspectorModel.MeasurePlan(stock, true, blocked).BaseCastTiles, Is.EqualTo(7d));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(stock with
        {
            Slots = stock.Slots.Where(x => x.Slot != FishingRigSlot.Float).ToArray(),
        }, true).BaseCastTiles, Is.Null);
        var unknownAccessory = new FishingDepotPartPreview(new NetEntity(19), null, "unidentified");
        var occupied = stock with
        {
            Slots = stock.Slots.Select(x => x.Slot == FishingRigSlot.Accessory
                ? x with { Proposed = unknownAccessory } : x).ToArray(),
        };
        Assert.That(FishingDepotInspectorModel.MeasurePlan(occupied, true).BaseCastTiles, Is.Null);
    }

    [Test]
    public void RearDragPairShowsOnlyVerifiedCapacityAndDoesNotMutateDraft()
    {
        const string rear = "ArcaneFishingTackleReelRearSpin", thicker = "ArcaneFishingTackleLineMono018";
        var stock = Stock();
        var original = FishingDepotInspectorModel.MeasurePlan(stock, false);
        var mixed = FishingDepotInspectorModel.MeasurePlan(stock, true, Option(FishingRigSlot.Reel, rear));
        Assert.That(mixed.RatedPairInvolved, Is.True);
        Assert.That(mixed.LoadedLineM, Is.Null);
        Assert.That(mixed.BaseCastTiles, Is.Null);
        Assert.That(mixed.Limit, Is.EqualTo(original.Limit));

        var drafted = stock with
        {
            Slots = stock.Slots.Select(x => x.Slot switch
            {
                FishingRigSlot.Body => x with { Proposed = new(new NetEntity(101), Tele, Tele) },
                FishingRigSlot.Reel => x with { Proposed = new(new NetEntity(102), rear, rear) },
                _ => x,
            }).ToArray(),
        };
        var candidate = Option(FishingRigSlot.Line, thicker);
        var paired = FishingDepotInspectorModel.MeasurePlan(drafted, true, candidate);
        Assert.That(paired.RatedPairInvolved, Is.True);
        Assert.That(paired.LoadedLineM, Is.EqualTo(75));
        Assert.That(paired.Limit, Is.EqualTo((1.40d, FishingRodFailure.Line)));
        Assert.That(paired.BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(drafted, true).LoadedLineM, Is.Null);
        Assert.That(FishingDepotInspectorModel.MeasurePlan(drafted, false), Is.EqualTo(original));
        Assert.That(FishingDepotInspectorModel.Rating(rear, FishingDepotSortField.ReelPickup), Is.EqualTo(70));
        Assert.That(FishingDepotInspectorModel.Rating(thicker, FishingDepotSortField.LineBreak), Is.EqualTo(1.40));
    }

    [Test]
    public void BraidFloatPreviewIsExactTeleFineSpinAndDoesNotMutateDraft()
    {
        const string fine = "ArcaneFishingTackleReelFineSpin", braid = "ArcaneFishingTackleLineBraid";
        var stock = Stock();
        var original = FishingDepotInspectorModel.MeasurePlan(stock, false);
        var drafted = stock with
        {
            Slots = stock.Slots.Select(x => x.Slot switch
            {
                FishingRigSlot.Body => x with { Proposed = new(new NetEntity(101), Tele, Tele) },
                FishingRigSlot.Reel => x with { Proposed = new(new NetEntity(102), fine, fine) },
                _ => x,
            }).ToArray(),
        };
        var pair = FishingDepotInspectorModel.MeasurePlan(drafted, true, Option(FishingRigSlot.Line, braid));
        Assert.That(pair.RatedPairInvolved, Is.True);
        Assert.That(pair.LoadedLineM, Is.EqualTo(100));
        Assert.That(pair.Limit, Is.EqualTo((1.80d, FishingRodFailure.Line)));
        Assert.That(pair.BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(drafted, false), Is.EqualTo(original));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(drafted, true).Limit, Is.EqualTo(original.Limit));
        var wrong = drafted with
        {
            Slots = drafted.Slots.Select(x => x.Slot == FishingRigSlot.Reel
                ? x with { Proposed = new(new NetEntity(102), Reel, Reel) } : x).ToArray(),
        };
        // Defensive malformed snapshot: even if a candidate were reported compatible, don't
        // turn a documented spool rating for a different reel into a supported Float cast.
        Assert.That(FishingDepotInspectorModel.MeasurePlan(wrong, true,
            Option(FishingRigSlot.Line, braid)).BaseCastTiles, Is.Null);
        var blocked = Option(FishingRigSlot.Line, braid) with { StageResult = FishingDepotResult.Incompatible };
        Assert.That(FishingDepotInspectorModel.MeasurePlan(wrong, true, blocked),
            Is.EqualTo(FishingDepotInspectorModel.MeasurePlan(wrong, true)));
    }

    [Test]
    public void ActualPaidTeleFineMonoPencilHasVerifiedCapacityAndNeutralCast()
    {
        const string fine = "ArcaneFishingTackleReelFineSpin", pencil = "ArcaneFishingTackleFloatPencil";
        var starter = Stock();
        var draft = starter with
        {
            Slots = starter.Slots.Select(x => x.Slot switch
            {
                FishingRigSlot.Body => x with { Proposed = new(new NetEntity(101), Tele, Tele) },
                FishingRigSlot.Float => x with { Proposed = new(new NetEntity(103), pencil, pencil) },
                _ => x,
            }).ToArray(),
        };
        var proposed = FishingDepotInspectorModel.MeasurePlan(draft, true, Option(FishingRigSlot.Reel, fine));
        Assert.That(proposed.Limit, Is.EqualTo((0.9d, FishingRodFailure.Line)));
        Assert.That(proposed.LoadedLineM, Is.EqualTo(100));
        Assert.That(proposed.BaseCastTiles, Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
        Assert.That(FishingDepotInspectorModel.MeasurePlan(draft, false),
            Is.EqualTo(FishingDepotInspectorModel.MeasurePlan(starter, false)));

        // A physically measurable spool is not itself evidence for a new Float cast layout.
        var wrongBody = draft with
        {
            Slots = draft.Slots.Select(x => x.Slot == FishingRigSlot.Body
                ? x with { Proposed = x.Installed } : x).ToArray(),
        };
        var unknown = FishingDepotInspectorModel.MeasurePlan(wrongBody, true, Option(FishingRigSlot.Reel, fine));
        Assert.That(unknown.LoadedLineM, Is.EqualTo(100));
        Assert.That(unknown.BaseCastTiles, Is.Null);
    }

    private static FishingDepotEntry Option(FishingRigSlot slot, string model)
        => new(new NetEntity(99), model, model, FishingDepotKind.Part, 1, slot, FishingDepotAvailability.Free, FishingDepotResult.Success);

    private static FishingDepotSnapshot Stock()
    {
        var n = 2;
        FishingDepotSlotPreview Slot(FishingRigSlot kind, string? id)
        {
            FishingDepotPartPreview? p = id == null ? null : new(new NetEntity(++n), id, id);
            return new(kind, p, p);
        }
        return new(FishingDepotResult.Success, new NetEntity(1), 1, 1, 0, new NetEntity(2), [],
        [
            Slot(FishingRigSlot.Body, Wood), Slot(FishingRigSlot.Reel, Reel), Slot(FishingRigSlot.Line, Mono),
            Slot(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed"), Slot(FishingRigSlot.Float, "ArcaneFishingTackleFloatPear"),
            Slot(FishingRigSlot.Accessory, null),
        ], null);
    }
}
