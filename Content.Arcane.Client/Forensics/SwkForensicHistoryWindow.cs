using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.Forensics;
using Content.Client._Arcane.SwkWebUI;
using Content.Client.Localizations;
using Content.Shared.Guidebook;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Forensics;

public sealed class SwkForensicHistoryWindow : SwkWindow
{
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly HashSet<string> _icons = [];
    private ForensicHistoryView? _history;
    private int _pending;
    private bool _recovering;
    private bool _unconfirmed;
    private float _remaining;
    private bool Ready => _pending == 0 && !_unconfirmed;

    public event Action<ForensicHistoryCommand>? Command;

    public SwkForensicHistoryWindow() : base("forensic_history", new Vector2(760, 570), new Vector2(385, 375))
    {
        Title = Loc.GetString("arcane-forensic-scanner-title");
        HelpGuidebookIds = new List<ProtoId<GuideEntryPrototype>> { new("ArcaneForensicEquipmentGuide") };
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += CultureChanged;
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= CultureChanged;
        _pending = 0;
        base.ExitedTree();
    }

    private void CultureChanged(CultureInfo before, CultureInfo after) => Refresh();

    internal void UpdateHistory(ForensicHistoryView history)
    {
        if (history.SelectionRequest != 0)
        {
            if (_pending != history.SelectionRequest)
                return;
            _pending = 0;
            _unconfirmed = false;
        }
        _history = history;
        Refresh();
    }

    internal void SelectionRejected(int request)
    {
        if (_pending == 0 || request != _pending)
            return;
        _pending = 0;
        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_pending == 0 || (_remaining -= args.DeltaSeconds) > 0)
            return;

        _unconfirmed = true;
        if (_recovering)
        {
            // Let the player retry while blocking print and compare until a matching snapshot arrives.
            _pending = 0;
            Refresh();
        }
        else
            Request(0);
    }

    private void Request(int entry)
    {
        _recovering = entry == 0;
        _pending = ArcaneForensicHistoryWindow.NextRequest();
        _remaining = ArcaneForensicHistoryWindow.SelectionTimeout;
        Refresh();
        Command?.Invoke(new ForensicHistoryCommand(ForensicHistoryAction.Select, entry, selectionRequest: _pending));
    }

    private string? Icon(string? id)
    {
        if (id != null && _icons.Add(id))
            Host.RequestPrototypeSprite(id);
        return id;
    }

    private void Refresh()
    {
        if (_history is not { } state)
            return;
        var mode = state.Microscope ? "lab" : state.Advanced ? "advanced" : "field";
        var title = Loc.GetString(state.Microscope ? "arcane-forensic-microscope-title" : state.Advanced
            ? "arcane-forensic-advanced-title" : "arcane-forensic-scanner-title");
        if (Title != title)
            Title = title;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "forensic_history").Property("data").StartObject()
            .Prop("version", state.Version)
            .Prop("device", Icon(state.Microscope ? "ArcaneForensicMicroscope"
                : state.Advanced ? "ArcaneAdvancedForensicScanner" : "ForensicScanner"))
            .Prop("mode", Loc.GetString($"arcane-forensic-mode-{mode}"))
            .Prop("help", Loc.GetString($"arcane-forensic-mode-{mode}-help"))
            .Prop("history", Loc.GetString("arcane-forensic-history-heading"))
            .Prop("empty", Loc.GetString("arcane-forensic-history-empty"))
            .Prop("clear", Loc.GetString("arcane-forensic-clear"))
            .Prop("warning", Loc.GetString("arcane-forensic-clear-warning"))
            .Prop("cancel", Loc.GetString("arcane-forensic-cancel"))
            .Prop("confirm", Loc.GetString("arcane-forensic-confirm"))
            .Prop("print", Loc.GetString("arcane-forensic-print-selected"))
            .Prop("compare", Loc.GetString("arcane-forensic-control-compare"))
            .Prop("compareHint", Loc.GetString("arcane-forensic-control-compare-hint"))
            .Prop("showCompare", state.Detail is { Summary.Analyzed: true, Fingerprints.Length: > 0 })
            .Prop("canPrint", Ready && state.Detail?.Summary.Analyzed == true && state.Tray is not { Powered: false })
            .Prop("pending", _pending != 0)
            .Prop("retry", _unconfirmed && _pending == 0 ? Loc.GetString("arcane-forensic-selection-retry") : null)
            .Prop("result", Loc.GetString("arcane-forensic-result-title"))
            .Prop("noResult", Loc.GetString("arcane-forensic-result-empty"))
            .Property("entries").StartArray();

        foreach (var scan in state.Entries)
        {
            writer.StartObject().Prop("id", scan.Id).Prop("name", scan.Subject)
                .Prop("time", Loc.GetString(scan.Analyzed ? "arcane-forensic-history-analysis-time"
                    : "arcane-forensic-history-survey-time", ("time", ForensicReportText.RoundTime(scan.Time))))
                .Prop("hint", Loc.GetString(scan.Analyzed ? "arcane-forensic-history-analysis-tip"
                    : "arcane-forensic-history-survey-tip", ("name", scan.Subject))).EndObject();
        }
        writer.EndArray();
        if (state.Microscope)
        {
            var key = state.Tray switch
            {
                null => "arcane-forensic-tray-sync",
                { Powered: false } => "arcane-forensic-tray-unpowered",
                { Analyzing: true } => "arcane-forensic-tray-reading",
                { Collector: null } => "arcane-forensic-tray-empty",
                { SampleId: 0 } => "arcane-forensic-tray-unused",
                _ => "arcane-forensic-tray-ready",
            };
            writer.Property("tray").StartObject().Prop("status", Loc.GetString(key))
                .Prop("sample", state.Tray?.SampleId ?? 0)
                .Prop("analyze", Loc.GetString("arcane-forensic-analyze"))
                .Prop("enabled", state.CanAnalyze && state.Tray is { SampleId: > 0 });
            if (state.Tray is { Collector: { } kind } tray)
                WriteSource(writer, kind, tray.SampleId);
            writer.EndObject();
        }

        if (state.Detail is { } detail)
            WriteReport(writer, detail);
        PushStateJson(writer.EndObject().EndObject().ToString());
    }

    private void WriteSource(SwkJsonWriter writer, ForensicSourceKind kind, int sampleId)
    {
        var label = Loc.GetString(ForensicReportText.SourceKey(kind));
        writer.Prop("source", sampleId == 0 ? label
            : Loc.GetString("arcane-forensic-sample-name", ("kind", label), ("id", sampleId)))
            .Prop("icon", Icon(ArcaneForensicHistoryWindow.CollectorIcon(kind)));
    }

    private void WriteReport(SwkJsonWriter writer, ForensicHistoryDetail detail)
    {
        var summary = detail.Summary;
        var time = Loc.GetString("forensic-scanner-interface-scan-time", ("time", ForensicReportText.RoundTime(summary.Time)));
        if (summary.CollectedAt is { } collected)
            time += " · " + Loc.GetString("arcane-forensic-collected-at", ("time", ForensicReportText.RoundTime(collected)));
        writer.Property("report").StartObject()
            .Prop("id", summary.Id).Prop("name", summary.Subject).Prop("time", time)
            .Prop("title", Loc.GetString(summary.Analyzed ? "arcane-forensic-report-title" : "arcane-forensic-survey-title"))
            .Prop("package", summary.Package == null ? null : Loc.GetString("arcane-forensic-in-package", ("package", summary.Package)))
            .Prop("origin", summary.OriginId == 0 ? null : Loc.GetString("arcane-forensic-origin-id", ("id", summary.OriginId)))
            .Prop("truncated", summary.Analyzed && summary.Truncated ? Loc.GetString("arcane-forensic-traces-truncated") : null)
            .Prop("survey", summary.Analyzed ? null : Loc.GetString("arcane-forensic-survey-heading"))
            .Prop("hint", summary.Analyzed ? null : Loc.GetString("arcane-forensic-survey-detail"))
            .Prop("empty", Loc.GetString("arcane-forensic-no-traces"));
        WriteSource(writer, summary.Kind, summary.SampleId);
        writer.Property("sections").StartArray();
        Add(ForensicTraceTypes.Fingerprints, "forensic-scanner-interface-fingerprints", "ArcaneFingerprintLift",
            detail.Fingerprints.Select(entry => ForensicReportText.FormatFingerprint(entry, includeFullLookup: true)));
        Add(ForensicTraceTypes.Fibers, "forensic-scanner-interface-fibers", "ArcaneFiberCollector", detail.Fibers);
        Add(ForensicTraceTypes.Dna, "arcane-forensic-blood-dna", "ArcaneBloodSwab", detail.Dna.Select(ForensicReportText.FormatDna));
        Add(ForensicTraceTypes.Residues, "forensic-scanner-interface-residues", "ArcaneFiberCollector", ForensicReportText.ResidueLines(detail));
        writer.EndArray().EndObject();

        void Add(ForensicTraceTypes flag, string key, string icon, IEnumerable<string> values)
        {
            if (summary.Analyzed ? !values.Any() : (summary.Present & flag) == 0)
                return;
            writer.StartObject().Prop("title", Loc.GetString(key)).Prop("icon", Icon(icon)).Property("lines").StartArray();
            if (summary.Analyzed)
            {
                foreach (var item in values)
                    writer.String(item);
            }
            writer.EndArray().EndObject();
        }
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _history is not { } state)
            return;

        var entry = payload.GetInt("id", -1);
        switch (action)
        {
            case "select" when _pending == 0 && (_unconfirmed || state.Detail?.Summary.Id != entry) &&
                               state.Entries.Any(scan => scan.Id == entry):
                Request(entry);
                break;
            case "clear" when state.Entries.Length > 0 && payload.GetInt("version", -1) == state.Version:
                Command?.Invoke(new ForensicHistoryCommand(ForensicHistoryAction.Clear, version: state.Version));
                break;
            case "analyze" when state.CanAnalyze && state.Tray is { SampleId: > 0 } tray && tray.SampleId == entry:
                Command?.Invoke(new ForensicHistoryCommand(ForensicHistoryAction.Analyze, expectedSampleId: entry));
                break;
            case "print" when Ready && state.Detail is { Summary.Analyzed: true } report &&
                              report.Summary.Id == entry && state.Tray is not { Powered: false }:
                Command?.Invoke(new ForensicHistoryCommand(ForensicHistoryAction.Print, entry));
                break;
            case "compare" when Ready && state.Detail is { Summary.Analyzed: true, Fingerprints.Length: > 0 } selected &&
                                selected.Summary.Id == entry:
                Command?.Invoke(new ForensicHistoryCommand(ForensicHistoryAction.CompareControl, entry));
                break;
        }
    }
}
