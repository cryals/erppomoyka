// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Server.Achievements;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.VendingMachines;
using Content.Shared.Verbs;
using Content.Trauma.Client.VendingMachines.UI;
using Content.Trauma.Shared.VendingMachines;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class PublicEmeraldDockNativeTest
{
    private sealed record PublicRodOwnerRun(FundedStation Funding,PaidCustodyDomain Domain,EntityUid Permit,EntityUid Original,
        EntityUid[] Parts,FishingFloatRigSnapshot Gear,EntityUid Escrow,EntityUid Carrier,EntityUid South,uint Paid,Guid Generation);
    // One conditional actual-sku + same physical rig check, with the separate typed ordinary/owner
    // two-client gameplay helper. Compact station fixture is not normal WonderBox acquisition proof.
    [Test]
    [EnsureCVar(Side.Server,typeof(ArcaneCVars),nameof(ArcaneCVars.AchievementsEnabled),true)]
    public async Task PaidPublicTexasRodOriginalAndOrdinaryTwoClientNative()
    {
        _lastNativeDirectionReleasedReal=null;_nativeDirectionPaceChecks=0;
        var ctx=await SetupPublicRodOwner(longRunSupply:true);
        await PlayTypedPublicTexasTwoClient(ctx,()=>ConnectPublicRodOwner(ctx));
        await RecoverPublicRodOwner(ctx);
    }

    [Test]
    [EnsureCVar(Side.Server,typeof(ArcaneCVars),nameof(ArcaneCVars.AchievementsEnabled),true)]
    public async Task PaidPublicTexasRodHarmfulPowerExitNative()
    {
        _lastNativeDirectionReleasedReal=null;_nativeDirectionPaceChecks=0;
        var ctx=await SetupPublicRodOwner(); // same two genuine funded TX5s, native 100 NP purchase and physical deposit
        var f=ctx.Funding;var d=ctx.Domain;var owner=ServerSession!;
        var projection=SEntMan.System<PrivateStationFloatProjectionSystem>();var results=SEntMan.System<PublicTexasProjectionResultSystem>();
        var cycle=SEntMan.System<FloatCycleSystem>();var power=SEntMan.System<SharedPowerReceiverSystem>();var hands=SEntMan.System<SharedHandsSystem>();
        var manager=SEntMan.System<AchievementManager>();var achievement=SProtoMan.Index<AchievementPrototype>("LegendaryFisher");
        QuantumServerComponent run=null!;PublicTexasProjectionResultSystem.Gate gate=null!;int achievementBefore=0;
        HashSet<EntityUid> fishBefore=[];EntityUid action=default,lure=default;uint nonce=0;
        ActionComponent actionIdentity=null!;NetEntity netAction=default;NetCoordinates target=default;TimeSpan biteDeadline=default;TimeSpan? retiredAt=null;
        await ConnectPublicRodOwner(ctx);
        await Server.WaitAssertion(()=>
        {
            run=SComp<QuantumServerComponent>(f.Server);gate=SComp<PublicTexasProjectionRunGateComponent>(d.Map).Authority!;
            Assert.That(results.IsCanonicalRunBound(f.Server,run),Is.True);Assert.That(gate.Run,Is.SameAs(run));
            Assert.That(manager.IsLoaded(owner),Is.True);achievementBefore=manager.BuildData(owner,achievement).Progress;
            fishBefore=PhysicalFish();Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{d.Avatar}));
            Assert.That(projection.TryCapture(d.Avatar,ctx.Carrier,out var observed)&&projection.IsPublicProjection(observed)&&observed.Generation==ctx.Generation&&observed.Portion==null,Is.True);
            Assert.That(hands.GetActiveItem(d.Avatar),Is.EqualTo(ctx.Carrier));Assert.That(SComp<FishingRodComponent>(ctx.Carrier).FishingLure,Is.Null);
            action=SComp<FishingRodComponent>(ctx.Carrier).ThrowLureActionEntity!.Value;actionIdentity=SComp<ActionComponent>(action);
            Assert.That(actionIdentity.AttachedEntity,Is.EqualTo(d.Avatar));Assert.That(actionIdentity.Enabled,Is.True);
            Assert.That(actionIdentity.UseDelay,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
            netAction=SEntMan.GetNetEntity(action);target=SEntMan.GetNetCoordinates(new EntityCoordinates(d.Grid,new Vector2(11.5f,11.5f)));
            CheckNoAward();CheckLockedOriginal(false,false);
        });
        bool ready=false;
        for(var i=0;i<Pair.SecondsToTicks(5)&&!ready;i++)
        {
            await Server.WaitAssertion(()=>
            {
                Assert.That(owner.AttachedEntity,Is.EqualTo(d.Avatar));Assert.That(hands.GetActiveItem(d.Avatar),Is.EqualTo(ctx.Carrier));
                Assert.That(SComp<FishingRodComponent>(ctx.Carrier).ThrowLureActionEntity,Is.EqualTo(action));Assert.That(SComp<ActionComponent>(action),Is.SameAs(actionIdentity));
                Assert.That(actionIdentity.AttachedEntity,Is.EqualTo(d.Avatar));Assert.That(actionIdentity.Enabled,Is.True);
                ready=actionIdentity.Cooldown?.End is not {} deadline||deadline<=SGameTiming.CurTime;
            });
            if(!ready)await Pair.RunTicksSync(1);
        }
        Assert.That(ready,Is.True); // native original action cooldown; never reset or bypass
        await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(netAction,target)));
        for(var i=0;i<20&&!lure.IsValid();i++)
        {
            await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>
            {
                if(SComp<FishingRodComponent>(ctx.Carrier).FishingLure is not {} actual)return;
                lure=actual;Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);
                var native=SComp<FishingLureComponent>(lure);Assert.That(native.ExternalCycle&&native.Fisher==d.Avatar&&native.FishingRod==ctx.Carrier,Is.True);
                var state=cycle.GetState(d.Avatar);Assert.That(state,Is.Not.Null);Assert.That(state!.Value.Phase,Is.EqualTo(FloatPhase.Cast));nonce=state.Value.Nonce;
            });
        }
        Assert.That(lure.IsValid()&&nonce!=0,Is.True);
        bool settled=false;
        for(var i=0;i<Pair.SecondsToTicks(8)&&!settled;i++)
        {
            await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>
            {
                var state=cycle.GetState(d.Avatar);Assert.That(state,Is.Not.Null);Assert.That(state!.Value.Nonce,Is.EqualTo(nonce));
                Assert.That(state.Value.Phase,Is.EqualTo(FloatPhase.Cast).Or.EqualTo(FloatPhase.Settled));settled=state.Value.Phase==FloatPhase.Settled;
            });
        }
        Assert.That(settled,Is.True);
        await Server.WaitAssertion(()=>
        {
            Assert.That(SEntMan.System<FishingZoneSystem>().TryGetZone(lure,out var zone),Is.True);
            Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID,Is.EqualTo("ArcaneLoneStarCoveFishingWater"));
            var actualDeadline=cycle.GetSettledBiteDeadline(d.Avatar);Assert.That(actualDeadline,Is.Not.Null);biteDeadline=actualDeadline!.Value;Assert.That(biteDeadline,Is.GreaterThan(SGameTiming.CurTime));
            CheckLockedOriginal(false,true);CheckNoAward();Assert.That(power.IsPowered(f.Server),Is.True);
            // Actual receiver only; does not invoke DisconnectAvatar, remove a marker, change time or RNG.
            power.SetPowerDisabled(f.Server,true);
        });
        bool returned=false;
        for(var i=0;i<Pair.SecondsToTicks(12)&&!returned;i++)
        {
            await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>
            {
                var active=cycle.GetState(d.Avatar);
                if(active is {} state){Assert.That(state.Nonce,Is.EqualTo(nonce));Assert.That(state.Phase,Is.EqualTo(FloatPhase.Settled),"Native receiver loss must retire the cast before Nibble.");}
                else if(retiredAt==null){retiredAt=SGameTiming.CurTime;Assert.That(retiredAt.Value,Is.LessThan(biteDeadline),"The native cast retired before its genuine original bite deadline.");}
                returned=owner.AttachedEntity==f.Body&&!power.IsPowered(f.Server)&&active==null&&SEntMan.Deleted(lure)&&
                    projection.TryReadPublicEscrow(ctx.Escrow,out var escrow,out var recovery)&&recovery&&!escrow.Active&&!projection.HasCarrierEvidence(ctx.Carrier);
            });
        }
        Assert.That(returned,Is.True,"Actual power loss must return the original body and retire the original public cast/lease.");Assert.That(retiredAt,Is.Not.Null);
        await Server.WaitAssertion(()=>
        {
            Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));Assert.That(run.ActiveConnections,Is.Empty);
            Assert.That(SComp<NetpodComponent>(f.Pod).Occupant,Is.Null);Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(f.Pod,"netpod-body").ContainedEntities,Is.Empty);
            Assert.That(!projection.HasCarrierEvidence(ctx.Carrier)&&!hands.IsHolding(f.Body,ctx.Carrier),Is.True);
            Assert.That(PaidOnMap(LoneStarLoanerRuntimeComponent.Prototype,f.Map),Is.Empty);Assert.That(PaidOnMap(LoneStarLoanerRuntimeComponent.FittedPrototype,f.Map),Is.Empty);
            Assert.That(owner.AttachedEntity,Is.EqualTo(f.Body));Assert.That(SEntMan.System<SharedMindSystem>().TryGetMind(f.Body,out var mind,out var mc)&&mind==f.Mind&&mc.OwnedEntity==f.Body,Is.True);
            Assert.That(cycle.GetState(d.Avatar),Is.Null);CheckLockedOriginal(true,false);CheckNoAward();
        });
        // Same mapped-exit recovery path from the actual returned, awake native body. Here server
        // is STILL offline when an owner takes off the exact paid permit and reclaims their rod.
        await RecoverAttachedPublicRodOwner(ctx);
        await Server.WaitAssertion(()=>
        {
            Assert.That(power.IsPowered(f.Server),Is.False);Assert.That(hands.IsHolding(f.Body,ctx.Original),Is.True);
            Assert.That(!projection.TryReadPublicEscrow(ctx.Escrow,out _,out _)&&!projection.IsLockedOriginal(ctx.Original),Is.True);
            Assert.That(PaidOnMap(FishingPersonalPermitSystem.RodPass,f.Map),Is.EquivalentTo(new[]{ctx.Permit}));CheckNoAward();
            power.SetPowerDisabled(f.Server,false);
        });
        await WaitPaidBenchPower(f.Server);
        await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Down);
        try{await PaidCustodyWalk(f.Body,f.Grid,(2,1),(1,1));}finally{await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Up);}
        await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,f.Console);await Pair.RunTicksSync(20);await Pair.RunUntilSynced();
        await Client.WaitPost(()=>
        {
            var ui=CEntMan.System<SharedUserInterfaceSystem>();var entity=CEntMan.GetEntity(f.NetConsole);
            Assert.That(ui.TryGetOpenUi(entity,QuantumConsoleUiKey.Key,out _),Is.True);
            ui.ClientSendUiMessage(entity,QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage());
        });
        await Pair.RunTicksSync(32);await Server.WaitAssertion(()=>
        {
            Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));Assert.That(run.DomainMapUid,Is.Null);
            Assert.That(SEntMan.Deleted(d.Map)&&SEntMan.Deleted(ctx.Carrier)&&SEntMan.Deleted(lure),Is.True);
            Assert.That(d.OriginalStock.All(SEntMan.Deleted)&&d.CrateContents.All(SEntMan.Deleted),Is.True);
            Assert.That(hands.IsHolding(f.Body,ctx.Original),Is.True);Assert.That(SEntMan.System<FishingRigSystem>().MatchesFloatRig(ctx.Original,ctx.Gear),Is.True);
            Assert.That(ctx.Parts.Length,Is.EqualTo(5));Assert.That(ctx.Parts.All(uid=>!SEntMan.Deleted(uid)&&SComp<TransformComponent>(uid).ParentUid==ctx.Original),Is.True);
            Assert.That(PaidOnMap("ArcaneFishingRig",f.Map),Is.EquivalentTo(new[]{ctx.Original}));Assert.That(PaidOnMap(FishingPersonalPermitSystem.RodPass,f.Map),Is.EquivalentTo(new[]{ctx.Permit}));
            Assert.That(!projection.TryReadPublicEscrow(ctx.Escrow,out _,out _)&&!projection.IsLockedOriginal(ctx.Original),Is.True);CheckNoAward(false);
            TestContext.WriteLine($"Actual public bound TX harmful pre-Nibble power loss: lure {lure}/{nonce} retired, original body {f.Body}, exact paid rod {ctx.Original}/five parts recovered while offline without carried permit {ctx.Permit}; no fish/NP/score/cache/duplicate, native Stop deleted domain {d.Map}.");
        });
        HashSet<EntityUid> PhysicalFish(){HashSet<EntityUid> result=[];var q=SEntMan.AllEntityQueryEnumerator<FishComponent,TransformComponent>();while(q.MoveNext(out var uid,out _,out var tx))if(tx.MapUid==d.Map&&!SEntMan.IsQueuedForDeletion(uid))result.Add(uid);return result;}
        void CheckNoAward(bool mapLive=true)
        {
            CheckPaidCustodyEconomy(f,ctx.Paid,mapLive?d.Map:null);Assert.That(manager.BuildData(owner,achievement).Progress,Is.EqualTo(achievementBefore));
            Assert.That(gate.Committed,Is.Empty);Assert.That(gate.ObjectiveFish,Is.Empty);Assert.That(gate.PaidAccounts,Is.Empty);
            Assert.That(gate.Pending,Is.Null);Assert.That(gate.Token,Is.Null);Assert.That(gate.Completed||gate.Delivered,Is.False);
            if(mapLive){Assert.That(PhysicalFish(),Is.EquivalentTo(fishBefore));Assert.That(PaidOnMap(PublicTexasProjectionResultSystem.TokenPrototype,d.Map),Is.Empty);Assert.That(PaidOnMap("BitrunningObjectiveCacheStructure",d.Map),Is.Empty);}
        }
        void CheckLockedOriginal(bool recovery,bool active)
        {
            Assert.That(projection.TryReadPublicEscrow(ctx.Escrow,out var row,out var readyForRecovery)&&readyForRecovery==recovery&&row.Generation==ctx.Generation&&row.Rod==ctx.Original&&row.Parts.SequenceEqual(ctx.Parts),Is.True);
            Assert.That(row.Active,Is.EqualTo(active));Assert.That(row.Uncertain,Is.False);Assert.That(row.Landed,Is.Empty);Assert.That(row.Spent,Is.Empty);Assert.That(row.Unspent,Is.Empty);
            Assert.That(projection.IsLockedOriginal(ctx.Original),Is.True);Assert.That(SComp<EntityStorageComponent>(ctx.Escrow).Contents.ContainedEntities,Is.EquivalentTo(new[]{ctx.Original}));
            Assert.That(SComp<TransformComponent>(ctx.Original).ParentUid,Is.EqualTo(ctx.Escrow));Assert.That(SEntMan.System<FishingRigSystem>().MatchesFloatRig(ctx.Original,ctx.Gear),Is.True);
            Assert.That(ctx.Parts.Length,Is.EqualTo(5));Assert.That(ctx.Parts.All(uid=>!SEntMan.Deleted(uid)&&SComp<TransformComponent>(uid).ParentUid==ctx.Original),Is.True);
            Assert.That(PaidOnMap("ArcaneFishingRig",f.Map),Is.EquivalentTo(new[]{ctx.Original}));Assert.That(PaidOnMap("ArcaneFishingRig",d.Map),Is.Empty);
        }
    }

    // Controlled integration-station energy capacity, NOT ordinary WonderBox acquisition.
    // The existing 24 physical hyper APCs supplied the two exact earned TX5 runs (4.8MJ
    // nameplate). The unchanged long primary can naturally require up to 40 further attempts:
    // ~85s each incl normal cast/settle/fight/cooldown + ordinary station/route margin at
    // existing ~5.3kW load gives ~22MJ needed. Extend the SAME established native LV network
    // once before the third boot with 120 actual authored 200kJ APCHyperCapacity units (24MJ).
    // No setter/refill/infinite source, no new round, no account/score change, no energy added
    // after the paid third boot. Harmful one-cast selector never uses this extension.
    private async Task<FundedStation> ExtendPublicTypedFixtureSupply(FundedStation f)
    {
        var maps=SEntMan.System<SharedMapSystem>();var batteries=SEntMan.System<BatterySystem>();
        var stations=SEntMan.System<ServerStationSystem>();var minds=SEntMan.System<SharedMindSystem>();
        var points=SEntMan.System<BitrunningPointsSystem>();var power=SEntMan.System<SharedPowerReceiverSystem>();
        var oldApcs=f.Apcs.ToArray();var oldCables=f.Cables.ToArray();List<EntityUid> apcs=[],cables=[];
        QuantumServerComponent run=null!;BitrunningPointsComponent account=null!;float originalCharge=0;
        await Server.WaitAssertion(()=>
        {
            Assert.That(oldApcs,Has.Length.EqualTo(24));Assert.That(oldCables,Has.Length.EqualTo(29));
            Assert.That(PaidOnMap("APCHyperCapacity",f.Map),Is.EquivalentTo(oldApcs));
            var oldNet=SComp<ApcPowerProviderComponent>(oldApcs[0]).Net;Assert.That(oldNet,Is.Not.Null);
            Assert.That(oldApcs.Concat(oldCables).All(uid=>ReferenceEquals(SComp<ApcPowerProviderComponent>(uid).Net,oldNet)),Is.True);
            Assert.That(oldApcs.Sum(uid=>batteries.GetCharge(uid).MaxCharge),Is.EqualTo(4_800_000f));
            originalCharge=oldApcs.Sum(uid=>batteries.GetCharge(uid).Charge);Assert.That(originalCharge,Is.Positive);
            run=SComp<QuantumServerComponent>(f.Server);Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));Assert.That(run.ActiveConnections,Is.Empty);Assert.That(run.DomainMapUid,Is.Null);
            var original=points.GetPointComp(f.Body)!.Value;Assert.That(original.Owner,Is.EqualTo(f.Card));account=original.Comp!;
            Assert.That(account.Points,Is.EqualTo(f.Balance));Assert.That(run.Points,Is.EqualTo(f.ServerPoints));
            Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(f.Body));Assert.That(minds.TryGetMind(f.Body,out var mind,out var identity)&&mind==f.Mind&&identity.OwnedEntity==f.Body,Is.True);
            Assert.That(stations.GetLargestGrid(f.Station),Is.EqualTo(f.Grid));
            var grid=SComp<MapGridComponent>(f.Grid);var plating=new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var cells=Enumerable.Range(-145,120).Select(x=>(new Vector2i(x,0),plating)).ToList();
            Assert.That(cells.All(cell=>!maps.TryGetTile(grid,cell.Item1,out var old)||old.IsEmpty),Is.True,"Controlled extension occupies only previously empty grid cells.");
            var existing=SEntMan.AllEntityQueryEnumerator<TransformComponent>();
            while(existing.MoveNext(out _,out var tx))
                if(tx.ParentUid==f.Grid)Assert.That(tx.Coordinates.Position.X>=-145f&&tx.Coordinates.Position.X< -25f&&tx.Coordinates.Position.Y>=0f&&tx.Coordinates.Position.Y<1f,Is.False,"No prior physical entity may occupy the new supply row.");
            maps.SetTiles(f.Grid,grid,cells);
            Assert.That(cells.All(cell=>maps.TryGetTileRef(f.Grid,grid,cell.Item1,out var tile)&&tile.GridUid==f.Grid&&tile.GridIndices==cell.Item1&&tile.Tile.TypeId==plating.TypeId&&!tile.Tile.IsEmpty),Is.True,"Every new supply cell must be real plating on the original owned grid before anchoring.");
            for(var x=-145;x<=-26;x++)
            {
                var at=PaidStationCell(f,x,0);
                var cable=SSpawnAtPosition("CableApcExtension",at);var apc=SSpawnAtPosition("APCHyperCapacity",at);
                foreach(var uid in new[]{cable,apc})
                {
                    var tx=SComp<TransformComponent>(uid);Assert.That(tx.Anchored,Is.True);Assert.That(tx.Coordinates,Is.EqualTo(at));Assert.That(tx.GridUid,Is.EqualTo(f.Grid));
                }
                // The native underfloor cable and wallmount APC occupy separate infrastructure
                // layers of this previously empty cell, never two devices of the same kind.
                cables.Add(cable);apcs.Add(apc);
            }
            Assert.That(apcs,Has.Count.EqualTo(120));Assert.That(cables,Has.Count.EqualTo(120));
            Assert.That(apcs.Distinct().Count(),Is.EqualTo(120));Assert.That(cables.Distinct().Count(),Is.EqualTo(120));
            Assert.That(apcs.Intersect(oldApcs),Is.Empty);Assert.That(cables.Intersect(oldCables),Is.Empty);
            Assert.That(apcs.All(uid=>batteries.GetCharge(uid).MaxCharge==200_000f),Is.True);
            // Authored actual starting charge, not SetCharge/Rejuvenate or a hidden supplier.
            Assert.That(apcs.Sum(uid=>batteries.GetCharge(uid).Charge),Is.EqualTo(24_000_000f));
        });
        var extended=f with{Apcs=oldApcs.Concat(apcs).ToArray(),Cables=oldCables.Concat(cables).ToArray()};
        bool connected=false;
        for(var i=0;i<30&&!connected;i++)
        {
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            await Server.WaitAssertion(()=>
            {
                var net=SComp<ApcPowerProviderComponent>(oldApcs[0]).Net;
                connected=net!=null&&extended.Apcs.All(uid=>ReferenceEquals(SComp<ApcPowerProviderComponent>(uid).Net,net)&&ReferenceEquals(SComp<ApcComponent>(uid).Net,net))&&
                    extended.Cables.All(uid=>ReferenceEquals(SComp<ApcPowerProviderComponent>(uid).Net,net))&&
                    new[]{f.Server,f.Console,f.Pod,f.Byteforge,f.Gravity}.All(uid=>power.IsPowered(uid)&&ReferenceEquals(SComp<ApcPowerReceiverComponent>(uid).Provider?.Net,net));
            });
        }
        Assert.That(connected,Is.True,"Every physical source must join the original native APC/LV network within real ticks.");
        await Server.WaitAssertion(()=>
        {
            Assert.That(SComp<QuantumServerComponent>(f.Server),Is.SameAs(run));
            var original=points.GetPointComp(f.Body)!.Value;Assert.That(original.Owner,Is.EqualTo(f.Card));Assert.That(original.Comp,Is.SameAs(account));
            Assert.That(extended.Body,Is.EqualTo(f.Body));Assert.That(extended.Mind,Is.EqualTo(f.Mind));Assert.That(extended.Card,Is.EqualTo(f.Card));
            Assert.That(extended.Server,Is.EqualTo(f.Server));Assert.That(extended.Station,Is.EqualTo(f.Station));
            for(var i=0;i<120;i++)
            {
                var at=PaidStationCell(f,-145+i,0);
                Assert.That(SComp<TransformComponent>(cables[i]).Coordinates,Is.EqualTo(at));Assert.That(SComp<TransformComponent>(apcs[i]).Coordinates,Is.EqualTo(at));
                Assert.That(SComp<TransformComponent>(cables[i]).Anchored&&SComp<TransformComponent>(apcs[i]).Anchored,Is.True);
            }
            CheckPublicTypedFixtureReserve(extended,0);
            TestContext.WriteLine($"Controlled long typed TX supply only: original {oldApcs.Length} physical APCs before third={originalCharge:F0}J; +{apcs.Count} authored finite APCHyperCapacity (24MJ) on same LV; no fee/points/round changed, actual aggregate={extended.Apcs.Sum(uid=>batteries.GetCharge(uid).Charge):F0}J.");
        });
        return extended;
    }

    private void CheckPublicTypedFixtureReserve(FundedStation f,uint paid)
    {
        var batteries=SEntMan.System<BatterySystem>();var power=SEntMan.System<SharedPowerReceiverSystem>();var stations=SEntMan.System<ServerStationSystem>();
        Assert.That(f.Apcs,Has.Length.EqualTo(144));Assert.That(f.Cables,Has.Length.EqualTo(149));
        Assert.That(PaidOnMap("APCHyperCapacity",f.Map),Is.EquivalentTo(f.Apcs));
        var net=SComp<ApcPowerProviderComponent>(f.Apcs[0]).Net;Assert.That(net,Is.Not.Null);
        foreach(var uid in f.Apcs)
        {
            Assert.That(ReferenceEquals(SComp<ApcPowerProviderComponent>(uid).Net,net)&&ReferenceEquals(SComp<ApcComponent>(uid).Net,net),Is.True);
            Assert.That(SComp<TransformComponent>(uid).GridUid,Is.EqualTo(f.Grid));Assert.That(stations.GetOwningStation(uid),Is.EqualTo(f.Station));
        }
        foreach(var uid in f.Cables)Assert.That(ReferenceEquals(SComp<ApcPowerProviderComponent>(uid).Net,net)&&SComp<TransformComponent>(uid).GridUid==f.Grid,Is.True);
        foreach(var uid in new[]{f.Server,f.Console,f.Pod,f.Byteforge,f.Gravity})Assert.That(power.IsPowered(uid)&&ReferenceEquals(SComp<ApcPowerReceiverComponent>(uid).Provider?.Net,net),Is.True);
        var reserve=f.Apcs.Select(uid=>batteries.GetCharge(uid)).ToArray();Assert.That(reserve.Sum(c=>c.MaxCharge),Is.EqualTo(28_800_000f));
        Assert.That(reserve.Sum(c=>c.Charge),Is.GreaterThanOrEqualTo(22_000_000f),"Measured finite station reserve before the third paid boot must cover the existing bounded route, not a refill during play.");
        CheckPaidCustodyEconomy(f,paid);
        Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(f.Body));Assert.That(SComp<QuantumServerComponent>(f.Server).State,Is.EqualTo(BitrunningServerState.Ready));
        Assert.That(SComp<QuantumServerComponent>(f.Server).ActiveConnections,Is.Empty);
        TestContext.WriteLine($"Actual pre-third-boot finite supply check: {reserve.Length} physical original APC IDs / {reserve.Sum(c=>c.Charge):F0}J/{reserve.Sum(c=>c.MaxCharge):F0}J; no further source additions after deployment.");
    }

    private async Task<PublicRodOwnerRun> SetupPublicRodOwner(bool longRunSupply=false)
    {
        // EnsureCVar is single-use per test method. Keep the actual Enabled attribute
        // on both selectors; use the existing typed, automatically restored GameTest
        // override for both exclusions before EarnTwoTexasRuns starts the genuine round.
        await OverrideCVar(Side.Server,ArcaneCVars.AchievementsExcludedPresets,"");
        await OverrideCVar(Side.Server,ArcaneCVars.AchievementsExcludedMaps,"");
        await Server.WaitAssertion(()=>
        {
            var cfg=Server.ResolveDependency<IConfigurationManager>();
            Assert.That(cfg.GetCVar(ArcaneCVars.AchievementsEnabled),Is.True);
            Assert.That(cfg.GetCVar(ArcaneCVars.AchievementsExcludedPresets),Is.Empty);
            Assert.That(cfg.GetCVar(ArcaneCVars.AchievementsExcludedMaps),Is.Empty);
        });
        const uint paid=100;
        var f=await EarnTwoTexasRuns(); // native TX5+TX5, mapped exit, cooldown, physical cache deliveries
        Assert.That(f.Balance,Is.EqualTo(168u));
        await Server.WaitAssertion(()=>
        {
            var roles=SEntMan.System<SharedRoleSystem>();if(!roles.MindHasRole<JobRoleComponent>(f.Mind))roles.MindAddJobRole(f.Mind,silent:true,jobPrototype:"Passenger");
            Assert.That(SEntMan.System<AchievementSystem>().CanProgress(f.Body,out var eligible)&&ReferenceEquals(eligible,ServerSession),Is.True);
        });
        var permits=SEntMan.System<FishingPersonalPermitSystem>();var projection=SEntMan.System<PrivateStationFloatProjectionSystem>();
        var results=SEntMan.System<PublicTexasProjectionResultSystem>();var hands=SEntMan.System<SharedHandsSystem>();var inventory=SEntMan.System<InventorySystem>();
        var storage=SEntMan.System<EntityStorageSystem>();var links=SEntMan.System<SharedDeviceLinkSystem>();var points=SEntMan.System<BitrunningPointsSystem>();
        var ui=SEntMan.System<SharedUserInterfaceSystem>();
        await Client.WaitPost(()=>{Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(CEntMan.GetEntity(f.NetConsole),QuantumConsoleUiKey.Key,out var panel),Is.True);panel!.Close();});
        await Pair.RunTicksSync(3);
        // Close the actual funding console first; a legitimate LV topology rebuild must not
        // hide the previous native UI close proof by momentarily removing its power.
        if(longRunSupply)f=await ExtendPublicTypedFixtureSupply(f);
        var (bench,original,parts,gear,sourceHand)=await MakeProjectedRod(f); // six actual paid print UIDs and same actual assembled physical rig
        EntityUid vendor=default,escrow=default,permit=default,carrier=default,south=default;NetEntity netVendor=default;Guid generation=default;
        EntityStorageComponent escrowStorage=null!;BitrunningPointsComponent balance=null!;ShopVendorComponent vendorIdentity=null!;
        ConstructionComponent escrowConstruction=null!;TransformComponent escrowTransform=null!;
        await Server.WaitAssertion(()=>
        {
            var pack=SProtoMan.Index<ShopInventoryPrototype>(PrivateStationFloatProjectionSystem.PublicVendorPack);
            Assert.That(pack.Listings,Has.Count.EqualTo(23));Assert.That(pack.Listings.Take(22).All(x=>!x.ManagedPurchase),Is.True);
            Assert.That(pack.Listings[22].Id.Id,Is.EqualTo(FishingPersonalPermitSystem.RodPass));Assert.That(pack.Listings[22].Cost,Is.EqualTo(paid));Assert.That(pack.Listings[22].ManagedPurchase,Is.True);
            var native=points.GetPointComp(f.Body)!.Value;Assert.That(native.Owner,Is.EqualTo(f.Card));balance=native.Comp!;Assert.That(balance.Points,Is.EqualTo(f.Balance));
            Assert.That(hands.GetActiveItem(f.Body),Is.EqualTo(original));Assert.That(SComp<QuantumServerComponent>(f.Server).State,Is.EqualTo(BitrunningServerState.Ready));
            SSpawnAtPosition("CableApcExtension",PaidStationCell(f,0,1));vendor=SSpawnAtPosition(PrivateStationFloatProjectionSystem.PublicVendorPrototype,PaidStationCell(f,0,1));
            vendorIdentity=SComp<ShopVendorComponent>(vendor);netVendor=SEntMan.GetNetEntity(vendor);
            escrow=SSpawnAtPosition(PrivateStationFloatProjectionSystem.PublicEscrowPrototype,PaidStationCell(f,3,2));escrowStorage=SComp<EntityStorageComponent>(escrow);
            escrowConstruction=SComp<ConstructionComponent>(escrow);escrowTransform=SComp<TransformComponent>(escrow);
            CheckOriginalPrebuiltEscrow();
            Assert.That(escrowStorage.Contents.ContainedEntities,Is.Empty);Assert.That(escrowStorage.Open,Is.False);
            Assert.That(PaidOnMap(FishingPersonalPermitSystem.RodPass,f.Map),Is.Empty);Assert.That(PaidOnMap(FishingPersonalPermitSystem.BaitPass,f.Map),Is.Empty);
            Assert.That(projection.TryReadPublicVenue(escrow,out _),Is.False,"An unlinked station locker is not a sale venue.");
        });
        await WaitPaidBenchPower(vendor);
        await OpenVendor(false);await CloseVendor(); // actual base vendor, unsupported venue, no extra managed row
        await Walk(f.Body,f.Grid,(2,1),(3,1));
        await Server.WaitAssertion(()=>
        {
            // The authored construction graph's done-node startup has already anchored
            // this prebuilt fixture; TryAnchor correctly refuses a second anchor.
            CheckOriginalPrebuiltEscrow();
            Assert.That(projection.TryReadPublicVenue(escrow,out _),Is.False,"The same anchored but unlinked locker must still be unavailable before native linking.");
            Assert.That(links.ToggleLink(f.Body,escrow,f.Pod,PrivateStationFloatProjectionSystem.PublicEscrowSource,PrivateStationFloatProjectionSystem.PublicEscrowSink),Is.True);
            Assert.That(projection.TryReadPublicVenue(escrow,out var venue)&&venue.Pod==f.Pod&&venue.Server==f.Server&&venue.Bench==bench&&venue.Forge==f.Byteforge,Is.True);
        });
        await Walk(f.Body,f.Grid,(2,1),(1,1));
        await OpenVendor(true);
        await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(CEntMan.GetEntity(netVendor),VendingMachineUiKey.Key,new ShopVendorPurchaseMessage(22)));
        await Pair.RunTicksSync(8);await Server.WaitAssertion(()=>{Assert.That(balance.Points,Is.EqualTo(f.Balance));Assert.That(PaidOnMap(FishingPersonalPermitSystem.RodPass,f.Map),Is.Empty);});
        await ClickActualManagedRow();
        bool bought=false;
        for(var i=0;i<30&&!bought;i++)
        {await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>{var issued=PaidOnMap(FishingPersonalPermitSystem.RodPass,f.Map);Assert.That(issued.Count,Is.LessThanOrEqualTo(1));bought=issued.Count==1&&balance.Points==f.Balance-paid;if(bought)permit=issued.Single();});}
        Assert.That(bought,Is.True);await CloseVendor();
        await Server.WaitAssertion(()=>{Assert.That(balance.Points,Is.EqualTo(68u));Assert.That(points.GetPointComp(f.Body)?.Owner,Is.EqualTo(f.Card));Assert.That(vendorIdentity.Ejecting,Is.Null);Assert.That(PaidOnMap(FishingPersonalPermitSystem.BaitPass,f.Map),Is.Empty);});
        await SwapHands(); // use actual other empty hand to pick up the paid physical permit
        await PaidCustodyPress(f.Body,EngineKeyFunctions.Use,permit);
        await Server.WaitAssertion(()=>
        {
            Assert.That(hands.IsHolding(f.Body,permit)&&hands.IsHolding(f.Body,original),Is.True);
            Assert.That(inventory.TryEquip(f.Body,permit,"pocket1"),Is.True);
            Assert.That(permits.TryCaptureAdmissionPermit(f.Body,FishingPersonalPermitKind.Rod,out var proof)&&proof.Receipt.Permit==permit&&proof.Receipt.PublicRod&&proof.Receipt.PaidCost==paid,Is.True);
            Assert.That(permits.TryReadPersonalPermit(f.Body,FishingPersonalPermitKind.Bait,out _),Is.False);
            Assert.That(hands.IsHolding(f.Body,original),Is.True);
        });
        await SwapHands();await Server.WaitAssertion(()=>Assert.That(hands.GetActiveItem(f.Body),Is.EqualTo(original)));
        if(longRunSupply)await Server.WaitAssertion(()=>CheckPublicTypedFixtureReserve(f,paid));
        var domain=await EnterPaidCustodyTexas(f,paid,afterBoot:(map,grid)=>
        {
            Assert.That(results.IsCanonicalRunBound(f.Server,SComp<QuantumServerComponent>(f.Server)),Is.True);
            var rods=PaidOnMap(LoneStarLoanerRuntimeComponent.Prototype,map);Assert.That(rods,Has.Count.EqualTo(6));
            carrier=rods.OrderBy(uid=>Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(6.5f,21.5f))).ThenBy(uid=>uid.Id).First();
            south=PaidOnMap("WoodDoor",map).Single(x=>SComp<TransformComponent>(x).Coordinates==new EntityCoordinates(grid,new Vector2(6.5f,18.5f)));
        },afterBodyInsertion:()=>
        {
            Assert.That(projection.TryReadPublicEscrow(escrow,out var pending,out var recovery)&&!recovery&&pending.Generation==generation&&pending.Avatar==default,Is.True);
            Assert.That(escrowStorage.Contents.ContainedEntities,Is.EquivalentTo(new[]{original}));
        },afterAdmission:avatar=>
        {
            Assert.That(projection.RequiresPersonalProjection(avatar),Is.True);Assert.That(projection.HasCarrierEvidence(carrier),Is.False);
            Assert.That(projection.TryReadPublicEscrow(escrow,out var live,out var recovery)&&!recovery&&live.Generation==generation&&live.Avatar==avatar,Is.True);
            Assert.That(escrowStorage.Contents.ContainedEntities,Is.EquivalentTo(new[]{original}));
        },beforePod:async()=>
        {
            await Walk(f.Body,f.Grid,(2,1),(3,1));
            await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,escrow);
            await ExecutePublicVerb(f.Body,escrow,"fishing-public-rod-escrow-prepare");
            await Server.WaitAssertion(()=>
            {
                Assert.That(projection.TryReadPublicEscrow(escrow,out var pending,out var recovery)&&!recovery&&pending.Rod==original,Is.True);
                generation=pending.Generation;Assert.That(escrowStorage.Open,Is.True);Assert.That(escrowStorage.Contents.ContainedEntities,Is.Empty);
                Assert.That(hands.TryDrop(f.Body,original,SComp<TransformComponent>(escrow).Coordinates,playSound:false),Is.True);
                Assert.That(SComp<TransformComponent>(original).ParentUid,Is.EqualTo(f.Grid));
            });
            await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,escrow);
            await Server.WaitAssertion(()=>
            {
                Assert.That(projection.TryReadPublicEscrow(escrow,out var deposited,out var recovery)&&!recovery&&deposited.Generation==generation&&deposited.Parts.SequenceEqual(parts),Is.True);
                Assert.That(escrowStorage.Open,Is.False);Assert.That(escrowStorage.Contents.ContainedEntities,Is.EquivalentTo(new[]{original}));
                Assert.That(storage.CanOpen(f.Body,escrow,silent:true),Is.False);Assert.That(projection.IsLockedOriginal(original),Is.True);
                Assert.That(hands.IsHolding(f.Body,original),Is.False);
            });
        });
        await Walk(domain.Avatar,domain.Grid,[(6,19),(6,20),(6,21)]);await PaidCustodyPress(domain.Avatar,EngineKeyFunctions.Use,carrier);
        await Server.WaitAssertion(()=>
        {
            Assert.That(hands.IsHolding(domain.Avatar,carrier),Is.True);if(hands.GetActiveItem(domain.Avatar)!=carrier)
            {Assert.That(hands.IsHolding(domain.Avatar,carrier,out var name),Is.True);hands.TrySetActiveHand(domain.Avatar,name);}
            Assert.That(hands.GetActiveItem(domain.Avatar),Is.EqualTo(carrier));Assert.That(projection.TryCapture(domain.Avatar,carrier,out _),Is.False);
            Assert.That(SEntMan.System<AchievementSystem>().CanProgress(domain.Avatar,out var eligible)&&ReferenceEquals(eligible,ServerSession),Is.True);
        });
        await Walk(domain.Avatar,domain.Grid,[(6,20),(6,19)]);await PaidCustodyDoor(domain.Avatar,south,true);await Walk(domain.Avatar,domain.Grid,[(6,18),(6,17)]);await PaidCustodyDoor(domain.Avatar,south,false);
        await Walk(domain.Avatar,domain.Grid,[(6,16),(6,15),(6,14),(6,13),(6,12),(6,11),(7,11)]);
        return new(f,domain,permit,original,parts,gear,escrow,carrier,south,paid,generation);

        void CheckOriginalPrebuiltEscrow()
        {
            Assert.That(SComp<MetaDataComponent>(escrow).EntityPrototype?.ID,Is.EqualTo(PrivateStationFloatProjectionSystem.PublicEscrowPrototype));
            Assert.That(SComp<ConstructionComponent>(escrow),Is.SameAs(escrowConstruction));
            Assert.That(escrowConstruction.Graph.Id,Is.EqualTo("ArcaneFishingPublicRodEscrowConstruction"));Assert.That(escrowConstruction.Node,Is.EqualTo("done"));
            Assert.That(SComp<TransformComponent>(escrow),Is.SameAs(escrowTransform));Assert.That(escrowTransform.Anchored,Is.True);
            Assert.That(escrowTransform.ParentUid,Is.EqualTo(f.Grid));Assert.That(escrowTransform.GridUid,Is.EqualTo(f.Grid));Assert.That(escrowTransform.MapUid,Is.EqualTo(f.Map));
            Assert.That(escrowTransform.Coordinates,Is.EqualTo(PaidStationCell(f,3,2)));Assert.That(SComp<EntityStorageComponent>(escrow),Is.SameAs(escrowStorage));
            Assert.That(links.GetLinkedSinks((escrow,SComp<DeviceLinkSourceComponent>(escrow)),PrivateStationFloatProjectionSystem.PublicEscrowSource),Is.Empty);
        }
        async Task Walk(EntityUid actor,EntityUid grid,params (int X,int Y)[] cells)
        {await PaidCustodyKey(actor,EngineKeyFunctions.Walk,BoundKeyState.Down);try{await PaidCustodyWalk(actor,grid,cells);}finally{await PaidCustodyKey(actor,EngineKeyFunctions.Walk,BoundKeyState.Up);}}
        async Task SwapHands(){await PaidCustodyKey(f.Body,ContentKeyFunctions.SwapHands,BoundKeyState.Down);try{await Pair.RunTicksSync(3);}finally{await PaidCustodyKey(f.Body,ContentKeyFunctions.SwapHands,BoundKeyState.Up);}await Pair.RunTicksSync(3);}
        ShopVendorWindow Window()=>Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<ShopVendorWindow>().Single(w=>w.IsOpen);
        async Task OpenVendor(bool expected)
        {
            await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,vendor);await Pair.RunTicksSync(40);await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(vendor,VendingMachineUiKey.Key,f.Body),Is.True));
            bool ready=false;
            for(var i=0;i<30&&!ready;i++)
            {
                await Pair.RunTicksSync(8);await Pair.RunUntilSynced();await Client.WaitAssertion(()=>
                {
                    var rows=PublicRodDescendants(Window()).OfType<SearchListContainer>().Single().Data.OfType<ShopVendorListingData>().ToArray();
                    Assert.That(rows.Where(row=>row.ManagedQuote==0).Select(row=>row.Index).Order(),Is.EqualTo(Enumerable.Range(0,22)));
                    var managed=rows.Where(x=>x.ManagedQuote!=0).ToArray();ready=expected?managed.Length==1:managed.Length==0;
                    if(expected&&ready){Assert.That(managed[0].Index,Is.EqualTo(22));Assert.That(managed[0].ItemId.Id,Is.EqualTo(FishingPersonalPermitSystem.RodPass));Assert.That(managed[0].Cost,Is.EqualTo(paid));}
                });
            }
            Assert.That(ready,Is.True);
        }
        async Task CloseVendor(){await Client.WaitPost(()=>{Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(CEntMan.GetEntity(netVendor),VendingMachineUiKey.Key,out var panel),Is.True);panel!.Close();});await Pair.RunTicksSync(8);}
        async Task ClickActualManagedRow()
        {
            await Client.WaitAssertion(()=>
            {
                var list=PublicRodDescendants(Window()).OfType<SearchListContainer>().Single();var data=list.Data.OfType<ShopVendorListingData>().Single(x=>x.Index==22);
                list.SearchBar!.SetText(data.Text,invokeEvent:true); // actual native search control, not a row selection or purchase
            });await Pair.RunTicksSync(3);
            ListContainerButton button=null!;ScreenCoordinates point=default;Vector2 rel=default,px=default;
            await Client.WaitAssertion(()=>
            {
                button=PublicRodDescendants(Window()).OfType<ListContainerButton>().Single(x=>x.Data is ShopVendorListingData data&&data.Index==22);
                Assert.That(button.VisibleInTree&&!button.Disabled,Is.True);var manager=Client.ResolveDependency<IUserInterfaceManager>();bool hit=false;
                foreach(var offset in new[]{button.PixelSize/2,new Vector2(3,button.PixelSize.Y/2),new Vector2(button.PixelSize.X-3,button.PixelSize.Y/2)})
                {var pos=new ScreenCoordinates(button.GlobalPixelPosition+offset,button.Window!.Id);if(manager.MouseGetControl(pos)==button){point=pos;hit=true;break;}}
                Assert.That(hit,Is.True);rel=point.Position/button.UIScale-button.GlobalPosition;px=point.Position-button.GlobalPixelPosition;
            });
            await Client.DoGuiEvent(button,new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,BoundKeyState.Down,point,true,rel,px));
            await Client.DoGuiEvent(button,new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,BoundKeyState.Up,point,true,rel,px));await Pair.RunTicksSync(3);
        }
    }
    private static IEnumerable<Control> PublicRodDescendants(Control root)
    {yield return root;foreach(var child in root.Children)foreach(var nested in PublicRodDescendants(child))yield return nested;}
    private async Task ExecutePublicVerb(EntityUid actor,EntityUid target,string loc)
    {
        NetEntity net=default;Verb verb=null!;
        await Server.WaitAssertion(()=>
        {Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(actor));net=SEntMan.GetNetEntity(target);verb=SEntMan.System<SharedVerbSystem>().GetLocalVerbs(target,actor,typeof(InteractionVerb)).Single(v=>v.Text==Loc.GetString(loc));Assert.That(verb.Disabled,Is.False);});
        // Actual native client request resolves the server's currently available matching verb; not a direct helper call.
        await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new ExecuteVerbEvent(net,verb)));await Pair.RunTicksSync(8);
    }
    private async Task ConnectPublicRodOwner(PublicRodOwnerRun ctx)
    {
        await ExecutePublicVerb(ctx.Domain.Avatar,ctx.Carrier,"fishing-public-rod-escrow-connect");
        await Server.WaitAssertion(()=>
        {
            var s=SEntMan.System<PrivateStationFloatProjectionSystem>();Assert.That(s.TryReadPublicEscrow(ctx.Escrow,out var live,out var recovery)&&!recovery&&live.Generation==ctx.Generation&&live.Carrier==ctx.Carrier&&live.Rod==ctx.Original,Is.True);
            Assert.That(s.TryCapture(ctx.Domain.Avatar,ctx.Carrier,out var proof)&&s.IsPublicProjection(proof)&&proof.Gear==ctx.Gear&&proof.Portion==null,Is.True);
        });
    }
    private async Task RecoverPublicRodOwner(PublicRodOwnerRun ctx)
    {
        var d=ctx.Domain;
        await PaidCustodyKey(d.Avatar,EngineKeyFunctions.Walk,BoundKeyState.Down);
        try
        {
            await PaidCustodyWalk(d.Avatar,d.Grid,(6,19),(6,20),(7,20));await PaidCustodyDoor(d.Avatar,d.Divider,true);
            await PaidCustodyWalk(d.Avatar,d.Grid,(8,20),(9,20));await PaidCustodyDoor(d.Avatar,d.Divider,false);await PaidCustodyWalk(d.Avatar,d.Grid,(10,20),(11,20),(11,21));
        }
        finally{await PaidCustodyKey(d.Avatar,EngineKeyFunctions.Walk,BoundKeyState.Up);}
        await RecoverAttachedPublicRodOwner(ctx);
    }

    // Shared exact owner-only recovery after either a genuine mapped exit or a real
    // harmful native receiver disconnect. No dependency on current power or carried pass.
    private async Task RecoverAttachedPublicRodOwner(PublicRodOwnerRun ctx)
    {
        var f=ctx.Funding;var d=ctx.Domain;var projection=SEntMan.System<PrivateStationFloatProjectionSystem>();var hands=SEntMan.System<SharedHandsSystem>();
        bool returned=false;
        for(var i=0;i<Pair.SecondsToTicks(12)&&!returned;i++)
        {
            await Pair.RunTicksSync(1);await Pair.RunUntilSynced();bool server=false,client=false;
            await Server.WaitAssertion(()=>server=ServerSession!.AttachedEntity==f.Body&&SComp<InputMoverComponent>(f.Body).CanMove&&SEntMan.System<ActionBlockerSystem>().CanInteract(f.Body,ctx.Escrow));
            await Client.WaitAssertion(()=>{var body=CEntMan.GetEntity(f.NetBody);client=Client.AttachedEntity==body&&CEntMan.GetComponent<InputMoverComponent>(body).CanMove;});
            returned=server&&client;
        }
        Assert.That(returned,Is.True);
        // Same proven native station post-eject route, no direct placement. Reach the dry
        // locker approach, not merely a now-interactable body at an arbitrary eject pose.
        await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Down);
        try
        {
            var stand=await PaidCustodyPosition(f.Body,f.Grid);
            if(MathF.Abs(stand.Y-1.5f)>.13f){Assert.That(stand.X,Is.EqualTo(3.5f).Within(.22f));await PaidCustodyWalkAxis(f.Body,f.Grid,1.5f,false);}
            await PaidCustodyWalk(f.Body,f.Grid,(3,1));
        }
        finally{await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Up);}
        await Server.WaitAssertion(()=>
        {
            var interaction=SEntMan.System<SharedInteractionSystem>();Assert.That(interaction.InRangeUnobstructed(f.Body,ctx.Escrow)&&interaction.IsAccessible(f.Body,ctx.Escrow),Is.True);
            Assert.That(hands.EnumerateHeld(f.Body),Is.Empty);
        });
        uint beforeClaim=0;int serverBefore=0,forgeBefore=0;
        await Server.WaitAssertion(()=>
        {
            Assert.That(projection.TryReadPublicEscrow(ctx.Escrow,out var ready,out var recovery)&&recovery&&ready.Generation==ctx.Generation&&ready.Rod==ctx.Original&&ready.Parts.SequenceEqual(ctx.Parts),Is.True);
            Assert.That(SComp<EntityStorageComponent>(ctx.Escrow).Contents.ContainedEntities,Is.EquivalentTo(new[]{ctx.Original}));Assert.That(SEntMan.System<EntityStorageSystem>().CanOpen(f.Body,ctx.Escrow,silent:true),Is.False);
            Assert.That(SEntMan.System<SharedMindSystem>().TryGetMind(f.Body,out var mind,out var mindComp)&&mind==f.Mind&&mindComp.OwnedEntity==f.Body,Is.True);
            var account=SEntMan.System<BitrunningPointsSystem>().GetPointComp(f.Body)!.Value;Assert.That(account.Owner,Is.EqualTo(f.Card));beforeClaim=account.Comp!.Points;
            serverBefore=SComp<QuantumServerComponent>(f.Server).Points;forgeBefore=SComp<ByteforgeComponent>(f.Byteforge).VisualPulseSerial;
        });
        // Owner recovery must NOT depend on the paid pass still being carried.
        await Server.WaitAssertion(()=>
        {
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(f.Body,"pocket1",out var removed)&&removed==ctx.Permit,Is.True);
            Assert.That(SEntMan.System<FishingPersonalPermitSystem>().TryReadPersonalPermit(f.Body,FishingPersonalPermitKind.Rod,out _),Is.False);
        });
        await ExecutePublicVerb(f.Body,ctx.Escrow,"fishing-public-rod-escrow-recover");
        await Server.WaitAssertion(()=>
        {
            Assert.That(hands.IsHolding(f.Body,ctx.Original),Is.True);Assert.That(projection.TryReadPublicEscrow(ctx.Escrow,out _,out _),Is.False);
            Assert.That(SComp<EntityStorageComponent>(ctx.Escrow).Contents.ContainedEntities,Is.Empty);Assert.That(projection.IsLockedOriginal(ctx.Original),Is.False);
            Assert.That(SEntMan.System<FishingRigSystem>().MatchesFloatRig(ctx.Original,ctx.Gear),Is.True);
            Assert.That(ctx.Parts.All(uid=>!SEntMan.Deleted(uid)&&SComp<TransformComponent>(uid).ParentUid==ctx.Original),Is.True);
            Assert.That(PaidOnMap("ArcaneFishingRig",f.Map),Is.EquivalentTo(new[]{ctx.Original}));Assert.That(PaidOnMap("ArcaneFishingRig",d.Map),Is.Empty);
            var account=SEntMan.System<BitrunningPointsSystem>().GetPointComp(f.Body)!.Value;Assert.That(account.Owner,Is.EqualTo(f.Card));Assert.That(account.Comp!.Points,Is.EqualTo(beforeClaim));
            Assert.That(SComp<QuantumServerComponent>(f.Server).Points,Is.EqualTo(serverBefore));Assert.That(SComp<ByteforgeComponent>(f.Byteforge).VisualPulseSerial,Is.EqualTo(forgeBefore));
        });
    }
}
