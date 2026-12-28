using System.Numerics;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Reusable SS14 FancyWindow shell hosting a SPACE-WEB-KIT WebView view with automatic Legacy fallback support.
/// </summary>
public abstract class SwkWindow : FancyWindow
{
    private static readonly Vector2 SizeFloor = new(310, 160);
    protected readonly SwkWebViewHost Host;
    private readonly Vector2 _minimum;
    private readonly Vector2 _maximum;
    private Control? _windowRoot;
    private bool _fallbackInvoked;

    public event Action? OnFallbackToLegacy;

    protected SwkWindow(string viewName, Vector2 initialSize, Vector2 minSize)
    {
        _minimum = Vector2.Max(minSize, SizeFloor);
        _maximum = Vector2.Max(_minimum, initialSize * 2);
        MinSize = _minimum;
        MaxSize = _maximum;
        SetSize = Vector2.Clamp(initialSize, MinSize, MaxSize);

        Host = new SwkWebViewHost(viewName);
        Host.OnAction += HandleAction;
        Host.OnCloseRequested += Close;
        Host.OnFallbackRequested += HandleFallbackRequested;

        var wrapper = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(3, 0, 3, 3),
        };
        wrapper.AddChild(Host);
        ContentsContainer.AddChild(wrapper);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _windowRoot = Parent;
        if (_windowRoot == null)
            return;

        _windowRoot.OnResized += UpdateBounds;
        UpdateBounds();
    }

    protected override void ExitedTree()
    {
        if (_windowRoot != null)
            _windowRoot.OnResized -= UpdateBounds;

        _windowRoot = null;
        base.ExitedTree();
    }

    private void UpdateBounds()
    {
        // A minimized or not yet arranged root can temporarily report a zero or one pixel size.
        if (_windowRoot == null || _windowRoot.Size.X < SizeFloor.X || _windowRoot.Size.Y < SizeFloor.Y)
            return;

        var available = _windowRoot.Size;
        MaxSize = Vector2.Min(_maximum, available);
        MinSize = Vector2.Min(_minimum, available);
        SetSize = Vector2.Clamp(SetSize, MinSize, MaxSize);
        LayoutContainer.SetPosition(this, Vector2.Clamp(Position, Vector2.Zero, available - SetSize));
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        var origin = Position;
        var opposite = origin + SetSize;
        base.MouseMove(args);

        var bounded = Vector2.Clamp(SetSize, MinSize, MaxSize);
        if (bounded == SetSize)
            return;

        // Dragging a left or top edge also changes Position. Keep the opposite edge fixed at the limit.
        var position = Position;
        if (position.X != origin.X && bounded.X != SetSize.X)
            position.X = opposite.X - bounded.X;
        if (position.Y != origin.Y && bounded.Y != SetSize.Y)
            position.Y = opposite.Y - bounded.Y;

        SetSize = bounded;
        LayoutContainer.SetPosition(this, position);
    }

    protected void PushStateJson(string stateJson)
    {
        Host.SendState(stateJson);
    }

    protected abstract void HandleAction(string action, SwkJsonNode payload);

    private void HandleFallbackRequested(string _)
    {
        if (_fallbackInvoked)
            return;

        _fallbackInvoked = true;
        OnFallbackToLegacy?.Invoke();
    }
}
