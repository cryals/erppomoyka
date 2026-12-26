#nullable enable
using System.Linq;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Emag.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

[TestOf(typeof(QuantumServerSystem))]
public sealed class FishingRandomDomainIsolationTest : GameTest
{
    private static readonly string[] ExistingOrdinaryDomains =
    [
        "BeachBar", "BreezeBay", "GrasslandHunt", "CosmicVestige", "XenomorphInfestation", "MetaCentral",
        "AbductorShip", "PizzaParty", "CorsairCove", "ZealotArena", "ExperimentalSoldier", "SpecialSquad",
    ];

    [Test]
    public async Task OrdinaryRandomCandidatesExcludeFishingButKeepExistingFiltersAndOrder()
    {
        await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var quantum = SEntMan.System<QuantumServerSystem>();
            var domains = SEntMan.System<BitrunningDomainSystem>();
            Assert.That(domains.TryGetDomain("LoneStarLake", out var texas), Is.True);
            var actualTexas = texas!;
            Assert.That(actualTexas.IsFishing, Is.True);
            Assert.That(actualTexas.Difficulty, Is.EqualTo(BitrunningDifficulty.Peaceful));
            Assert.That(actualTexas.Cost, Is.Zero);
            Assert.That(domains.TryGetDomain("MudwaterRiver", out var missouri), Is.True);
            Assert.That(missouri!.IsFishing, Is.True);
            Assert.That(missouri.Difficulty, Is.EqualTo(BitrunningDifficulty.Peaceful));
            Assert.That(missouri.Cost, Is.EqualTo(1));
            Assert.That(domains.TryGetDomain("BreezeBay", out var breeze), Is.True);
            Assert.That(breeze!.IsFishing, Is.False, "Legacy non-fishing domains must remain ordinary candidates.");

            var coordinates = TestMap!.GridCoords;
            var server = SSpawnAtPosition(null, coordinates);
            var missingServer = SSpawnAtPosition(null, coordinates);
            var state = SEntMan.AddComponent<QuantumServerComponent>(server);
            try
            {
                Assert.That(quantum.GetRandomDomainCandidates(missingServer), Is.Empty);
                Assert.That(quantum.GetRandomDomainId(missingServer), Is.Null);

                // Zero cost must not hide the former bug: the actual stock Texas qualified before exclusion.
                Check(points: 0, scannerTier: 1, emagged: false);
                Assert.That(quantum.GetRandomDomainCandidates(server),
                    Is.SupersetOf(new[] { "BeachBar", "BreezeBay", "GrasslandHunt" }));

                // Keep all affordable non-Extreme ordinary domains, not just combat domains.
                Check(points: 20, scannerTier: 1, emagged: false);
                Assert.That(quantum.GetRandomDomainCandidates(server),
                    Is.SupersetOf(ExistingOrdinaryDomains.Where(id => id != "SpecialSquad")));
                Assert.That(quantum.GetRandomDomainCandidates(server), Does.Not.Contain("SpecialSquad"));

                // The old scanner rule must not be bypassed by the fishing exclusion.
                Check(points: 20, scannerTier: 0, emagged: false);
                Assert.That(quantum.GetRandomDomainCandidates(server), Does.Not.Contain("BreezeBay"));

                // The original emag gate remains exactly in effect for the Extreme domain.
                SEntMan.AddComponent<EmaggedComponent>(server);
                Check(points: 20, scannerTier: 1, emagged: true);
                Assert.That(quantum.GetRandomDomainCandidates(server), Is.SupersetOf(ExistingOrdinaryDomains));
            }
            finally
            {
                SEntMan.DeleteEntity(missingServer);
                SEntMan.DeleteEntity(server);
            }

            void Check(int points, int scannerTier, bool emagged)
            {
                // Configure test fixture inputs, then enumerate the real server method, not a mock.
                state.Points = points;
                state.ScannerTier = scannerTier;

                // Former eligibility, in the same original enumeration order, independent of the new method.
                var oldEligible = domains.GetAllDomains()
                    .Where(d => d.Cost <= points)
                    .Where(d => !d.HiddenUntilScanned || scannerTier >= d.RequiredScannerTier)
                    .Where(d => emagged || d.Difficulty != BitrunningDifficulty.Extreme)
                    .ToArray();
                if (scannerTier >= 1)
                    Assert.That(oldEligible.Select(d => d.ID), Does.Contain("LoneStarLake"));

                if (scannerTier >= 1 && points >= 1)
                    Assert.That(oldEligible.Select(d => d.ID), Does.Contain("MudwaterRiver"));
                var expected = oldEligible.Where(d => !d.IsFishing).Select(d => d.ID).ToArray();
                var candidates = quantum.GetRandomDomainCandidates(server);
                Assert.That(candidates, Is.EqualTo(expected), "Only IsFishing may remove entries; preserve order and eligibility.");
                Assert.That(candidates, Does.Not.Contain("LoneStarLake"));
                Assert.That(candidates, Does.Not.Contain("MudwaterRiver"));

                // Exercise the real random selection once. All candidate membership is deterministic above.
                var chosen = quantum.GetRandomDomainId(server);
                if (expected.Length == 0)
                    Assert.That(chosen, Is.Null);
                else
                    Assert.That(expected, Does.Contain(chosen));
            }
        });
    }
}
