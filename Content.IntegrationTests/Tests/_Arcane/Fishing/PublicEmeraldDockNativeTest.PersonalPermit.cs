// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Client.UserInterface.Controls;
using Content.Server.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.PDA;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.VendingMachines;
using Content.Trauma.Client.VendingMachines.UI;
using Content.Trauma.Shared.VendingMachines;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

// Source-only native candidate on actual public Junk and its canonical Emerald Funding source.
// Real two free TX5 physical deliveries, normal cooldown, no seeded account or permit price proposal.
// Only the pair-local managed pack uses the existing ordinary snack comparator cost.
// Actual visible native rows and hit-tested GUI click; stale/forged native requests are negative only.
public sealed partial class PublicEmeraldDockNativeTest
{
    [Test]
    public async Task EarnedOriginalAccountClicksTwoDistinctManagedPhysicalPermitsWithoutAdmission()
        => await RunEarnedPersonalPermitPurchase(null);

    // Shared only by explicit private custody rehearsals. Original purchase and negative assertions
    // remain in one live round with the same two genuine Texas catches/deliveries and account.
    private async Task RunEarnedPersonalPermitPurchase(Func<FundedStation,EntityUid,EntityUid,uint,Task>? continuation)
    {
        _lastNativeDirectionReleasedReal=null;
        _nativeDirectionPaceChecks=0;
        uint fixtureCost=0;
        const string fixturePack="TestFishingManagedPermitInventory", fixtureVendor="TestFishingManagedPermitVendor";
        try
        {
            await Server.WaitAssertion(()=>
            {
                var original=SProtoMan.Index<ShopInventoryPrototype>("BitrunningVendorInventory");
                Assert.That(original.Listings.Where(x=>!x.ManagedPurchase).Count(),Is.EqualTo(22));
                Assert.That(original.Listings.Take(22).All(x=>!x.ManagedPurchase),Is.True);
                Assert.That(original.Listings,Has.Count.EqualTo(23));
                Assert.That(original.Listings[22].Id.Id,Is.EqualTo(FishingPersonalPermitSystem.RodPass));
                Assert.That(original.Listings[22].Cost,Is.EqualTo(100u));
                Assert.That(original.Listings[22].ManagedPurchase,Is.True);
                fixtureCost=original.Listings.Single(x=>x.Id.Id=="FoodSnackBoritos").Cost;
                Assert.That(fixtureCost,Is.Positive);
            });
            // Pair-local fixture price is the existing ordinary comparator, NEVER an authored permit price.
            await Pair.LoadPrototypes([$$"""
- type: shopInventory
  id: {{fixturePack}}
  listings:
  - id: ArcaneFishingPersonalRodPass
    cost: {{fixtureCost}}
    managedPurchase: true
  - id: ArcaneFishingPersonalBaitPass
    cost: {{fixtureCost}}
    managedPurchase: true
  - id: FoodSnackBoritos
    cost: {{fixtureCost}}

- type: entity
  id: {{fixtureVendor}}
  parent: VendingMachineBitrunning
  components:
  - type: ShopVendor
    pack: {{fixturePack}}
"""]);
            var funding=await EarnTwoTexasRuns(); // existing exact real physical native TX5+TX5 route
            Assert.That((ulong)funding.Balance,Is.GreaterThanOrEqualTo((ulong)fixtureCost*2));
            var points=SEntMan.System<BitrunningPointsSystem>();
            var permits=SEntMan.System<FishingPersonalPermitSystem>();
            var hands=SEntMan.System<SharedHandsSystem>();
            var interactions=SEntMan.System<SharedInteractionSystem>();
            var inventory=SEntMan.System<InventorySystem>();
            var ui=SEntMan.System<SharedUserInterfaceSystem>();
            var owner=ServerSession!;
            EntityUid vendor=default,rodPass=default,baitPass=default;
            var wornCarrier=funding.Card;
            NetEntity netVendor=default;
            ShopVendorComponent vendorIdentity=null!;
            BitrunningPointsComponent account=null!;
            TimeSpan originalEject=default;
            HashSet<EntityUid> baseline=[];
            // Funding leaves the original body at its actual console with the native BUI open.
            await Client.WaitPost(()=>
            {
                Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(
                    CEntMan.GetEntity(funding.NetConsole),Content.Arcane.Shared.Bitrunning.QuantumConsoleUiKey.Key,out var panel),Is.True);
                panel!.Close();
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(()=>
            {
                Assert.That(owner.AttachedEntity,Is.EqualTo(funding.Body));
                Assert.That(SComp<TransformComponent>(funding.Body).Coordinates.EntityId,Is.EqualTo(funding.Grid));
                Assert.That(hands.EnumerateHeld(funding.Body),Is.Empty);
                var original=points.GetPointComp(funding.Body)!.Value;
                Assert.That(original.Owner,Is.EqualTo(funding.Card)); account=original.Comp!;
                Assert.That(account.Points,Is.EqualTo(funding.Balance));
                Assert.That(SComp<QuantumServerComponent>(funding.Server).State,Is.EqualTo(Content.Arcane.Shared.Bitrunning.BitrunningServerState.Ready));
                // Authored machine and real native APC cable connection, not receiver or account setters.
                var origin=new EntityCoordinates(funding.Grid,new Vector2(.5f,1.5f));
                SSpawnAtPosition("CableApcExtension",origin);
                vendor=SSpawnAtPosition(fixtureVendor,origin);
                vendorIdentity=SComp<ShopVendorComponent>(vendor);originalEject=vendorIdentity.NextEject;
                netVendor=SEntMan.GetNetEntity(vendor);
                Assert.That(vendorIdentity.Pack.Id,Is.EqualTo(fixturePack));
                baseline=Passes();
                Assert.That(baseline,Is.Empty);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Rod,out _),Is.False);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Bait,out _),Is.False);
            });
            bool powered=false;
            for(var i=0;i<30 && !powered;i++)
            {await Pair.RunTicksSync(8);await Server.WaitAssertion(()=>powered=SEntMan.System<PowerReceiverSystem>().IsPowered(vendor));}
            Assert.That(powered,Is.True);
            await OpenVendor(0,1);
            var firstRodQuote=await VisibleRow(0);
            // Old index-only request must never debit even a real funded actor with a visible managed row.
            await SendLegacyIndex(0);
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(()=>{CheckOwner();Assert.That(account.Points,Is.EqualTo(funding.Balance));Assert.That(Passes(),Is.Empty);});

            // Change the real original worn account before purchase. The replacement
            // physical ID has no earned balance; no currency setter or artificial receipt.
            EntityUid alternate=default;
            await Server.WaitAssertion(()=>
            {
                var floor=SComp<TransformComponent>(funding.Body).Coordinates;
                alternate=SSpawnAtPosition("CargoIDCard",floor);
                Assert.That(inventory.TryUnequip(funding.Body,"id",out var removed)&&removed==funding.Card,Is.True);
                Assert.That(inventory.TryEquip(funding.Body,alternate,"id"),Is.True);
                Assert.That(points.GetPointComp(funding.Body)?.Owner,Is.EqualTo(alternate));
                Assert.That(points.GetPointComp(funding.Body)?.Comp?.Points??0u,Is.Zero);
                Assert.That(account.Points,Is.EqualTo(funding.Balance));
            });
            await Replay(firstRodQuote);
            await WaitRows();
            await Server.WaitAssertion(()=>{Assert.That(account.Points,Is.EqualTo(funding.Balance));Assert.That(Passes(),Is.Empty);});
            await Server.WaitAssertion(()=>
            {
                Assert.That(inventory.TryUnequip(funding.Body,"id",out var removed)&&removed==alternate,Is.True);
                Assert.That(inventory.TryEquip(funding.Body,funding.Card,"id"),Is.True);
                CheckOwner();Assert.That(account.Points,Is.EqualTo(funding.Balance));
            });
            await WaitRows(0,1);
            var restoredQuote=await VisibleRow(0);
            Assert.That(restoredQuote.ManagedQuote,Is.Not.EqualTo(firstRodQuote.ManagedQuote));
            await Replay(firstRodQuote);await Pair.RunTicksSync(8);
            await Server.WaitAssertion(()=>{CheckOwner();Assert.That(account.Points,Is.EqualTo(funding.Balance));Assert.That(Passes(),Is.Empty);});
            var paidRodQuote=await ClickManagedRow(0);
            // Real same original floor pass emitted once, paid from real earned ID; no ordinary eject.
            await ObserveBought(1,fixtureCost);
            await Server.WaitAssertion(()=>
            {
                rodPass=Passes().Single();
                Assert.That(SComp<MetaDataComponent>(rodPass).EntityPrototype?.ID,Is.EqualTo(FishingPersonalPermitSystem.RodPass));
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Rod,out _),Is.False,"Paid floor item alone is not carried evidence.");
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Bait,out _),Is.False);
            });
            // Same buyer, exact already used disclosed quote, enough real NP remains:
            // row has disappeared and replay is refused, not a second payment or output.
            await WaitRows(1);
            await Replay(paidRodQuote);await Pair.RunTicksSync(8);
            await Server.WaitAssertion(()=>
            {
                Assert.That(vendorIdentity.Denying,Is.True);
                Assert.That(account.Points,Is.EqualTo(funding.Balance-fixtureCost));
                Assert.That(Passes(),Is.EquivalentTo(new[]{rodPass}));
            });
            await CloseVendor();await TapWorld(EngineKeyFunctions.Use,rodPass);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(funding.Body,rodPass),Is.True);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Rod,out var proof)&&proof==rodPass,Is.True);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Bait,out _),Is.False);
            });
            // Ordinary station wear commonly uses a PDA, not a directly worn bare ID. This is
            // native inventory/slot fixture setup only: the exact real earned account UID is moved
            // into a real PassengerPDA without editing its balance, no new paid ID or force.
            await Server.WaitAssertion(()=>
            {
                var originalFloor=SComp<TransformComponent>(funding.Body).Coordinates;
                var pda=SSpawnAtPosition("PassengerPDA",originalFloor);
                var slots=SEntMan.System<ItemSlotsSystem>();
                Assert.That(slots.TryEject(pda,PdaComponent.PdaIdSlotId,null,out var originalEmptyCard,doAfter:false),Is.True);
                Assert.That(originalEmptyCard,Is.Not.EqualTo(funding.Card));
                Assert.That(inventory.TryUnequip(funding.Body,"id",out var removed),Is.True);
                Assert.That(removed,Is.EqualTo(funding.Card));
                Assert.That(slots.TryInsert(pda,PdaComponent.PdaIdSlotId,funding.Card,null),Is.True);
                Assert.That(inventory.TryEquip(funding.Body,pda,"id"),Is.True);
                wornCarrier=pda;
                Assert.That(SComp<PdaComponent>(pda).ContainedId,Is.EqualTo(funding.Card));
                CheckOwner();Assert.That(account.Points,Is.EqualTo(funding.Balance-fixtureCost));
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Rod,out var proof)&&proof==rodPass,Is.True);
            });
            await Pair.RunTicksSync(3);await Pair.RunUntilSynced();
            await OpenVendor(1);await ClickManagedRow(1);await ObserveBought(2,fixtureCost*2);
            await WaitRows();
            await Server.WaitAssertion(()=>
            {
                baitPass=Passes().Single(x=>x!=rodPass);
                Assert.That(SComp<MetaDataComponent>(baitPass).EntityPrototype?.ID,Is.EqualTo(FishingPersonalPermitSystem.BaitPass));
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Bait,out _),Is.False);
            });
            await CloseVendor();
            // The first pass occupies active hand. Swap to the other real empty hand before pickup.
            bool activeRod=false;
            await Server.WaitAssertion(()=>activeRod=hands.GetActiveItem(funding.Body)==rodPass);
            if(activeRod)await TapWorld(ContentKeyFunctions.SwapHands,null);
            await TapWorld(EngineKeyFunctions.Use,baitPass);
            await Server.WaitAssertion(()=>
            {
                CheckOwner();Assert.That(hands.IsHolding(funding.Body,rodPass)&&hands.IsHolding(funding.Body,baitPass),Is.True);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Rod,out var rp)&&rp==rodPass,Is.True);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Bait,out var bp)&&bp==baitPass,Is.True);
            });
            // Dropping one physical original does not revoke the other or charge again.
            await Server.WaitAssertion(()=>activeRod=hands.GetActiveItem(funding.Body)==rodPass);
            if(!activeRod)await TapWorld(ContentKeyFunctions.SwapHands,null);
            await TapWorld(ContentKeyFunctions.Drop,null);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(funding.Body,rodPass),Is.False);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Rod,out _),Is.False);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Bait,out var bp)&&bp==baitPass,Is.True);
            });
            await TapWorld(EngineKeyFunctions.Use,rodPass);
            await Server.WaitAssertion(()=>
            {
                CheckOwner();Assert.That(Passes(),Is.EquivalentTo(new[]{rodPass,baitPass}));
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Rod,out var rp)&&rp==rodPass,Is.True);
                Assert.That(permits.TryReadPersonalPermit(funding.Body,FishingPersonalPermitKind.Bait,out var bp)&&bp==baitPass,Is.True);
                Assert.That(account.Points,Is.EqualTo(funding.Balance-fixtureCost*2));
                Assert.That(SComp<QuantumServerComponent>(funding.Server).Points,Is.EqualTo(funding.ServerPoints));
                Assert.That(SComp<QuantumServerComponent>(funding.Server).ActiveConnections,Is.Empty);
                Assert.That(vendorIdentity.Ejecting,Is.Null);Assert.That(vendorIdentity.NextEject,Is.EqualTo(originalEject));
            });

            if (continuation != null)
                await continuation(funding,rodPass,baitPass,fixtureCost*2);

            void CheckOwner()
            {
                Assert.That(owner.AttachedEntity,Is.EqualTo(funding.Body));
                Assert.That(inventory.TryGetSlotEntity(funding.Body,"id",out var worn)&&worn==wornCarrier,Is.True);
                if(wornCarrier!=funding.Card)Assert.That(SComp<PdaComponent>(wornCarrier).ContainedId,Is.EqualTo(funding.Card));
                var current=points.GetPointComp(funding.Body)!.Value;
                Assert.That(current.Owner,Is.EqualTo(funding.Card));Assert.That(current.Comp,Is.SameAs(account));
                Assert.That(vendorIdentity.Ejecting,Is.Null);Assert.That(vendorIdentity.NextEject,Is.EqualTo(originalEject));
            }
            HashSet<EntityUid> Passes()
            {
                HashSet<EntityUid> result=[];
                var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
                while(query.MoveNext(out var uid,out var meta,out var transform))
                    if(meta.EntityPrototype?.ID is FishingPersonalPermitSystem.RodPass or FishingPersonalPermitSystem.BaitPass &&
                        transform.MapUid==funding.Map && !SEntMan.IsQueuedForDeletion(uid))result.Add(uid);
                return result;
            }
            async Task ObserveBought(int total,uint paid)
            {
                bool done=false;
                for(var i=0;i<20 && !done;i++)
                {
                    await Pair.RunTicksSync(1);
                    await Server.WaitAssertion(()=>
                    {CheckOwner();Assert.That(Passes().Count,Is.LessThanOrEqualTo(total));done=Passes().Count==total && account.Points==funding.Balance-paid;});
                }
                Assert.That(done,Is.True,"Native managed purchase did not commit exactly one real paid pass.");
            }
            async Task OpenVendor(params int[] managed)
            {
                await TapWorld(ContentKeyFunctions.ActivateItemInWorld,vendor);await Pair.RunTicksSync(20);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {Assert.That(interactions.InRangeUnobstructed(funding.Body,vendor),Is.True);Assert.That(ui.IsUiOpen(vendor,VendingMachineUiKey.Key,funding.Body),Is.True);});
                await WaitRows(managed);
            }
            ShopVendorWindow VendorWindow()=>Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<ShopVendorWindow>().Single(w=>w.IsOpen);
            async Task WaitRows(params int[] managed)
            {
                bool ready=false;
                for(var i=0;i<30 && !ready;i++)
                {
                    await Pair.RunTicksSync(8);await Pair.RunUntilSynced();
                    await Client.WaitAssertion(()=>
                    {
                        var rows=Descendants(VendorWindow()).OfType<SearchListContainer>().Single().Data.OfType<ShopVendorListingData>().ToArray();
                        var ordinary=rows.Single(x=>x.Index==2);
                        Assert.That(ordinary.ItemId.Id,Is.EqualTo("FoodSnackBoritos"));Assert.That(ordinary.ManagedQuote,Is.Zero);
                        ready=rows.Where(x=>x.ManagedQuote!=0).Select(x=>x.Index).Order().SequenceEqual(managed.Order()) && rows.Length==managed.Length+1;
                        if(ready)foreach(var row in rows.Where(x=>x.ManagedQuote!=0))
                        {
                            Assert.That(row.Cost,Is.EqualTo(fixtureCost));Assert.That(row.ManagedBinding,Is.Positive);
                            Assert.That(row.ItemId.Id,Is.EqualTo(row.Index==0?FishingPersonalPermitSystem.RodPass:FishingPersonalPermitSystem.BaitPass));
                        }
                    });
                }
                Assert.That(ready,Is.True,"Actual actor-specific native catalogue did not converge; no direct purchase fallback.");
            }
            async Task<ShopVendorListingData> VisibleRow(int index)
            {
                ShopVendorListingData row=null!;
                await Client.WaitAssertion(()=>
                {
                    row=Descendants(VendorWindow()).OfType<SearchListContainer>().Single().Data.OfType<ShopVendorListingData>().Single(x=>x.Index==index);
                    Assert.That(row.ManagedQuote,Is.Positive);Assert.That(row.ManagedBinding,Is.Positive);
                });return row;
            }
            async Task<ShopVendorListingData> ClickManagedRow(int index)
            {
                ListContainerButton button=null!;ShopVendorListingData row=null!;ScreenCoordinates point=default;Vector2 rel=default,px=default;
                await Client.WaitAssertion(()=>
                {
                    button=Descendants(VendorWindow()).OfType<ListContainerButton>().Single(x=>x.Data is ShopVendorListingData data && data.Index==index);
                    row=(ShopVendorListingData)button.Data;
                    Assert.That(button.VisibleInTree&&!button.Disabled&&row.ManagedQuote!=0&&row.ManagedBinding!=0,Is.True);
                    var manager=Client.ResolveDependency<IUserInterfaceManager>();
                    // Select an actual visible hit-tested position on the native row.
                    // No programmatic list selection, direct handler or purchase fallback.
                    bool found=false;
                    foreach(var offset in new[]{button.PixelSize/2,new Vector2(3,button.PixelSize.Y/2),new Vector2(button.PixelSize.X-3,button.PixelSize.Y/2)})
                    {
                        var hit=new ScreenCoordinates(button.GlobalPixelPosition+offset,button.Window!.Id);
                        if(manager.MouseGetControl(hit)==button){point=hit;found=true;break;}
                    }
                    Assert.That(found,Is.True,"The actual visible managed row must be hit-testable.");
                    rel=point.Position/button.UIScale-button.GlobalPosition;px=point.Position-button.GlobalPixelPosition;
                });
                await Client.DoGuiEvent(button,new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,BoundKeyState.Down,point,true,rel,px));
                await Client.DoGuiEvent(button,new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,BoundKeyState.Up,point,true,rel,px));
                await Pair.RunTicksSync(3);return row;
            }
            async Task CloseVendor()
            {
                await Client.WaitPost(()=>
                {Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(CEntMan.GetEntity(netVendor),VendingMachineUiKey.Key,out var panel),Is.True);panel!.Close();});
                await Pair.RunTicksSync(3);
                await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(vendor,VendingMachineUiKey.Key,funding.Body),Is.False));
            }
            async Task SendLegacyIndex(int index)
            {
                await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                    CEntMan.GetEntity(netVendor),VendingMachineUiKey.Key,new ShopVendorPurchaseMessage(index)));
            }
            async Task Replay(ShopVendorListingData stale)
            {
                await Client.WaitPost(()=>
                {
                    var cVendor=CEntMan.GetEntity(netVendor);var cUi=CEntMan.System<SharedUserInterfaceSystem>();
                    Assert.That(cUi.TryGetOpenUi(cVendor,VendingMachineUiKey.Key,out var panel),Is.True);
                    Assert.That(panel,Is.TypeOf<ShopVendorBoundUserInterface>());
                    cUi.ClientSendUiMessage(cVendor,VendingMachineUiKey.Key,new ShopVendorManagedSelectionMessage(stale.ManagedBinding,stale.Index,stale.ManagedQuote));
                });
            }
            async Task TapWorld(BoundKeyFunction key,EntityUid? target)
            {
                NetEntity? net=null;
                if(target is { } uid)await Server.WaitAssertion(()=>net=SEntMan.GetNetEntity(uid));
                await Pair.RunUntilSynced();
                async Task Input(BoundKeyState state)
                {
                    await Client.WaitPost(()=>
                    {
                        var actor=CEntMan.GetEntity(funding.NetBody);
                        Assert.That(Client.AttachedEntity,Is.EqualTo(actor));
                        var cursor=net is {} id?CEntMan.GetEntity(id):EntityUid.Invalid;
                        var binds=Client.ResolveDependency<IInputManager>();
                        var msg=new ClientFullInputCmdMessage(CGameTiming.CurTick,CGameTiming.TickFraction,binds.NetworkBindMap.KeyFunctionID(key))
                        {State=state,Coordinates=CEntMan.GetComponent<TransformComponent>(net==null?actor:cursor).Coordinates,Uid=cursor,ScreenCoordinates=default};
                        CEntMan.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(Client.Session,key,msg);
                    });
                }
                await Input(BoundKeyState.Down);try{await Pair.RunTicksSync(3);}finally{await Input(BoundKeyState.Up);}await Pair.RunTicksSync(3);
            }
            static IEnumerable<Control> Descendants(Control root)
            {foreach(var child in root.Children){yield return child;foreach(var nested in Descendants(child))yield return nested;}}
        }
        finally
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().ReleaseAllKeys());
            var ticker=SEntMan.System<ServerGameTicker>();
            if(ticker.RunLevel==Content.Shared.GameTicking.GameRunLevel.InRound)await Server.WaitPost(()=>ticker.RestartRound());
        }
    }
}
