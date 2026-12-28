using System.Linq;
using System.Numerics;
using Content.Client.Cargo.Systems;
using Content.Shared.Cargo;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo.Prototypes;
using Content.Trauma.Common.Cargo;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkCargoWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly HashSet<string> _icons = [];
    private readonly HashSet<string> _products = [];
    private readonly Dictionary<int, CargoOrderData> _orders = [];
    private readonly Dictionary<string, NetEntity> _destinations = [];
    private readonly Dictionary<string, ProtoId<CargoAccountPrototype>?> _accounts = new();
    private EntityUid _owner;
    private EntityUid _station;
    private string? _catalogue;
    private string? _lastFunds;
    private int _capacity;
    private float _elapsed;
    private int _limit;
    private bool _canApprove;
    private bool _canTransfer;

    public event Action<BoundUserInterfaceMessage>? Send;
    public event Action<NetEntity>? Destination;
    public event Action<CargoOrderData>? Approve;
    public event Action<CargoOrderData>? Cancel;

    public SwkCargoWindow() : base("cargo", new Vector2(882, 606), new Vector2(420, 325))
    {
    }

    private int Price(int cost)
    {
        var ev = new ModifyCargoPriceEvent(cost);
        _entities.EventBus.RaiseLocalEvent(_station, ref ev);
        return ev.Price;
    }

    private static string Label(string suffix) => Loc.GetString("cargo-console-menu-" + suffix);
    private static string Money(int amount) => Loc.GetString("cargo-console-menu-points-amount", ("amount", amount));

    public void ShowConsole(EntityUid owner, EntityUid station, CargoConsoleInterfaceState state, string requester)
    {
        _owner = owner;
        _station = station;
        _capacity = state.Capacity;
        var console = _entities.GetComponent<CargoOrderConsoleComponent>(owner);
        var account = _prototypes.Index(console.Account);
        _canApprove = console.Mode != CargoOrderConsoleMode.SendToPrimary && state.Count < state.Capacity;
        _products.Clear();
        _orders.Clear();
        _destinations.Clear();
        var w = new SwkJsonWriter(8192).StartObject()
            .Prop("requester", requester).Prop("capacity", _capacity)
            .Prop("capacityText", Loc.GetString("cargo-console-menu-order-capacity-number",
                ("count", state.Count), ("capacity", state.Capacity)))
            .Prop("account", Loc.GetString(account.Name)).Prop("code", Loc.GetString(account.Code))
            .Prop("color", account.Color.ToHex())
            .Prop("showRequests", console.Mode != CargoOrderConsoleMode.PrintSlip)
            .Prop("showApprove", console.Mode != CargoOrderConsoleMode.SendToPrimary)
            .Prop("canApprove", _canApprove).Property("labels").StartObject();
        foreach (var key in new[] { "tab-title-orders", "tab-title-funds", "tab-title-destination",
                     "search-bar-placeholder", "populate-categories-all-text", "order-row-button-approve",
                     "order-row-button-cancel", "requests-label", "account-action-select", "account-action-amount",
                     "account-action-button", "toggle-account-lock-button", "account-action-transfer-limit-unlimited-notifier",
                     "no-destinations", "set-destination", "order-capacity-label", "flavor-left", "flavor-right" })
            w.Prop(key, FormattedMessage.FromMarkupPermissive(Label(key)).ToString());
        foreach (var key in new[] { "amount-label", "reason-label", "requester-label", "submit-button" })
            w.Prop(key, Loc.GetString("cargo-console-order-menu-" + key));
        w.EndObject().Property("products").StartArray();
        var allowed = console.AllowedGroups;
        foreach (var id in state.Products)
        {
            if (!_prototypes.Resolve(id, out var item) || !allowed.Contains(item.Group) || !_products.Add(item.ID))
                continue;
            var sprite = "cargo-" + item.ID;
            if (_icons.Add(sprite))
                Host.RequestIcon(sprite, item.Icon);
            w.StartObject().Prop("id", item.ID).Prop("name", item.Name).Prop("sprite", sprite)
                .Prop("description", item.Description).Prop("category", Loc.GetString(item.Category))
                .Prop("price", Money(Price(item.Cost))).EndObject();
        }

        w.EndArray().Property("orders").StartArray();
        foreach (var order in state.Orders)
        {
            if (order.Approved || !_prototypes.Resolve(order.Product, out var product))
                continue;
            _orders[order.OrderId] = order;
            var department = _prototypes.Index(order.Account);
            var who = string.IsNullOrEmpty(order.Requester) ? Label("order-row-alerts-requester-unknown") : order.Requester;
            var reason = string.IsNullOrEmpty(order.Reason) ? Label("order-row-alerts-reason-absent") : order.Reason;
            w.StartObject().Prop("id", order.OrderId).Prop("sprite", "cargo-" + product.ID)
                .Prop("title", Loc.GetString("cargo-console-menu-order-row-title",
                    ("productName", product.Name), ("orderAmount", order.OrderQuantity), ("orderPrice", Price(product.Cost))))
                .Prop("reason", Loc.GetString("cargo-console-menu-order-row-product-description", ("orderReason", reason)))
                .Property("by").StartArray();
            SwkDocumentMarkup.Write(w, FormattedMessage.FromMarkupPermissive(
                Loc.GetString("cargo-console-menu-populate-orders-cargo-order-row-product-name-text",
                    ("orderRequester", who), ("accountColor", department.Color), ("account", Loc.GetString(department.Code)))));
            w.EndArray().EndObject();
        }
        w.EndArray().Property("destinations").StartArray();
        foreach (var (name, destination) in state.Destinations)
        {
            var id = destination.Id.ToString();
            _destinations[id] = destination;
            w.StartObject().Prop("value", id).Prop("label", name).EndObject();
        }
        _catalogue = w.EndArray().EndObject().ToString();
        _lastFunds = null;
        Refresh();
        if (state.Destinations.Count == 1 && console.Destination is { } dest && state.Destinations[0].Item2 != dest)
            Destination?.Invoke(state.Destinations[0].Item2);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _elapsed += args.DeltaSeconds;
        if (_elapsed >= 0.25f)
        {
            _elapsed = 0;
            Refresh();
        }
    }

    private void Refresh()
    {
        if (_catalogue == null || !_entities.TryGetComponent<CargoOrderConsoleComponent>(_owner, out var console) ||
            !_entities.TryGetComponent<StationBankAccountComponent>(_station, out var bank))
            return;

        var balance = _entities.System<CargoSystem>().GetBalanceFromAccount((_station, bank), console.Account);
        _limit = (int) (balance * console.TransferLimit);
        _canTransfer = _timing.CurTime >= console.NextAccountActionTime;
        var w = new SwkJsonWriter().StartObject()
            .Prop("destination", console.Destination?.Id.ToString()).Prop("balance", Money(balance))
            .Prop("limitText", Loc.GetString("cargo-console-menu-account-action-transfer-limit", ("limit", _limit)))
            .Prop("limit", _limit).Prop("canTransfer", _canTransfer).Prop("unbounded", console.TransferUnbounded)
            .Property("accounts").StartArray();
        _accounts.Clear();
        _accounts[""] = null;
        w.StartObject().Prop("value", "").Prop("label", Label("account-action-option-withdraw")).EndObject();
        foreach (var id in bank.Accounts.Keys)
        {
            if (id == console.Account)
                continue;
            _accounts[id.Id] = id;
            w.StartObject().Prop("value", id.Id).Prop("label", Loc.GetString("cargo-console-menu-account-action-option-transfer",
                ("code", Loc.GetString(_prototypes.Index(id).Code)))).EndObject();
        }
        var funds = w.EndArray().EndObject().ToString();
        if (funds == _lastFunds)
            return;
        _lastFunds = funds;
        PushStateJson(new SwkJsonWriter().StartObject().Prop("type", "state").Prop("view", "cargo")
            .Property("data").StartObject().PropRaw("catalogue", _catalogue).PropRaw("funds", funds)
            .EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen)
            return;
        var id = payload.GetString("id");
        var amount = payload.GetInt("amount");
        switch (action)
        {
            case "order" when amount > 0 && amount <= _capacity && _products.Contains(id):
                Send?.Invoke(new CargoConsoleAddOrderMessage(payload.GetString("requester"), payload.GetString("reason"), id, amount));
                break;
            case "approve" when _canApprove && _orders.TryGetValue(payload.GetInt("order", -1), out var order):
                Approve?.Invoke(order);
                break;
            case "cancel" when _orders.TryGetValue(payload.GetInt("order", -1), out var cancel):
                Cancel?.Invoke(cancel);
                break;
            case "destination" when _destinations.TryGetValue(id, out var target):
                Destination?.Invoke(target);
                break;
            case "transfer" when _accounts.TryGetValue(id, out var account):
                Refresh();
                if (_canTransfer && amount > 0 && amount <= _limit)
                    Send?.Invoke(new CargoConsoleWithdrawFundsMessage(account, amount));
                break;
            case "limit":
                Send?.Invoke(new CargoConsoleToggleLimitMessage());
                break;
        }
    }
}
