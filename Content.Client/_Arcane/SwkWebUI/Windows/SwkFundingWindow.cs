using System.Linq;
using System.Numerics;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkFundingWindow : SwkWindow
{
    private readonly IConfigurationManager _cfg = IoCManager.Resolve<IConfigurationManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private EntityUid _station;
    private float _elapsed;
    private int _revision;
    private (ProtoId<CargoAccountPrototype> Id, int Percent)[] _accounts = [];
    private (double Primary, double Lockbox, bool EditPrimary, bool EditLockbox) _cuts;

    public event Action<SetFundingAllocationBuiMessage>? Save;

    public SwkFundingWindow() : base("funding", new Vector2(640, 530), new Vector2(390, 280))
    {
        Title = Loc.GetString("cargo-funding-alloc-console-menu-title");
    }

    public void SetStation(FundingAllocationConsoleBuiState state)
    {
        _station = _entities.GetEntity(state.Station);
        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _elapsed += args.DeltaSeconds;
        if (_elapsed < 0.4f)
            return;
        _elapsed = 0;
        Refresh();
    }

    private void Refresh()
    {
        if (!_entities.TryGetComponent<StationBankAccountComponent>(_station, out var bank))
            return;

        var includePrimary = _cfg.GetCVar(CCVars.AllowPrimaryAccountAllocation);
        var cuts = (bank.PrimaryCut, bank.LockboxCut, _cfg.GetCVar(CCVars.AllowPrimaryCutAdjustment),
            _cfg.GetCVar(CCVars.LockboxCutEnabled));
        var accounts = bank.Accounts.Keys.Where(id => includePrimary || id != bank.PrimaryAccount)
            .OrderBy(id => id).Select(id => (id, (int) Math.Round(bank.RevenueDistribution[id] * 100))).ToArray();
        if (!_accounts.SequenceEqual(accounts) || _cuts != cuts)
            _revision++;
        _accounts = accounts;
        _cuts = cuts;

        static string Label(string suffix) => Loc.GetString("cargo-funding-alloc-console-label-" + suffix)
            .Replace("[bold]", "").Replace("[/bold]", "").Trim();

        var w = new SwkJsonWriter().StartObject().Prop("type", "state").Prop("view", "funding")
            .Property("data").StartObject().Prop("revision", _revision)
            .Prop("help", _cuts.EditPrimary ? Label("help-adjustible") :
                Loc.GetString("cargo-funding-alloc-console-label-help-non-adjustible", ("percent", (int) (bank.PrimaryCut * 100))))
            .Prop("save", Loc.GetString("cargo-funding-alloc-console-button-save"))
            .Prop("primaryLabel", Label("primary-cut")).Prop("lockboxLabel", Label("lockbox-cut"))
            .Prop("account", Label("account")).Prop("code", Label("code")).Prop("balance", Label("balance"))
            .Prop("cut", Label("cut"))
            .Prop("editPrimary", _cuts.EditPrimary).Prop("editLockbox", _cuts.EditLockbox)
            .Prop("primary", (int) Math.Round(_cuts.Primary * 100))
            .Prop("lockbox", 100 - (int) Math.Round(_cuts.Lockbox * 100))
            .Property("accounts").StartArray();
        foreach (var (id, percent) in _accounts)
        {
            var proto = _prototypes.Index(id);
            w.StartObject().Prop("id", id.Id).Prop("name", Loc.GetString(proto.Name))
                .Prop("code", Loc.GetString(proto.Code)).Prop("color", proto.Color.ToHex())
                .Prop("balance", Loc.GetString("cargo-console-menu-points-amount", ("amount", bank.Accounts[id])))
                .Prop("percent", percent).EndObject();
        }
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || action != "save")
            return;
        Refresh();
        if (payload.GetInt("revision", -1) != _revision || payload.Get("values")?.ArrayValue is not { } values ||
            values.Count != _accounts.Length)
            return;
        var primary = payload.GetInt("primary", -1);
        var lockbox = payload.GetInt("lockbox", -1);
        if (primary is < 0 or > 100 || lockbox is < 0 or > 100)
            return;
        var percents = new Dictionary<ProtoId<CargoAccountPrototype>, int>();
        for (var i = 0; i < _accounts.Length; i++)
        {
            var number = values[i].NumberValue;
            if (values[i].Kind != SwkJsonKind.Number || number is < 0 or > 100 || number != (int) number)
                return;
            percents.Add(_accounts[i].Id, (int) number);
        }
        if (percents.Values.Sum() == 100)
            Save?.Invoke(new SetFundingAllocationBuiMessage(percents, _cuts.EditPrimary ? primary / 100d : _cuts.Primary,
                _cuts.EditLockbox ? (100 - lockbox) / 100d : _cuts.Lockbox));
    }
}
