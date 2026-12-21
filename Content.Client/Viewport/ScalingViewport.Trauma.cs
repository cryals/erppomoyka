using Content.Trauma.Common.MouseWheel;
using Robust.Client.UserInterface;
using Content.Client.UserInterface.Controls; // Arcane

namespace Content.Client.Viewport;

public sealed partial class ScalingViewport
{
    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);

        if (args.Handled || MathHelper.CloseToPercent(0f, args.Delta.Y))
            return;

        // Arcane-Edit-Start: scrolling bubbles through child stops; only the primary viewport itself can offer world scroll.
        var world = Parent is MainViewport && ReferenceEquals(UserInterfaceManager.MouseGetControl(args.GlobalPixelPosition), this);
        if (_entityManager.SystemOrNull<CommonMouseWheelSystem>()?.HandleMouseWheel(args.Delta, world) == true)
            args.Handle();
        // Arcane-Edit-End
    }
}
