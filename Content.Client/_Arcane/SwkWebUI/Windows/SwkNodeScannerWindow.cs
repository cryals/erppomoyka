using System.Numerics;
using Content.Shared.NameIdentifier;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Content.Shared.Xenoarchaeology.Equipment.Components;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkNodeScannerWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private EntityUid _owner;
    private TimeSpan _next;
    private TimeSpan _interval;
    private string? _last;

    public SwkNodeScannerWindow() : base("node_scanner", new Vector2(370, 220), new Vector2(310, 170))
    {
        Title = Loc.GetString("node-scan-display-title");
    }

    public void SetOwner(EntityUid owner)
    {
        if (!_entities.TryGetComponent<NodeScannerComponent>(owner, out var scanner))
        {
            Close();
            return;
        }
        _owner = owner;
        _interval = scanner.DisplayDataUpdateInterval;
        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_timing.CurTime >= _next)
            Refresh();
    }

    private void Refresh()
    {
        _next = _timing.CurTime + _interval;
        var state = ArtifactState.None;
        var nodes = new HashSet<string>();
        if (_entities.TryGetComponent<NodeScannerConnectedComponent>(_owner, out var link) &&
            _entities.TryGetComponent<XenoArtifactComponent>(link.AttachedTo, out var artifact))
        {
            var target = link.AttachedTo;
            if (_entities.TryGetComponent<XenoArtifactUnlockingComponent>(target, out var unlocking))
            {
                state = ArtifactState.Unlocking;
                var system = _entities.System<SharedXenoArtifactSystem>();
                foreach (var index in unlocking.TriggeredNodeIndexes)
                {
                    if (system.TryGetNode((target, artifact), index, out var node))
                        nodes.Add((_entities.GetComponentOrNull<NameIdentifierComponent>(node.Value.Owner)?.Identifier ?? 0).ToString("D3"));
                }
            }
            else
                state = artifact.NextUnlockTime > _timing.CurTime ? ArtifactState.Cooldown : ArtifactState.Ready;
        }

        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "node_scanner").Property("data").StartObject()
            .Prop("connection", Loc.GetString(state == ArtifactState.None
                ? "node-scanner-artifact-non-connected" : "node-scanner-artifact-connected"))
            .Prop("ready", state == ArtifactState.Ready)
            .Prop("status", state switch
            {
                ArtifactState.Ready => Loc.GetString("node-scanner-artifact-state-ready"),
                ArtifactState.Cooldown => Loc.GetString("node-scanner-artifact-state-cooldown"),
                ArtifactState.Unlocking => Loc.GetString("node-scanner-artifact-state-unlocking"),
                _ => null,
            })
            .Prop("empty", Loc.GetString("node-scan-no-data"))
            .Property("nodes").StartArray();
        foreach (var id in nodes)
            writer.String(id);
        var json = writer.EndArray().EndObject().EndObject().ToString();
        if (json == _last)
            return;
        _last = json;
        PushStateJson(json);
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
    }
}
