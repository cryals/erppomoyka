using Content.Shared.Speech.Components;
using Robust.Client.UserInterface;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Weapons.Melee.UI;

/// <summary>
/// Initializes a <see cref="MeleeSpeechWindow"/> and updates it when new server messages are received.
/// </summary>
public sealed partial class MeleeSpeechBoundUserInterface : BoundUserInterface
{
    [Dependency] private IEntityManager _entManager = default!;

    [ViewVariables]
    private MeleeSpeechWindow? _window;
    // Arcane-Start
    private SwkFieldWindow? _swk;
    private string? _lastBattlecry;
    // Arcane-End

    public MeleeSpeechBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && _entManager.TryGetComponent<MeleeSpeechComponent>(Owner, out var component))
        {
            _swk = this.OpenSwk<SwkFieldWindow>(() => OpenLegacy(true));
            _swk.Configure(
                Loc.GetString("melee-speech-menu-title"),
                _lastBattlecry ?? component.Battlecry ?? string.Empty,
                Loc.GetString("melee-speech-current-battlecry"),
                limit: component.MaxBattlecryLength);
            _swk.OnValue += OnBattlecryChanged;
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        // Arcane-End
        // Arcane-Edit-Start
        _window = fallback
            ? this.CreateFallbackWindow<MeleeSpeechWindow>()
            : this.CreateWindow<MeleeSpeechWindow>();
        // Arcane-Edit-End
        _swk = null; // Arcane

        if (_entManager.TryGetComponent(Owner, out MeleeSpeechComponent? speech))
        {
            _window.SetInitialBattlecry(_lastBattlecry ?? speech!.Battlecry); // Arcane-Edit: speech!.Battlecry > _lastBattlecry ?? speech!.Battlecry
            _window.SetMaxBattlecryLength(speech!.MaxBattlecryLength);
        }

        _window.OnBattlecryChanged += OnBattlecryChanged;
    }

    private void OnBattlecryChanged(string newBattlecry)
    {
        SendMessage(new MeleeSpeechBattlecryChangedMessage(newBattlecry));
    }

    /// <summary>
    /// Update the UI state based on server-sent info
    /// </summary>
    /// <param name="state"></param>
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        // Arcane-Start
        if (state is MeleeSpeechBoundUserInterfaceState speech)
        {
            _lastBattlecry = speech.CurrentBattlecry;
            _swk?.SetValue(speech.CurrentBattlecry);
        }
        // Arcane-End
        if (_window == null || state is not MeleeSpeechBoundUserInterfaceState cast)
            return;

        _window.SetCurrentBattlecry(cast.CurrentBattlecry);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;

        _window?.Dispose();
    }
}
