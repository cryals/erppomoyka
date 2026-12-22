using System;
using System.Linq;
using Content.Arcane.Server.Fishing.Licenses;
using NUnit.Framework;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Pure policy tests in the test project that already references the Arcane server assembly.
/// </summary>
[TestFixture]
public sealed class FishingLicenseExportPolicyTest
{
    private const string Lake = "LoneStarLake";
    private const string OtherLake = "TestOtherWaterway";

    [Test]
    public void BasicCountsCumulativeOriginalsAndDebitsFirstVerifiedNonemptyDeliveryOnly()
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake });
        var account = Guid.NewGuid();
        var run = Open(policy, account);
        var caught = Catch(policy, run, account, 9);
        Activate(policy, account, FishingLicenseTier.Basic, FishingLicenseTerm.One);
        var export = Guid.NewGuid();
        Assert.That(policy.Reserve(account, run, Lake, Guid.NewGuid(), caught.Take(0).ToArray(), out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(account, run, Lake, export, caught[..5], out var permit),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.ConfirmDelivery(permit, caught[..4]), Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.EqualTo(1));
        Assert.That(policy.ConfirmDelivery(permit, caught[..5].Reverse().ToArray()),
            Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.Zero);

        Assert.That(policy.Reserve(account, run, Lake, export, caught[..5], out var duplicate),
            Is.EqualTo(FishingLicenseResult.AlreadyCommitted));
        Assert.That(duplicate, Is.EqualTo(default(FishingLicenseAttempt)));
        Assert.That(policy.ConfirmDelivery(permit, caught[..5]), Is.EqualTo(FishingLicenseResult.AlreadyCommitted));

        Assert.That(policy.Reserve(account, run, Lake, Guid.NewGuid(), caught[5..8], out var second),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.ConfirmDelivery(second, caught[5..8]), Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.Reserve(account, run, Lake, Guid.NewGuid(), caught[8..], out _),
            Is.EqualTo(FishingLicenseResult.OverQuota));

        var next = Open(policy, account);
        Assert.That(policy.Reserve(account, next, Lake, Guid.NewGuid(), Catch(policy, next, account, 1), out _),
            Is.EqualTo(FishingLicenseResult.Exhausted));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.Zero);
    }

    [TestCase(FishingLicenseTerm.One, 1)]
    [TestCase(FishingLicenseTerm.Three, 3)]
    [TestCase(FishingLicenseTerm.Seven, 7)]
    [TestCase(FishingLicenseTerm.Permanent, 0)]
    public void ExpandedHasNoBasicCapAndTermsConsumeOnlyDistinctRuns(FishingLicenseTerm term, int uses)
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake });
        var account = Guid.NewGuid();
        var voucher = Activate(policy, account, FishingLicenseTier.Expanded, term);
        var unlimitedRuns = term == FishingLicenseTerm.Permanent;
        for (var i = 0; i < (unlimitedRuns ? 9 : uses); i++)
        {
            var run = Open(policy, account);
            var caught = Catch(policy, run, account, 10);
            Assert.That(policy.Reserve(account, run, Lake, Guid.NewGuid(), caught, out var permit),
                Is.EqualTo(FishingLicenseResult.Reserved));
            Assert.That(policy.ConfirmDelivery(permit, caught), Is.EqualTo(FishingLicenseResult.Committed));
            var extra = Catch(policy, run, account, 1);
            Assert.That(policy.Reserve(account, run, Lake, Guid.NewGuid(), extra, out var second),
                Is.EqualTo(FishingLicenseResult.Reserved));
            Assert.That(policy.ConfirmDelivery(second, extra), Is.EqualTo(FishingLicenseResult.Committed));
            int? expected = unlimitedRuns ? null : uses - i - 1;
            Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.EqualTo(expected));
            Assert.That(policy.Activate(account, voucher), Is.EqualTo(FishingLicenseResult.AlreadyActivated));
            policy.CloseRun(run);
        }
    }

    [Test]
    public void RejectsUnknownWaterwaysWrongOwnerAndUnknownDuplicateOrForeignCatch()
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake, OtherLake });
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var run = Open(policy, owner);
        Assert.That(policy.AdmitParticipant(run, other), Is.True);
        Assert.That(policy.OpenRun(Guid.NewGuid(), "lonestarlake"), Is.False);
        Assert.That(policy.OpenRun(Guid.NewGuid(), "US"), Is.False);
        Activate(policy, owner, FishingLicenseTier.Basic, FishingLicenseTerm.Three);
        Activate(policy, other, FishingLicenseTier.Expanded, FishingLicenseTerm.One);
        var ownerCatch = Catch(policy, run, owner, 1);
        var foreign = Catch(policy, run, other, 1);

        Assert.That(policy.Reserve(owner, run, OtherLake, Guid.NewGuid(), ownerCatch, out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(owner, run, Lake, Guid.NewGuid(), foreign, out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(owner, run, Lake, Guid.NewGuid(), new[] { Guid.NewGuid() }, out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(owner, run, Lake, Guid.NewGuid(), null, out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(owner, run, Lake, Guid.NewGuid(), new[] { ownerCatch[0], ownerCatch[0] }, out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.RecordCatch(run, other, ownerCatch[0]), Is.False);
        var unlicensed = Guid.NewGuid();
        Assert.That(policy.AdmitParticipant(run, unlicensed), Is.True);
        Assert.That(policy.Reserve(unlicensed, run, Lake, Guid.NewGuid(), Catch(policy, run, unlicensed, 1), out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.GetBalance(owner, Lake)?.RemainingRuns, Is.EqualTo(3));
    }

    [Test]
    public void CancelAllowsSameSealToRetryButLateAttemptCannotSpendAndOriginalCannotExportTwice()
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake });
        var account = Guid.NewGuid();
        var run = Open(policy, account);
        Activate(policy, account, FishingLicenseTier.Basic, FishingLicenseTerm.Three);
        var caught = Catch(policy, run, account, 2);
        var export = Guid.NewGuid();
        Assert.That(policy.Reserve(account, run, Lake, export, caught, out var old), Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.Reserve(account, run, Lake, export, caught.Reverse().ToArray(), out var duplicate),
            Is.EqualTo(FishingLicenseResult.AlreadyReserved));
        Assert.That(duplicate, Is.EqualTo(default(FishingLicenseAttempt)));
        Assert.That(policy.Cancel(old), Is.EqualTo(FishingLicenseResult.Cancelled));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.EqualTo(3));
        Assert.That(policy.Reserve(account, run, Lake, export, caught[..1], out _), Is.EqualTo(FishingLicenseResult.Conflict));
        Assert.That(policy.Reserve(account, run, Lake, export, caught, out var retry), Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(retry, Is.Not.EqualTo(old));
        Assert.That(policy.ConfirmDelivery(old, caught), Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.ConfirmDelivery(retry, caught), Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.Reserve(account, run, Lake, Guid.NewGuid(), caught, out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.EqualTo(2));
    }

    [Test]
    public void LastCreditCannotBeReservedInTwoRunsAndClosingReleasesWithoutDebit()
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake });
        var account = Guid.NewGuid();
        var firstRun = Open(policy, account);
        var secondRun = Open(policy, account);
        Activate(policy, account, FishingLicenseTier.Basic, FishingLicenseTerm.One);
        var first = Catch(policy, firstRun, account, 1);
        var second = Catch(policy, secondRun, account, 1);
        Assert.That(policy.Reserve(account, firstRun, Lake, Guid.NewGuid(), first, out var firstPermit),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.Reserve(account, secondRun, Lake, Guid.NewGuid(), second, out _),
            Is.EqualTo(FishingLicenseResult.Busy));
        policy.CloseRun(firstRun);
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.EqualTo(1));
        Assert.That(policy.ConfirmDelivery(firstPermit, first), Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(account, secondRun, Lake, Guid.NewGuid(), second, out var secondPermit),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.ConfirmDelivery(secondPermit, second), Is.EqualTo(FishingLicenseResult.Committed));
    }

    [Test]
    public void TierIsFrozenForCommittedRunAndSerialCannotChangeProduct()
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake });
        var account = Guid.NewGuid();
        var run = Open(policy, account);
        var ticket = Activate(policy, account, FishingLicenseTier.Basic, FishingLicenseTerm.One);
        var upgrade = new FishingLicenseVoucher(Guid.NewGuid(), account, Lake, FishingLicenseTier.Expanded,
            FishingLicenseTerm.Permanent);
        Assert.That(policy.Activate(account, upgrade), Is.EqualTo(FishingLicenseResult.ActiveBalance));
        Assert.That(policy.Activate(account, ticket with { Term = FishingLicenseTerm.Seven }),
            Is.EqualTo(FishingLicenseResult.Conflict));
        var caught = Catch(policy, run, account, 9);
        Assert.That(policy.Reserve(account, run, Lake, Guid.NewGuid(), caught[..8], out var permit),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.ConfirmDelivery(permit, caught[..8]), Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.Activate(account, upgrade), Is.EqualTo(FishingLicenseResult.Activated));
        Assert.That(policy.Reserve(account, run, Lake, Guid.NewGuid(), caught[8..], out _),
            Is.EqualTo(FishingLicenseResult.OverQuota));
    }

    [Test]
    public void SameRunKeepsVoucherReceiptsQuotasAndPendingAttemptsSeparatePerAccount()
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake });
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var run = Open(policy, alice);
        Assert.That(policy.AdmitParticipant(run, bob), Is.True);
        var aliceVoucher = Activate(policy, alice, FishingLicenseTier.Basic, FishingLicenseTerm.One);
        Assert.That(policy.Activate(bob, aliceVoucher), Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Activate(bob, aliceVoucher with { Account = bob }), Is.EqualTo(FishingLicenseResult.Conflict));
        Assert.That(policy.GetBalance(bob, Lake), Is.Null);
        Activate(policy, bob, FishingLicenseTier.Basic, FishingLicenseTerm.Three);

        var aliceCatch = Catch(policy, run, alice, 8);
        var bobCatch = Catch(policy, run, bob, 9);
        var aliceBox = Guid.NewGuid();
        Assert.That(policy.Reserve(alice, run, Lake, aliceBox, aliceCatch[..5], out var aliceFirst),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.Reserve(bob, run, Lake, aliceBox, aliceCatch[..5], out var stolen),
            Is.EqualTo(FishingLicenseResult.Conflict));
        Assert.That(stolen, Is.EqualTo(default(FishingLicenseAttempt)));
        Assert.That(policy.Reserve(bob, run, Lake, Guid.NewGuid(), bobCatch[..8], out var bobFirst),
            Is.EqualTo(FishingLicenseResult.Reserved));

        Assert.That(policy.ConfirmDelivery(bobFirst, bobCatch[..8]), Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.GetBalance(bob, Lake)?.RemainingRuns, Is.EqualTo(2));
        Assert.That(policy.GetBalance(alice, Lake)?.RemainingRuns, Is.EqualTo(1));
        Assert.That(policy.ConfirmDelivery(aliceFirst, aliceCatch[..5]), Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.Reserve(alice, run, Lake, Guid.NewGuid(), aliceCatch[5..], out var aliceSecond),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.ConfirmDelivery(aliceSecond, aliceCatch[5..]), Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.Reserve(bob, run, Lake, Guid.NewGuid(), bobCatch[8..], out _),
            Is.EqualTo(FishingLicenseResult.OverQuota));
        Assert.That(policy.GetBalance(alice, Lake)?.RemainingRuns, Is.Zero);
        Assert.That(policy.GetBalance(bob, Lake)?.RemainingRuns, Is.EqualTo(2));
    }

    [Test]
    public void PartialCallbackKeepsClaimsPendingAndCannotDebitAfterRunCutoff()
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake });
        var account = Guid.NewGuid();
        var oldRun = Open(policy, account);
        var newRun = Open(policy, account);
        Activate(policy, account, FishingLicenseTier.Basic, FishingLicenseTerm.One);
        var originals = Catch(policy, oldRun, account, 2);
        var next = Catch(policy, newRun, account, 1);
        var box = Guid.NewGuid();
        Assert.That(policy.Reserve(account, oldRun, Lake, box, originals, out var attempt),
            Is.EqualTo(FishingLicenseResult.Reserved));

        // This is a mismatched report from an escrow adapter, not a physical rollback test.
        Assert.That(policy.ConfirmDelivery(attempt, originals[..1]), Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(account, oldRun, Lake, box, originals, out var replay),
            Is.EqualTo(FishingLicenseResult.AlreadyReserved));
        Assert.That(replay, Is.EqualTo(default(FishingLicenseAttempt)));
        Assert.That(policy.Reserve(account, oldRun, Lake, Guid.NewGuid(), originals, out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(account, newRun, Lake, Guid.NewGuid(), next, out _),
            Is.EqualTo(FishingLicenseResult.Busy));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.EqualTo(1));

        policy.CloseRun(oldRun);
        Assert.That(policy.ConfirmDelivery(attempt, originals), Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.RecordCatch(newRun, account, originals[0]), Is.False);
        Assert.That(policy.Reserve(account, newRun, Lake, Guid.NewGuid(), originals, out _),
            Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.Reserve(account, newRun, Lake, Guid.NewGuid(), next, out var nextAttempt),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.ConfirmDelivery(attempt, originals), Is.EqualTo(FishingLicenseResult.Rejected));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.EqualTo(1));
        Assert.That(policy.ConfirmDelivery(nextAttempt, next), Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.Zero);
    }

    [Test]
    public void OldCommittedReceiptAfterRunClosesCannotChargeNewVoucherOrBeReusedInNewRun()
    {
        var policy = new FishingLicenseExportPolicy(new[] { Lake });
        var account = Guid.NewGuid();
        var oldRun = Open(policy, account);
        var voucher = Activate(policy, account, FishingLicenseTier.Basic, FishingLicenseTerm.One);
        var oldCatch = Catch(policy, oldRun, account, 1);
        var export = Guid.NewGuid();
        Assert.That(policy.Reserve(account, oldRun, Lake, export, oldCatch, out var oldAttempt),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.ConfirmDelivery(oldAttempt, oldCatch), Is.EqualTo(FishingLicenseResult.Committed));
        policy.CloseRun(oldRun);
        Assert.That(policy.OpenRun(oldRun, Lake), Is.False);
        Activate(policy, account, FishingLicenseTier.Expanded, FishingLicenseTerm.Seven);
        var newRun = Open(policy, account);
        var newCatch = Catch(policy, newRun, account, 1);
        Assert.That(policy.Activate(account, voucher), Is.EqualTo(FishingLicenseResult.AlreadyActivated));
        Assert.That(policy.Reserve(account, newRun, Lake, export, newCatch, out _),
            Is.EqualTo(FishingLicenseResult.Conflict));
        Assert.That(policy.Reserve(account, oldRun, Lake, export, oldCatch, out var replay),
            Is.EqualTo(FishingLicenseResult.AlreadyCommitted));
        Assert.That(replay, Is.EqualTo(default(FishingLicenseAttempt)));
        Assert.That(policy.ConfirmDelivery(oldAttempt, oldCatch), Is.EqualTo(FishingLicenseResult.AlreadyCommitted));
        Assert.That(policy.GetBalance(account, Lake), Is.EqualTo(new FishingLicenseBalance(FishingLicenseTier.Expanded, 7)));

        Assert.That(policy.Reserve(account, newRun, Lake, Guid.NewGuid(), newCatch, out var newAttempt),
            Is.EqualTo(FishingLicenseResult.Reserved));
        Assert.That(policy.ConfirmDelivery(newAttempt, newCatch), Is.EqualTo(FishingLicenseResult.Committed));
        Assert.That(policy.ConfirmDelivery(oldAttempt, oldCatch), Is.EqualTo(FishingLicenseResult.AlreadyCommitted));
        Assert.That(policy.GetBalance(account, Lake)?.RemainingRuns, Is.EqualTo(6));
    }

    private static Guid Open(FishingLicenseExportPolicy policy, Guid account)
    {
        var run = Guid.NewGuid();
        Assert.That(policy.OpenRun(run, Lake), Is.True);
        Assert.That(policy.AdmitParticipant(run, account), Is.True);
        return run;
    }

    private static Guid[] Catch(FishingLicenseExportPolicy policy, Guid run, Guid account, int count) =>
        Enumerable.Range(0, count).Select(_ =>
        {
            var caught = Guid.NewGuid();
            Assert.That(policy.RecordCatch(run, account, caught), Is.True);
            return caught;
        }).ToArray();

    private static FishingLicenseVoucher Activate(FishingLicenseExportPolicy policy, Guid account,
        FishingLicenseTier tier, FishingLicenseTerm term)
    {
        var voucher = new FishingLicenseVoucher(Guid.NewGuid(), account, Lake, tier, term);
        Assert.That(policy.Activate(account, voucher), Is.EqualTo(FishingLicenseResult.Activated));
        return voucher;
    }
}
