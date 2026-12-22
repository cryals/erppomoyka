#nullable enable
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

[TestOf(typeof(QuantumServerSystem))]
public sealed class FishingDomainLightingTest : GameTest
{
    private const string FishingOptedIn = "TestFishingLightingOptedIn";
    private const string FishingDefault = "TestFishingLightingDefault";
    private const string NonFishingOptedIn = "TestNonFishingLightingOptedIn";
    private const string TestDaylight = "#C4D0DC";
    private const int TestDurationSeconds = 120;

    [TestPrototypes]
    private static readonly string Domains = $$"""
- type: bitrunningVirtualDomain
  id: {{FishingOptedIn}}
  name: bitrunning-domain-lone-star-lake-name
  description: bitrunning-domain-lone-star-lake-desc
  hiddenUntilScanned: false
  mapPath: /Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml
  isFishing: true
  fishingLighting:
    daylight: '{{TestDaylight}}'
    cycleSeconds: {{TestDurationSeconds}}

- type: bitrunningVirtualDomain
  id: {{FishingDefault}}
  name: bitrunning-domain-lone-star-lake-name
  description: bitrunning-domain-lone-star-lake-desc
  hiddenUntilScanned: false
  mapPath: /Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml
  isFishing: true

- type: bitrunningVirtualDomain
  id: {{NonFishingOptedIn}}
  name: bitrunning-domain-lone-star-lake-name
  description: bitrunning-domain-lone-star-lake-desc
  hiddenUntilScanned: false
  mapPath: /Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml
  fishingLighting: {}
""";

    [TestCase(FishingOptedIn, true)]
    [TestCase(FishingDefault, false)]
    [TestCase(NonFishingOptedIn, false)]
    public async Task ColdBootAppliesMapLightingOnlyToOptedInFishingDomain(string domain, bool lit)
    {
        await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var quantum = SEntMan.System<QuantumServerSystem>();
            var loop = SEntMan.System<SharedMapSystem>();
            var host = SSpawnAtPosition(null, TestMap!.GridCoords);
            var connection = SEntMan.AddComponent<QuantumServerComponent>(host);

            try
            {
                Assert.That(quantum.TryColdBoot(host, domain), Is.True);
                var map = connection.DomainMapUid!.Value;
                var grid = connection.DomainGridUid!.Value;

                Assert.That(loop.IsInitialized(map), Is.True);
                Assert.That(SEntMan.HasComponent<MapLightComponent>(map), Is.EqualTo(lit));
                Assert.That(SEntMan.HasComponent<LightCycleComponent>(map), Is.EqualTo(lit));
                Assert.That(SEntMan.HasComponent<MapLightComponent>(grid), Is.False);
                Assert.That(SEntMan.HasComponent<LightCycleComponent>(grid), Is.False);

                if (!lit)
                    return;

                var ambient = SComp<MapLightComponent>(map);
                var cycle = SComp<LightCycleComponent>(map);

                Assert.That(ambient.AmbientLightColor, Is.EqualTo(Color.FromSrgb(Color.FromHex(TestDaylight))));
                Assert.That(cycle.OriginalColor, Is.EqualTo(ambient.AmbientLightColor),
                    "The MapInit handler must snapshot the configured ambient, not the default black.");
                Assert.That(cycle.Duration, Is.EqualTo(TimeSpan.FromSeconds(TestDurationSeconds)));
                Assert.That(cycle.InitialOffset, Is.False);
                Assert.That(cycle.Offset, Is.EqualTo(cycle.Duration / 2));
                Assert.That(cycle.Enabled, Is.True);

                var entity = new Entity<LightCycleComponent>(map, cycle);
                var night = SharedLightCycleSystem.GetColor(entity, cycle.OriginalColor, 0f);
                var morning = SharedLightCycleSystem.GetColor(entity, cycle.OriginalColor, TestDurationSeconds * 0.25f);
                var noon = SharedLightCycleSystem.GetColor(entity, cycle.OriginalColor, TestDurationSeconds * 0.5f);
                var nextNight = SharedLightCycleSystem.GetColor(entity, cycle.OriginalColor, TestDurationSeconds);

                Assert.That(night.RByte, Is.Positive);
                Assert.That(night.GByte, Is.Positive);
                Assert.That(night.BByte, Is.Positive);
                Assert.That(morning.RByte, Is.GreaterThan(night.RByte));
                Assert.That(noon.RByte, Is.GreaterThan(morning.RByte));
                Assert.That(noon.GByte, Is.GreaterThan(night.GByte));
                Assert.That(noon.BByte, Is.GreaterThan(night.BByte));
                Assert.That(nextNight, Is.EqualTo(night));
            }
            finally
            {
                quantum.StopDomain((host, connection), immediate: true);
                SEntMan.DeleteEntity(host);
            }
        });
    }
}
