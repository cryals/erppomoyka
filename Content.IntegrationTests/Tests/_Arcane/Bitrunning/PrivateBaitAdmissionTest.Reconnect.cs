#nullable enable
using System.Linq;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Inventory;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

public sealed partial class PrivateBaitAdmissionTest
{
    // Use real join/mind attachment just for these tests; retain the ordinary fixture configuration elsewhere.
    private static PoolSettings ReconnectPair => new() { Connected = true, Dirty = true, DummyTicker = false };

    [Test]
    [PairConfig(nameof(ReconnectPair))]
    public async Task ReconnectedOwnerCanReturnTheSameAdmittedPouchButNotWithAChangedRunnerMind()
    {
        await WithNativeStationSourceAsync(async source =>
        {
            var service = SEntMan.System<PrivateBaitAdmissionSystem>();
            var quantum = SEntMan.System<QuantumServerSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var previous = ServerSession!;
            EntityUid avatar = default, portion = default, originalMind = default;
            PrivateBaitObservationTicket ticket = default;
            await Server.WaitAssertion(() =>
            {
                (ticket, portion) = SeedPackedSource(source);
                avatar = ConnectNative(source);
                originalMind = SComp<AvatarConnectionComponent>(avatar).RunnerMind!.Value;
                Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false),
                    Is.EqualTo(PrivateBaitPackedMove.Moved));
            });

            var current = await ReconnectRealOwner(previous, avatar);
            await Server.WaitAssertion(() =>
            {
                var connection = SComp<AvatarConnectionComponent>(avatar);
                Assert.That(connection.RunnerMind, Is.EqualTo(originalMind));
                // Keep the new authenticated client and original avatar: a replaced mind link alone must refuse the move.
                connection.RunnerMind = source.Body;
                try
                {
                    Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, true),
                        Is.EqualTo(PrivateBaitPackedMove.Blocked));
                    Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out _), Is.False);
                    Assert.That(inventory.TryGetSlotEntity(avatar, "belt", out var stillWorn), Is.True);
                    Assert.That(stillWorn, Is.EqualTo(source.Pouch));
                }
                finally
                {
                    connection.RunnerMind = originalMind;
                }
                Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false),
                    Is.EqualTo(PrivateBaitPackedMove.Blocked), "Reconnect is not permission to reimport.");
                Assert.That(quantum.TryRequestDisconnectAvatar(avatar, avatar, false), Is.True);
            });
            await Pair.RunTicksSync((int) Math.Ceiling(6 / SGameTiming.TickPeriod.TotalSeconds));
            await Server.WaitAssertion(() =>
            {
                Assert.That(current.AttachedEntity, Is.EqualTo(source.Body));
                Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out var returned), Is.True);
                Assert.That(returned, Is.EqualTo(source.Pouch));
                Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(portion));
                Assert.That(SComp<TransformComponent>(portion).MapUid, Is.EqualTo(SComp<TransformComponent>(source.Body).MapUid));
                Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, true),
                    Is.EqualTo(PrivateBaitPackedMove.Blocked), "Return cannot be replayed.");
            });
        });
    }

    [Test]
    [PairConfig(nameof(ReconnectPair))]
    public async Task ReconnectedOwnerMustReserveAgainBeforeAnUnadmittedStationDraftCanMove()
    {
        await WithNativeStationSourceAsync(async source =>
        {
            var service = SEntMan.System<PrivateBaitAdmissionSystem>();
            var previous = ServerSession!;
            PrivateBaitObservationTicket ticket = default;
            EntityUid portion = default;
            await Server.WaitAssertion(() => (ticket, portion) = SeedPackedSource(source));
            var current = await ReconnectRealOwner(previous, source.Body);
            await Server.WaitAssertion(() =>
            {
                Assert.That(service.TryReadStationBait(source.Server, source.Pod, source.Body, ticket, out _), Is.False);
                Assert.That(service.TryReserveStationBait(source.Server, source.Pod, source.Body, out var fresh), Is.True);
                Assert.That(fresh, Is.Not.EqualTo(ticket));
                Assert.That(service.TryReadStationBait(source.Server, source.Pod, source.Body, ticket, out _), Is.False);
                Assert.That(service.TryReadStationBait(source.Server, source.Pod, source.Body, fresh, out _), Is.True);
                Assert.That(service.TryReserveStationBait(source.Server, source.Pod, source.Body, out _), Is.False);
                Assert.That(SEntMan.System<QuantumServerSystem>().TryConnectRunner(source.Server, source.Pod, source.Body), Is.True);
                var avatar = current.AttachedEntity!.Value;
                Assert.That(avatar, Is.Not.EqualTo(source.Body));
                Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false),
                    Is.EqualTo(PrivateBaitPackedMove.Blocked));
                var inventory = SEntMan.System<InventorySystem>();
                Assert.That(inventory.TryGetSlotEntity(avatar, "belt", out _), Is.False);
                Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out var original), Is.True);
                Assert.That(original, Is.EqualTo(source.Pouch));
                Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(portion));
                Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, fresh, false),
                    Is.EqualTo(PrivateBaitPackedMove.Moved));
                Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, fresh, true),
                    Is.EqualTo(PrivateBaitPackedMove.Moved));
                Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out var returned), Is.True);
                Assert.That(returned, Is.EqualTo(source.Pouch));
                Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(portion));
            });
        });
    }

    private async Task<ICommonSession> ReconnectRealOwner(ICommonSession previous, EntityUid expectedEntity)
    {
        var network = Client.ResolveDependency<IClientNetManager>();
        var players = Server.ResolveDependency<IPlayerManager>();
        var name = previous.Name;
        await Client.WaitPost(() => network.ClientDisconnect("Fishing custody reconnect test"));
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(previous.Status, Is.EqualTo(SessionStatus.Disconnected));
            Assert.That(players.Sessions, Is.Empty);
            Assert.That(SEntMan.Deleted(expectedEntity) || SEntMan.IsQueuedForDeletion(expectedEntity), Is.False);
            Assert.That(SEntMan.HasComponent<ActorComponent>(expectedEntity), Is.False);
        });
        await Task.WhenAll(Client.WaitIdleAsync(), Server.WaitIdleAsync());
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => network.ClientConnect(null!, 0, name));
        ICommonSession? observed = null;
        for (var tick = 0; tick < 100 && observed == null; tick += 5)
        {
            await Pair.RunTicksSync(5);
            await Task.WhenAll(Client.WaitIdleAsync(), Server.WaitIdleAsync());
            await Server.WaitPost(() =>
                observed = players.Sessions.SingleOrDefault(p => p.Status == SessionStatus.InGame && p.AttachedEntity == expectedEntity));
        }
        Assert.That(observed, Is.Not.Null, "The real ticker must attach the reconnecting client to the surviving entity.");
        var current = observed!;
        await Server.WaitAssertion(() =>
        {
            Assert.That(current, Is.Not.SameAs(previous));
            Assert.That(current.UserId, Is.EqualTo(previous.UserId));
            Assert.That(current.Status, Is.EqualTo(SessionStatus.InGame));
            Assert.That(current.AttachedEntity, Is.EqualTo(expectedEntity));
        });
        return current;
    }
}
