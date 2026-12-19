#nullable enable
using System;
using System.Linq;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Server.ReadyManifest;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Server.Station;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class RoundstartJobsRegressionTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [TestPrototypes]
    private const string SlotReduction = """
        - type: gameMap
          id: RoundstartSlotReductionTest
          mapName: RoundstartSlotReductionTest
          mapPath: /Maps/Test/empty.yml
          minPlayers: 0
          stations:
            Empty:
              stationProto: StandardNanotrasenStation
              components:
              - type: StationNameSetup
                mapNameTemplate: "Roundstart slot reduction"
              - type: StationTraits
                rolls: 0
                groups: {}
              - type: StationJobs
                availableJobs:
                  Passenger: [-1, -1]
                  Chef: [1, 1]

        - type: stationTrait
          id: RoundstartSlotReductionTest
          group: Negative
          name: Roundstart slot reduction test
          report: A fixture removes the chef slot before allocation.
          mapEffects:
          - !type:StationModifyJobs
            set:
              Chef: 0
        """;

    [Test]
    public async Task UnreadyPlayerKeepsLobbyManifestAcrossTwoRounds()
    {
        await Server.WaitAssertion(() =>
        {
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.GameLobbyEnabled, true);
            cfg.SetCVar(ArcaneCCVars.LagDiagnostics, true);
            cfg.SetCVar(CCVars.GameMap, "RoundstartSlotReductionTest");
        });

        for (var i = 0; i < 2; i++)
        {
            await Server.WaitAssertion(() =>
            {
                var ticker = SEntMan.System<ServerGameTicker>();
                ticker.RestartRound();
                ticker.PauseStart();
                ticker.SetGamePreset("sandbox");
                var player = ServerSession!;
                ticker.ToggleReady(player, false);
                Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
                Assert.That(SEntMan.System<ReadyManifestSystem>().CurrentManifest, Is.Empty);
                ticker.StartRound(force: true);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(ServerSession!.AttachedEntity, Is.Null));
        }
    }

    [Test]
    public async Task MapEffectsRemoveReservationsBeforePreSpawnSelection()
    {
        await Server.WaitAssertion(() =>
        {
            var player = ServerSession!;
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.GameLobbyEnabled, true);
            cfg.SetCVar(CCVars.GameMap, "RoundstartSlotReductionTest");
            cfg.SetCVar(TraumaCVars.StationTraitsEnabled, true);
            var ticker = SEntMan.System<ServerGameTicker>();
            ticker.RestartRound();
            ticker.PauseStart();
            ticker.SetGamePreset("sandbox");
            var traits = SEntMan.System<StationTraitsSystem>();
            Assert.That(traits.ForceTrait("RoundstartSlotReductionTest"), Is.True);

            Server.ResolveDependency<IAdminManager>().PromoteHost(player);
            ticker.ToggleReady(player, true);

            var jobs = SEntMan.System<RoundstartJobsSystem>();
            var chef = new ProtoId<JobPrototype>("Chef");
            jobs.SetJob(player, player.UserId, chef);
            Assert.That(jobs.OwnJob(player.UserId), Is.EqualTo(chef));

            var stations = SEntMan.System<ServerStationSystem>();
            var stationJobs = SEntMan.System<ServerStationJobsSystem>();
            var probe = SEntMan.System<RoundstartReservationSelectionProbe>();
            probe.OnSelecting = ev =>
            {
                Assert.That(stations.GetStations().Any(station =>
                    stationJobs.TryGetJobSlot(station, chef.Id, out var slots) && slots == 0), Is.True,
                    "The fixture must actually remove the chef slot before pre-spawn selection.");
                Assert.That(ev.PlayerPool, Does.Contain(player));
                Assert.That(ev.PlayersReservedForJobs?.Contains(player.UserId) ?? false, Is.False,
                    "A slot removed by a map effect must not exclude the player from pre-spawn selection.");
            };
            try
            {
                ticker.StartRound(force: true);
                Assert.That(probe.Seen, Is.True);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            }
            finally
            {
                probe.OnSelecting = null;
            }
        });
    }

    [Test]
    public async Task ReofferingAnExistingReservationRemovesItUntilAccepted()
    {
        await Server.WaitAssertion(() =>
        {
            var player = ServerSession!;
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.GameLobbyEnabled, true);
            var ticker = SEntMan.System<ServerGameTicker>();
            ticker.RestartRound();
            ticker.PauseStart();
            Server.ResolveDependency<IAdminManager>().PromoteHost(player);
            ticker.ToggleReady(player, true);
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.ReadyToPlay));

            var jobs = SEntMan.System<RoundstartJobsSystem>();
            var passenger = new ProtoId<JobPrototype>("Passenger");
            jobs.SetJob(player, player.UserId, passenger);
            Assert.That(jobs.OwnJob(player.UserId), Is.EqualTo(passenger));

            ticker.ToggleReady(player, false);
            jobs.SetJob(player, player.UserId, passenger);
            Assert.That(jobs.OwnJob(player.UserId), Is.Null);
            Assert.That(jobs.BuildState(player).Players.Single(row => row.User == player.UserId).Pending, Is.True);

            ticker.ToggleReady(player, true);
            Assert.That(jobs.OwnJob(player.UserId), Is.Null, "Ordinary readiness must not revive the previous reservation.");
        });
    }

    [Test]
    public async Task RoleTimeRequirementsAreCheckedBeforeCreatingAnOffer()
    {
        await Server.WaitAssertion(() =>
        {
            var player = ServerSession!;
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.GameLobbyEnabled, true);
            cfg.SetCVar(CCVars.GameRoleTimers, true);
            cfg.SetCVar(CCVars.GameRoleWhitelist, false);
            var ticker = SEntMan.System<ServerGameTicker>();
            ticker.RestartRound();
            ticker.PauseStart();
            Server.ResolveDependency<IAdminManager>().PromoteHost(player);
            ticker.ToggleReady(player, false);

            var jobs = SEntMan.System<RoundstartJobsSystem>();
            jobs.SetJob(player, player.UserId, new ProtoId<JobPrototype>("Captain"));
            var row = jobs.BuildState(player).Players.Single(row => row.User == player.UserId);
            Assert.That(row.Pending, Is.False);
            Assert.That(row.Job, Is.Null);
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
        });
    }
}

public sealed partial class RoundstartReservationSelectionProbe : EntitySystem
{
    internal Action<RulePlayerSpawningEvent>? OnSelecting;
    internal bool Seen { get; private set; }

    public override void Initialize()
    {
        SubscribeLocalEvent<RulePlayerSpawningEvent>(OnPlayerSpawning);
    }

    private void OnPlayerSpawning(RulePlayerSpawningEvent ev)
    {
        if (OnSelecting is null)
            return;

        Seen = true;
        OnSelecting(ev);
    }
}
