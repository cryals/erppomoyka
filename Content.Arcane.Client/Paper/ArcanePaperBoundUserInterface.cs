using Content.Arcane.Shared.NoticeBoard;
using Content.Arcane.Shared.Paper;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
using Content.Client.Paper.UI;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Paper;

public sealed class ArcanePaperBoundUserInterface(EntityUid owner, Enum uiKey) : PaperBoundUserInterface(owner, uiKey)
{
    protected override void ConfigureWebPaper(SwkPaperWindow window)
    {
        var locked = EntMan.System<SharedNoticeBoardInteractionSystem>().IsPinned(Owner);
        window.Format = text => PaperFields.ForDisplay(text, locked);
        window.Field = node =>
        {
            if (locked || node.Closing || node.Name is not ("form" or "check" or "signature") ||
                !node.Attributes.TryGetValue(PaperFields.IndexAttribute, out var parameter) ||
                !parameter.TryGetLong(out var index) || index < 0 || index > int.MaxValue)
                return null;

            var kind = node.Name switch
            {
                "form" => PaperFieldKind.Form,
                "check" => PaperFieldKind.Check,
                _ => PaperFieldKind.Signature,
            };
            return (value, snapshot) => SendMessage(new PaperFieldMessage(kind, (int) index, value, snapshot));
        };
    }

    protected override PaperWindow CreatePaperWindow(bool fallback)
    {
        var window = fallback ? this.CreateFallbackWindow<ArcanePaperWindow>() : this.CreateWindow<ArcanePaperWindow>();
        window.ReadOnlyPreview = EntMan.System<SharedNoticeBoardInteractionSystem>().IsPinned(Owner);
        window.OnFieldSubmitted += (kind, index, value, snapshot) =>
            SendMessage(new PaperFieldMessage(kind, index, value, snapshot));
        return window;
    }
}
