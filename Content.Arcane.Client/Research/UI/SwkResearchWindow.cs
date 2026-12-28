using System.Linq;
using System.Numerics;
using Content.Arcane.Shared.Research.Components;
using Content.Client._Arcane.SwkWebUI;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Client.Research.UI;

public sealed class SwkResearchWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly ILocalizationManager _loc = IoCManager.Resolve<ILocalizationManager>();
    private readonly HashSet<int> _servers = [];
    private readonly HashSet<EntityUid> _captured = [];
    private DestructiveAnalyzerBoundInterfaceState? _analyzer;

    public event Action<int>? OnToggleRequested;
    public event Action? OnServerButtonPressed;
    public event Action? OnPerformPressed;
    public event Action? OnAnalyzePressed;
    public event Action? OnEjectPressed;
    public event Action<string>? OnMethodSelected;

    public SwkResearchWindow() : base("research_machine", new Vector2(620, 550), new Vector2(380, 330))
    {
    }

    private static SwkJsonWriter Begin() => new SwkJsonWriter().StartObject()
        .Prop("type", "state").Prop("view", "research_machine").Property("data").StartObject();

    private void Push(SwkJsonWriter writer) => PushStateJson(writer.EndObject().EndObject().ToString());

    private string PointName(string type) =>
        _loc.TryGetString($"research-point-type-{type.ToLowerInvariant()}", out var localized) ? localized : type;

    private void Sprite(SwkJsonWriter writer, NetEntity? net)
    {
        if (net is not { } entity || !_entities.TryGetEntity(entity, out var uid))
            return;

        var key = $"research-{entity.Id}";
        if (_captured.Add(uid.Value))
            Host.RequestEntitySprite(key, uid.Value);
        writer.Prop("sprite", key);
    }

    public void Refresh(ResearchServerControlBoundInterfaceState state)
    {
        _servers.Clear();
        var writer = Begin()
            .Prop("heading", Loc.GetString("research-server-control-list-title"))
            .Prop("empty", Loc.GetString("research-server-control-empty"))
            .Property("servers").StartArray();
        foreach (var server in state.Servers)
        {
            _servers.Add(server.Id);
            var rates = string.Join(", ", server.PointGeneration.Select(p =>
                PointName(p.Type) + ": " + Loc.GetString("research-server-control-points-per-second", ("amount", p.Amount))));
            var balances = string.Join(", ", server.Balances.Select(p => $"{PointName(p.Type)}: {p.Amount}"));
            var status = Loc.GetString(server.GenerationEnabled
                ? "research-server-control-state-enabled"
                : "research-server-control-state-disabled");
            writer.StartObject()
                .Prop("id", server.Id)
                .Prop("name", $"#{server.Id} {ResearchExperimentUiHelpers.FormatServerName(server.Name)}")
                .Prop("network", Loc.GetString("research-server-control-network", ("network", server.NetworkId)))
                .Prop("authority", server.IsNetworkAuthority
                    ? Loc.GetString("research-server-control-network-authority")
                    : Loc.GetString("research-server-control-network-forwarded", ("authorityId", server.NetworkAuthorityId)))
                .Prop("enabled", server.GenerationEnabled)
                .Prop("status", Loc.GetString("research-server-control-generation",
                    ("state", status), ("total", server.TotalPointsPerSecond)))
                .Prop("rates", Loc.GetString("research-server-control-generation-by-type", ("generation", rates)))
                .Prop("balances", Loc.GetString("research-server-control-balances", ("balances", balances)))
                .Prop("logs", Loc.GetString("research-server-control-logs", ("count", server.LogCount)))
                .Prop("toggle", Loc.GetString(server.GenerationEnabled
                    ? "research-server-control-disable"
                    : "research-server-control-enable"));
            Sprite(writer, server.ServerEntity);
            writer.EndObject();
        }
        Push(writer.EndArray());
    }

    private static string Labeled(string key, string? value) =>
        Loc.GetString("research-machine-common-labeled-value", ("label", Loc.GetString(key)),
            ("value", string.IsNullOrWhiteSpace(value) ? Loc.GetString("research-machine-common-none") : value));

    private static SwkJsonWriter Machine(string? server, string result) => Begin()
        .Prop("server", Loc.GetString("research-machine-common-server-list"))
        .Prop("connection", server == null
            ? Loc.GetString("research-machine-common-server-none")
            : Loc.GetString("research-machine-common-server-current",
                ("name", ResearchExperimentUiHelpers.FormatServerName(server))))
        .Prop("last", Loc.GetString("research-machine-common-last-operation-title"))
        .Prop("result", Labeled("research-machine-common-last-result", result));

    private void Experiments(SwkJsonWriter writer, List<ResearchMachineExperimentUiData> experiments)
    {
        writer.Property("experiments").StartArray();
        foreach (var entry in experiments)
        {
            writer.StartObject()
                .Prop("id", entry.Id).Prop("name", entry.Name).Prop("description", entry.Description)
                .Prop("goal", Loc.GetString("research-machine-experiment-goal", ("goal", entry.Goal)))
                .Prop("progress", entry.Progress).Prop("target", entry.Target)
                .Prop("summary", Loc.GetString("research-machine-experiment-progress",
                    ("objective", entry.Objective), ("progress", entry.Progress), ("target", entry.Target)))
                .EndObject();
        }
        Push(writer.EndArray());
    }

    public void Refresh(ExperiScannerBoundInterfaceState state)
    {
        Experiments(Machine(state.ConnectedServerName, state.LastResult)
            .Prop("heading", Loc.GetString("research-experi-scanner-available-experiments"))
            .Prop("empty", Loc.GetString("research-experi-scanner-no-experiments")), state.Experiments);
    }

    public void Refresh(ExperimentalDestructiveScannerBoundInterfaceState state)
    {
        Experiments(Machine(state.ConnectedServerName, state.LastResult)
            .Prop("item", Labeled("research-machine-experimental-destructive-scanner-status", state.InsertedItem))
            .Prop("perform", Loc.GetString("research-machine-experimental-destructive-scanner-perform"))
            .Prop("heading", Loc.GetString("research-machine-experimental-destructive-scanner-requirements-title"))
            .Prop("empty", Loc.GetString("research-machine-experimental-destructive-scanner-operations-empty")), state.Experiments);
    }

    public void Refresh(DestructiveAnalyzerBoundInterfaceState state)
    {
        _analyzer = state;
        var writer = Machine(state.ConnectedServerName, state.LastResult)
            .Prop("item", Labeled("research-machine-common-last-subject", state.InsertedItem))
            .Prop("subject", Labeled("research-machine-common-last-subject", state.LastSubject))
            .Prop("run", Loc.GetString("research-machine-destructive-run"))
            .Prop("eject", Loc.GetString("research-machine-eject-button"))
            .Prop("canEject", state.InsertedItem != null)
            .Prop("selected", state.SelectedMethod);
        Sprite(writer, state.InsertedItemEntity);
        writer.Property("methods").StartArray();
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        foreach (var method in state.Methods)
        {
            var label = Loc.GetString("research-machine-destructive-method-unknown");
            if (method.StartsWith("reveal:", StringComparison.Ordinal))
            {
                var id = method["reveal:".Length..];
                var name = prototypes.TryIndex<TechnologyPrototype>(id, out var tech) ? Loc.GetString(tech.Name) : id;
                label = Loc.GetString("research-machine-destructive-method-reveal-technology", ("technology", name));
            }
            else if (_loc.TryGetString($"research-machine-destructive-method-{method.ToLowerInvariant()}", out var text))
                label = text;
            writer.StartObject().Prop("value", method).Prop("label", label).EndObject();
        }
        Push(writer.EndArray());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen)
            return;
        switch (action)
        {
            case "toggle" when payload.Get("id") is { Kind: SwkJsonKind.Number }:
                var id = payload.GetInt("id", -1);
                if (_servers.Contains(id))
                    OnToggleRequested?.Invoke(id);
                break;
            case "serverList": OnServerButtonPressed?.Invoke(); break;
            case "perform": OnPerformPressed?.Invoke(); break;
            case "run": OnAnalyzePressed?.Invoke(); break;
            case "eject" when _analyzer?.InsertedItem != null: OnEjectPressed?.Invoke(); break;
            case "method":
                var value = payload.GetString("value");
                if (_analyzer?.Methods.Contains(value) == true)
                    OnMethodSelected?.Invoke(value);
                break;
        }
    }
}
