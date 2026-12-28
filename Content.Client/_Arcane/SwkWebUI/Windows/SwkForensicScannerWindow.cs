using System.Linq;
using System.Numerics;
using Content.Shared.Forensics.Components;
using Content.Shared.Forensics.Systems;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkForensicScannerWindow : SwkWindow
{
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private ForensicScannerComponent? _scanner;
    private TimeSpan? _ready;
    private TimeSpan _nextAgeUpdate;

    public event Action? Print;
    public event Action? Clear;

    public SwkForensicScannerWindow() : base("forensic_scanner", new Vector2(414, 510), new Vector2(330, 220))
    {
        Title = Loc.GetString("forensic-scanner-interface-title");
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_scanner is not { } scanner)
            return;
        if (_ready <= _timing.CurTime || _timing.CurTime >= _nextAgeUpdate &&
            (scanner.DNAs.Count > 0 || scanner.SolutionDNAs.Count > 0))
            Refresh(scanner);
    }

    public void Refresh(ForensicScannerComponent scanner)
    {
        _scanner = scanner;
        var now = _timing.CurTime;
        _nextAgeUpdate = now + TimeSpan.FromSeconds(1);
        _ready = scanner.PrintReadyAt > now ? scanner.PrintReadyAt : null;
        var hasData = !string.IsNullOrEmpty(scanner.LastScannedName);
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "forensic_scanner").Property("data").StartObject()
            .Prop("print", Loc.GetString("forensic-scanner-interface-print"))
            .Prop("clear", Loc.GetString("forensic-scanner-interface-clear"))
            .Prop("empty", Loc.GetString("forensic-scanner-interface-no-data"))
            .Prop("name", scanner.LastScannedName)
            .Prop("canClear", hasData && scanner.UseLegacyAnalysis)
            .Prop("canPrint", hasData && scanner.UseLegacyAnalysis && _ready == null)
            .Prop("time", scanner.ScanTime is { } time ? SharedForensicScannerSystem.ScanTimeText(time) : null)
            .Property("sections").StartArray();
        if (hasData)
        {
            Section("forensic-scanner-interface-fingerprints", scanner.Fingerprints);
            Section("forensic-scanner-interface-fibers", scanner.Fibers);
            Section("forensic-scanner-interface-dnas", scanner.DNAs.Union(scanner.SolutionDNAs).Select(item =>
            {
                var age = now - item.Item2;
                return age.TotalMinutes < 1
                    ? Loc.GetString("forensic-scanner-interface-message-below-minute",
                        ("dna", item.Item1), ("time-in-seconds", Math.Max(0, age.Seconds)))
                    : Loc.GetString("forensic-scanner-interface-message-over-minute",
                        ("dna", item.Item1), ("time-in-minutes", (int) age.TotalMinutes));
            }));
            Section("forensic-scanner-interface-residues", scanner.Residues);
        }

        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());

        void Section(string title, IEnumerable<string> values)
        {
            writer.StartObject().Prop("title", Loc.GetString(title)).Property("values").StartArray();
            foreach (var value in values)
                writer.String(value);
            writer.EndArray().EndObject();
        }
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _scanner is not { UseLegacyAnalysis: true } scanner || string.IsNullOrEmpty(scanner.LastScannedName))
            return;

        if (action == "print" && scanner.PrintReadyAt <= _timing.CurTime)
            Print?.Invoke();
        else if (action == "clear")
            Clear?.Invoke();
    }
}
