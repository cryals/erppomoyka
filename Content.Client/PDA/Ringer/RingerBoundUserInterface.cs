using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.PDA;
using Content.Shared.PDA.Ringer;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client.PDA.Ringer
{
    [UsedImplicitly]
    public sealed class RingerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
    {
        [ViewVariables]
        private RingtoneMenu? _menu;
        // Arcane-Start
        [ViewVariables]
        private SwkRingerWindow? _swkMenu;
        // Arcane-End

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkMenu = this.CreateWindowCenteredLeft<SwkRingerWindow>();
                _swkMenu.OnFallbackToLegacy += SwitchToLegacy;
                _swkMenu.OnTestRingtone += () => SendPredictedMessage(new RingerPlayRingtoneMessage());
                _swkMenu.OnSetRingtone += notes => SendPredictedMessage(new RingerSetRingtoneMessage(notes));
                Update();
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
            Update();
        }

        // Arcane-Start
        private void OpenLegacy(bool isFallback = false)
        {
            _menu = isFallback ? this.CreateFallbackWindow<RingtoneMenu>() : this.CreateWindow<RingtoneMenu>();
            _menu.OpenToLeft();

            _menu.TestRingtoneButtonPressed += OnTestRingtoneButtonPressed;
            _menu.SetRingtoneButtonPressed += OnSetRingtoneButtonPressed;
        }

        private void SwitchToLegacy()
        {
            if (_swkMenu != null)
            {
                _swkMenu.OnClose -= Close;
                _swkMenu.Close();
                _swkMenu.Dispose();
                _swkMenu = null;
            }

            if (_menu == null)
            {
                OpenLegacy(isFallback: true);
                Update();
            }
        }
        // Arcane-End

        private bool TryGetRingtone(out Note[] ringtone)
        {
            if (_menu == null)
            {
                ringtone = Array.Empty<Note>();
                return false;
            }

            ringtone = new Note[_menu.RingerNoteInputs.Length];

            for (int i = 0; i < _menu.RingerNoteInputs.Length; i++)
            {
                if (!Enum.TryParse<Note>(_menu.RingerNoteInputs[i].Text.Replace("#", "sharp"), false, out var note))
                    return false;
                ringtone[i] = note;
            }

            return true;
        }

        public override void Update()
        {
            base.Update();

            if (!EntMan.TryGetComponent(Owner, out RingerComponent? ringer))
                return;

            // Arcane-Start
            if (_swkMenu != null)
            {
                _swkMenu.UpdateRinger(ringer.Ringtone, ringer.Active);
                return;
            }
            // Arcane-End

            if (_menu == null)
                return;

            for (var i = 0; i < _menu.RingerNoteInputs.Length; i++)
            {
                var note = ringer.Ringtone[i].ToString();

                if (!RingtoneMenu.IsNote(note))
                    continue;

                _menu.PreviousNoteInputs[i] = note.Replace("sharp", "#");
                _menu.RingerNoteInputs[i].Text = _menu.PreviousNoteInputs[i];
            }

            _menu.TestRingerButton.Disabled = ringer.Active;
        }

        private void OnTestRingtoneButtonPressed()
        {
            if (_menu is null)
                return;

            SendPredictedMessage(new RingerPlayRingtoneMessage());

            // We disable it instantly to remove the delay before the client receives the next compstate
            // Makes the UI feel responsive, will be re-enabled by ringer.Active once it gets an update.
            _menu.TestRingerButton.Disabled = true;
        }

        private void OnSetRingtoneButtonPressed()
        {
            if (_menu is null)
                return;

            if (!TryGetRingtone(out var ringtone))
                return;

            SendPredictedMessage(new RingerSetRingtoneMessage(ringtone));
            _menu.SetRingerButton.Disabled = true;

            Timer.Spawn(333,
                () =>
                {
                    if (_menu is { Disposed: false, SetRingerButton: { Disposed: false } ringer} )
                        ringer.Disabled = false;
                });
        }
    }
}
