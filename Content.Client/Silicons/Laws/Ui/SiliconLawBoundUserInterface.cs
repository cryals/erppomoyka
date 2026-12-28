using System.Linq;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Silicons.Laws.Ui;

[UsedImplicitly]
public sealed class SiliconLawBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private SiliconLawMenu? _menu;
    private EntityUid _owner;
    private SiliconLawBuiState? _latest; // Arcane-Edit: law list > full state including channels and version

    public SiliconLawBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _owner = owner;
    }

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<SiliconLawMenu>();
        // Arcane-Start
        _menu.TryOpenWebLaws();
        if (_latest != null)
            _menu.Update(_owner, _latest);
        // Arcane-End
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not SiliconLawBuiState msg)
            return;

        // Arcane-Edit-Start
        if (_latest != null && _latest.Version == msg.Version &&
            (_latest.RadioChannels ?? []).SequenceEqual(msg.RadioChannels ?? []) &&
            _latest.Laws.Count == msg.Laws.Count)
        // Arcane-Edit-End
        {
            var isSame = true;
            foreach (var law in msg.Laws)
            {
                if (_latest.Laws.Contains(law)) // Arcane-Edit: _laws > _latest.Laws
                    continue;
                isSame = false;
                break;
            }

            if (isSame)
                return;
        }

        _latest = msg; // Arcane-Edit: law list > full state

        _menu?.Update(_owner, msg);
    }
}
