using Content.Client._Arcane.SwkWebUI.Windows;
using Content.Trauma.Shared.Gateway;
using Robust.Shared.Timing;

namespace Content.Trauma.Client.Gateway.UI;

public sealed class SwkGatewayWindow : SwkDeviceWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private EntityUid _owner;
    private GatewayBoundUserInterfaceState? _state;
    private int _seconds;
    public event Action<NetEntity>? OpenPortal;

    public void SetDestinations(EntityUid owner, GatewayBoundUserInterfaceState state)
    {
        _owner = owner;
        _state = state;
        Refresh(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh(false);
    }

    private void Refresh(bool force)
    {
        if (_state == null || !_entities.TryGetComponent<GatewayComponent>(_owner, out var gateway))
            return;

        var remaining = gateway.NextReady - _timing.CurTime;
        var seconds = Math.Max(0, (int) Math.Ceiling(remaining.TotalSeconds));
        if (!force && seconds == _seconds)
            return;
        _seconds = seconds;

        var owner = _entities.GetNetEntity(_owner);
        var rows = new List<Row>
        {
            new(Loc.GetString("gateway-window-portal-cooldown"), $"{seconds / 60:00}:{seconds % 60:00}"),
        };

        foreach (var destination in _state.Destinations)
        {
            var target = destination.Entity;
            var selected = target == owner || target == _state.Current;
            rows.Add(new Row(destination.Name.ToString(), "",
                new Command(target.Id.ToString(), Loc.GetString("gateway-window-open-portal"),
                    () => OpenPortal?.Invoke(target), seconds > 0 || selected || destination.Portal, selected)));
        }

        ShowRows(Loc.GetString("gateway-window-title"), rows.ToArray(),
            note: rows.Count == 1 ? Loc.GetString("gateway-window-no-destinations") : null,
            progress: 1 - (float) (remaining.TotalSeconds / Math.Max(1, gateway.Cooldown.TotalSeconds)));
    }
}
