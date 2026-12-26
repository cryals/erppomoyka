using System.Numerics;
using Content.Client.Guidebook.Controls;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;

namespace Content.Client.UserInterface.Systems.Guidebook;

public sealed partial class GuidebookUIController
{
    // Do not resize, save over, or reparent the player's regular guide workspace.
    private GuidebookWindow? _stationArticle;
    private Control? _stationReturnFocus;

    // A replacement guide or state teardown is not the player returning to the station.
    private void DismissStationArticle()
    {
        _stationReturnFocus = null;
        _stationArticle?.Close();
    }

    private bool TryOpenSmallStationArticle(Dictionary<ProtoId<GuideEntryPrototype>, GuideEntry> entries,
        ProtoId<GuideEntryPrototype>? selected)
    {
        if (_guideWindow == null || selected is not { } id || id.Id != "ArcaneFishingLoadingRack" ||
            entries.Count != 1 || !entries.TryGetValue(id, out var entry) || entry.Children.Count != 0)
            return false;

        if (_stationArticle is { IsOpen: true } active)
        {
            active.MoveToFront();
            active.FindControl<ScrollContainer>("Scroll").GrabKeyboardFocus();
            return true;
        }

        var root = UIManager.RootControl;
        var parent = UIManager.WindowRoot;
        if (root.UIScale <= 0 || root.Window.RenderTarget.Size.X <= 0 || root.Window.RenderTarget.Size.Y <= 0)
            return false;
        Vector2 Area() => Vector2.Max(Vector2.One, root.Window.RenderTarget.Size / root.UIScale - new Vector2(16));
        // The exact station leaf help is a contextual reader at every viewport size.
        // Its keyboard scroll/close and return focus must not depend on window scale.
        // Ordinary guide requests still use the full saved workspace.

        _stationReturnFocus = UIManager.KeyboardFocused;
        var reader = UIManager.CreateWindow<GuidebookWindow>();
        _stationArticle = reader;
        // A temporary one-entry reader uses the real localised guide parser, not a second copy of the text.
        // Never ConfigureWorkspace/save preferences or move content out of the regular guide window.
        // Use the ordinary List.Add initializer: collection-expression lowering emits sandbox-forbidden CollectionsMarshal.SetCount.
        reader.UpdateGuides(entries, new List<ProtoId<GuideEntryPrototype>> { id }, selected: id);
        reader.FindControl<Control>("WorkspaceToolbar").Visible = false;
        reader.FindControl<Control>("TableOfContents").Visible = false;
        var scroll = reader.FindControl<ScrollContainer>("Scroll");
        var close = reader.FindControl<TextureButton>("CloseButton");
        scroll.CanKeyboardFocus = close.CanKeyboardFocus = true;
        reader.SetSize = new Vector2(720, 520);
        void Keys(GUIBoundKeyEventArgs args)
        {
            var navigation = args.Function;
            var atClose = close.HasKeyboardFocus();
            if (!atClose && !scroll.HasKeyboardFocus())
                return;
            if (navigation == EngineKeyFunctions.GuiTabNavigatePrev || navigation == EngineKeyFunctions.GuiTabNavigateNext ||
                navigation == EngineKeyFunctions.TextTabComplete)
            {
                if (atClose)
                    scroll.GrabKeyboardFocus();
                else
                    close.GrabKeyboardFocus();
            }
            else if (navigation == EngineKeyFunctions.CloseModals || atClose && navigation == EngineKeyFunctions.TextSubmit)
            {
                // Consume before detaching the origin of the native key event.
                args.Handle();
                reader.Close();
                return;
            }
            else if (!atClose && (navigation == EngineKeyFunctions.TextCursorDown || navigation == EngineKeyFunctions.TextCursorUp))
            {
                scroll.VScrollTarget += navigation == EngineKeyFunctions.TextCursorDown ? 40 : -40;
            }
            else
                return;
            args.Handle();
        }
        scroll.OnKeyBindDown += Keys;
        close.OnKeyBindDown += Keys;

        void Fit()
        {
            if (root.UIScale <= 0 || root.Window.RenderTarget.Size.X <= 0 || root.Window.RenderTarget.Size.Y <= 0)
                return; // A minimized native window is not a request for a 1px reader.
            var room = Area();
            reader.MinSize = Vector2.Min(new Vector2(240, 150), room);
            reader.MaxSize = room;
            if (!reader.IsOpen)
                return;
            var fitted = Vector2.Clamp(reader.SetSize, reader.MinSize, room);
            var view = (Vector2) root.Window.RenderTarget.Size / root.UIScale;
            var left = reader.GetValue<float>(LayoutContainer.MarginLeftProperty);
            var top = reader.GetValue<float>(LayoutContainer.MarginTopProperty);
            var position = Vector2.Clamp(new Vector2(left, top), Vector2.Zero, Vector2.Max(Vector2.Zero, view - fitted));
            LayoutContainer.SetMarginLeft(reader, position.X);
            LayoutContainer.SetMarginTop(reader, position.Y);
            LayoutContainer.SetMarginRight(reader, position.X);
            LayoutContainer.SetMarginBottom(reader, position.Y);
        }
        var pending = false;
        void Resized()
        {
            if (pending)
                return;
            pending = true;
            UIManager.DeferAction(() =>
            {
                pending = false;
                if (_stationArticle == reader && reader.IsOpen)
                    Fit();
            });
        }
        _additionalGuideWindows.Add(reader); // Existing state exit closes all temporary windows.
        parent.OnResized += Resized;
        reader.OnClose += () =>
        {
            parent.OnResized -= Resized;
            _additionalGuideWindows.Remove(reader);
            var priorFocus = _stationReturnFocus;
            if (_stationArticle == reader)
            {
                _stationArticle = null;
                _stationReturnFocus = null;
            }
            reader.Dispose();
            if (UIManager.KeyboardFocused == null && priorFocus is { VisibleInTree: true, CanKeyboardFocus: true } &&
                priorFocus is not BaseButton { Disabled: true })
                priorFocus.GrabKeyboardFocus();
        };
        Fit();
        reader.OpenCenteredRight();
        Fit(); // OpenCenteredAt uses a pre-arrange desired size; keep header and scrollbar on screen.
        scroll.GrabKeyboardFocus();
        return true;
    }
}
