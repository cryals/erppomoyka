using Content.Client._Arcane.SwkWebUI;
using Content.Trauma.Shared.Genetics.Console;
using Content.Trauma.Shared.Genetics.Mutations;
using Robust.Shared.Timing;

namespace Content.Trauma.Client._Arcane.Scanners;

public sealed class SwkGeneticsScannerWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private EntityUid _owner;
    private List<SequenceState> _sequences = [];
    private readonly record struct Status(EntityUid? Mob, bool Scanned, bool Busy, bool Printer, bool Ready);
    private Status? _last;
    private int _revision;

    public event Action? Scan;
    public event Action<uint?>? Print;

    public SwkGeneticsScannerWindow() : base("genetics_scanner", new Vector2(704, 470), new Vector2(410, 290))
    {
        Title = Loc.GetString("genetics-scanner-window-title");
    }

    public void SetOwner(EntityUid owner, GeneticsConsoleState? state)
    {
        _owner = owner;
        Refresh(state);
    }

    public void Refresh(GeneticsConsoleState? state)
    {
        _sequences = state?.Sequences ?? [];
        _revision++;
        Push(Read());
    }

    private Status Read()
    {
        if (!_entities.TryGetComponent<GeneticsScannerComponent>(_owner, out var scanner))
            return default;
        var mob = scanner.ScannedMob;
        var scanned = mob is { } uid && _entities.System<ScannedGenomeSystem>().IsScanned(uid);
        var printer = _entities.TryGetComponent<GeneticsPrintoutComponent>(_owner, out var print);
        return new Status(mob, scanned, scanner.Busy, printer, print != null && print.NextPrint <= _timing.CurTime);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var status = Read();
        if (status != _last)
            Push(status);
    }

    private void Push(Status status)
    {
        _last = status;
        var error = status.Mob == null ? "genetics-console-sequencer-no-subject"
            : !status.Scanned ? "genetics-console-sequencer-not-scanned"
            : _sequences.Count == 0 ? "genetics-console-sequencer-no-sequences" : null;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "genetics_scanner").Property("data").StartObject()
            .Prop("revision", _revision)
            .Prop("error", error == null ? null : Loc.GetString(error))
            .Prop("scan", Loc.GetString("genetics-console-scan"))
            .Prop("canScan", status.Mob != null && !status.Scanned && !status.Busy)
            .Prop("busy", status.Busy)
            .Prop("printer", status.Printer)
            .Prop("canPrint", status.Ready && !status.Busy && status.Scanned)
            .Prop("print", Loc.GetString("genetics-console-print-scan"))
            .Prop("printSequence", Loc.GetString("genetics-console-print-sequence"))
            .Prop("heading", Loc.GetString("genetics-console-sequences"))
            .Prop("empty", Loc.GetString("genetics-console-sequencer-no-sequence-selected"))
            .Prop("instability", Loc.GetString("genetics-console-mutation-instability"))
            .Prop("sequenceTitle", Loc.GetString("genetics-console-genome-sequencer"))
            .Property("sequences").StartArray();
        if (error == null)
        {
            var mutations = _entities.System<MutationSystem>().AllMutations;
            foreach (var sequence in _sequences)
            {
                writer.StartObject()
                    .Prop("number", sequence.Number)
                    .Prop("label", Loc.GetString("genetics-console-sequence-text",
                        ("rarity", sequence.Rarity.RarityChar()), ("number", sequence.Number)))
                    .Prop("bases", sequence.Bases);
                if (sequence.Mutation is { } id && _prototypes.TryIndex<EntityPrototype>(id, out var proto) &&
                    mutations.TryGetValue(id, out var mutation))
                {
                    var instability = mutation.Instability;
                    writer.Prop("name", proto.Name).Prop("description", proto.Description)
                        .Prop("instability", instability.ToString());
                }
                else
                {
                    var unknown = Loc.GetString("generic-unknown-title");
                    writer.Prop("name", Loc.GetString("genetics-console-mutation-name-placeholder", ("number", sequence.Number)))
                        .Prop("description", unknown).Prop("instability", unknown);
                }
                writer.EndObject();
            }
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        var current = Read();
        if (!IsOpen || current.Busy || current.Mob == null || _last?.Mob != current.Mob ||
            payload.GetInt("revision", -1) != _revision)
            return;
        if (action == "scan" && !current.Scanned)
            Scan?.Invoke();
        else if (current.Ready && current.Scanned && _sequences.Count > 0)
        {
            if (action == "print")
                Print?.Invoke(null);
            if (action == "printSequence")
            {
                var index = payload.GetInt("index", -1);
                if (index >= 0 && index < _sequences.Count)
                    Print?.Invoke((uint) index);
            }
        }
    }
}
