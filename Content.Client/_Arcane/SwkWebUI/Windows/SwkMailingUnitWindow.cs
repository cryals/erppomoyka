using System.Numerics;
using Content.Shared.Disposal.Components;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkMailingUnitWindow : SwkWindow
{
    [Dependency] private IGameTiming _timing = default!;

    private string _unitTag = string.Empty;
    private string _currentTarget = string.Empty;
    private readonly List<string> _targets = new();
    private bool _powered;
    private bool _engaged;
    private string _stateText = string.Empty;
    private TimeSpan _fullPressure;
    private float _pressurePerSecond = 0.05f;
    private float _lastSentPressure = -1f;
    private float _pollAccum;

    public event Action<DisposalUnitUiButton>? OnButtonPressed;
    public event Action<string>? OnTargetSelected;

    public SwkMailingUnitWindow() : base("mailing_unit", new Vector2(460, 440), new Vector2(400, 370))
    {
        IoCManager.InjectDependencies(this);
    }

    public void UpdateMailing(
        string title,
        string unitTag,
        string currentTarget,
        IEnumerable<string> targets,
        bool powered,
        bool engaged,
        DisposalsPressureState disposalState,
        TimeSpan fullPressure,
        float pressurePerSecond)
    {
        Title = title;
        _unitTag = unitTag;
        _currentTarget = currentTarget;
        _targets.Clear();
        _targets.AddRange(targets);
        _powered = powered;
        _engaged = engaged;
        _stateText = Loc.GetString($"disposal-unit-state-{disposalState}");
        _fullPressure = fullPressure;
        _pressurePerSecond = pressurePerSecond;
        PushState();
    }

    private float ComputePressure()
    {
        var raw = 1.0 - (_fullPressure.TotalSeconds - _timing.CurTime.TotalSeconds) * _pressurePerSecond;
        return Math.Clamp((float) raw, 0f, 1f);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _pollAccum += args.DeltaSeconds;
        if (_pollAccum < 0.1f)
            return;

        _pollAccum = 0f;
        var p = MathF.Round(ComputePressure(), 2);
        if (MathF.Abs(p - _lastSentPressure) >= 0.01f)
            PushState();
    }

    private void PushState()
    {
        var p = MathF.Round(ComputePressure(), 2);
        _lastSentPressure = p;

        var w = new SwkJsonWriter(1024);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "mailing_unit")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("unitTag", _unitTag)
                .Prop("currentTarget", _currentTarget)
                .Prop("powered", _powered)
                .Prop("engaged", _engaged)
                .Prop("stateText", _stateText)
                .Prop("pressure", p)
                .Property("targets").StartArray();

        foreach (var t in _targets)
            w.String(t);

        w.EndArray()
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "power":
                OnButtonPressed?.Invoke(DisposalUnitUiButton.Power);
                break;
            case "engage":
                OnButtonPressed?.Invoke(DisposalUnitUiButton.Engage);
                break;
            case "eject":
                OnButtonPressed?.Invoke(DisposalUnitUiButton.Eject);
                break;
            case "selectTarget":
            {
                var target = payload.GetString("target", string.Empty);
                if (!string.IsNullOrEmpty(target))
                    OnTargetSelected?.Invoke(target);
                break;
            }
        }
    }
}
