using System.Numerics;
using Content.Shared.Research;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkDiskConsoleWindow : SwkWindow
{
    private bool _canPrint;
    public event Action? Server;
    public event Action? Print;

    public SwkDiskConsoleWindow() : base("research_disk", new Vector2(420, 250), new Vector2(330, 200))
    {
        Title = Loc.GetString("tech-disk-ui-name");
    }

    public void Refresh(DiskConsoleBoundUserInterfaceState state)
    {
        _canPrint = state.CanPrint;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "research_disk").Property("data").StartObject()
            .Prop("server", Loc.GetString("lathe-menu-server-list"))
            .Prop("total", Loc.GetString("tech-disk-ui-total-label", ("amount", state.ServerPoints)))
            .Prop("cost", Loc.GetString("tech-disk-ui-cost-label", ("amount", state.PointCost)))
            .Prop("print", Loc.GetString("tech-disk-ui-print-button"))
            .Prop("canPrint", _canPrint);
        PushStateJson(writer.EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen)
            return;
        if (action == "serverList")
            Server?.Invoke();
        else if (action == "print" && _canPrint)
            Print?.Invoke();
    }
}
