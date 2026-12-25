using System.Numerics;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Reusable SS14 FancyWindow shell hosting a SPACE-WEB-KIT WebView view with automatic Legacy fallback support.
/// </summary>
public abstract class SwkWindow : FancyWindow
{
    protected readonly SwkWebViewHost Host;
    private bool _fallbackInvoked;

    public event Action? OnFallbackToLegacy;

    protected SwkWindow(string viewName, Vector2 initialSize, Vector2 minSize)
    {
        MinSize = minSize;
        SetSize = initialSize;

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
