#nullable enable
using System.Numerics;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

[TestOf(typeof(BitrunningObjectiveSystem))]
public sealed class CatchFishObjectiveTest : GameTest
{
    [Test]
    public async Task DirectedCatchCompletesTheDomainOnTheFifthFish()
    {
        await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var coordinates = TestMap!.GridCoords;
            var server = SSpawnAtPosition("QuantumServer", coordinates);
            var objective = SComp<QuantumServerComponent>(server);
            objective.State = BitrunningServerState.Running;
            objective.CurrentDomain = "BreezeBay";
            objective.ObjectiveType = BitrunningObjectiveType.CatchFish;
            objective.ObjectiveGoal = 5;

            var avatar = SSpawnAtPosition(null, coordinates);
            SEntMan.AddComponent<AvatarConnectionComponent>(avatar).Server = server;
            objective.ActiveConnections.Add(avatar);

            var maps = SEntMan.System<SharedMapSystem>();
            var otherMap = maps.CreateMap(out var otherMapId);
            try
            {
                objective.DomainMapUid = SComp<TransformComponent>(server).MapUid;

                var visitor = SSpawnAtPosition(null, coordinates);
                CatchFish(visitor, coordinates);
                Assert.That(objective.ObjectivePoints, Is.Zero, "A non-avatar must not count.");

                var otherCoordinates = new EntityCoordinates(otherMap, Vector2.Zero);
                var otherAvatar = SSpawnAtPosition(null, otherCoordinates);
                SEntMan.AddComponent<AvatarConnectionComponent>(otherAvatar).Server = server;
                objective.ActiveConnections.Add(otherAvatar);

                CatchFish(otherAvatar, otherCoordinates);
                CatchFish(avatar, otherCoordinates);
                Assert.That(objective.ObjectivePoints, Is.Zero,
                    "Neither fishing outside the domain nor a fish from another map counts.");

                for (var i = 0; i < 4; i++)
                    CatchFish(avatar, coordinates);

                Assert.That(objective.ObjectivePoints, Is.EqualTo(4));
                Assert.That(objective.ObjectiveCompleted, Is.False);

                CatchFish(avatar, coordinates, "ScrapBucket");
                Assert.That(objective.ObjectivePoints, Is.EqualTo(4), "Fishing scrap is not a fish.");
                Assert.That(objective.ObjectiveCompleted, Is.False);

                CatchFish(avatar, coordinates);

                Assert.That(objective.ObjectivePoints, Is.EqualTo(5));
                Assert.That(objective.ObjectiveCompleted, Is.True);

                CatchFish(avatar, coordinates);

                Assert.That(objective.ObjectivePoints, Is.EqualTo(5));
            }
            finally
            {
                objective.DomainMapUid = null;
                objective.ActiveConnections.Clear();
                maps.DeleteMap(otherMapId);
            }
        });
    }

    private void CatchFish(EntityUid fisher, EntityCoordinates coordinates, string prototype = "FishBass")
    {
        var fish = SSpawnAtPosition(prototype, coordinates);
        var ev = new FishCaughtEvent(fish, fisher);
        SEntMan.EventBus.RaiseLocalEvent(fish, ref ev);
    }
}
