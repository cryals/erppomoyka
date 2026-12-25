using System.Numerics;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkTransferAmountWindow : SwkWindow
{
    private int _min = 1;
    private int _max = 100;
    private int _current = 5;

    public event Action<int>? OnApplyAmount;

    public SwkTransferAmountWindow() : base("transfer_amount", new Vector2(410, 235), new Vector2(360, 215))
    {
        Title = Loc.GetString("ui-transfer-amount-title");
    }

    public void SetBounds(int min, int max, int current)
    {
        _min = min;
        _max = Math.Max(_min, max);
        _current = Math.Clamp(current, _min, _max);
        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(256);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "transfer_amount")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("min", _min)
                .Prop("max", _max)
                .Prop("current", _current)
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (action == "apply")
        {
            var val = Math.Clamp(payload.GetInt("amount", _current), _min, _max);
            OnApplyAmount?.Invoke(val);
        }
    }
}
