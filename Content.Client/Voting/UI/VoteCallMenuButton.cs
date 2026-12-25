using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls; // Arcane

namespace Content.Client.Voting.UI
{
    /// <summary>
    ///     LITERALLY just a button that opens the vote call menu.
    ///     Automatically disables itself if the client cannot call votes.
    /// </summary>
    public sealed partial class VoteCallMenuButton : Button
    {
        [Dependency] private IVoteManager _voteManager = default!;

        private BaseWindow? _voteCallMenu; // Arcane-Edit: VoteCallMenu > BaseWindow for SWK/Legacy support

        public VoteCallMenuButton()
        {
            IoCManager.InjectDependencies(this);

            Text = Loc.GetString("ui-vote-menu-button");
            ToggleMode = true;
            OnPressed += OnOnPressed;
        }

        private void OnOnPressed(ButtonEventArgs obj)
        {
            if (_voteCallMenu is { IsOpen: true })
            {
                _voteCallMenu.Close();
                return;
            }

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                var swk = new SwkVoteCallWindow();
                swk.OnFallbackToLegacy += () =>
                {
                    swk.Close();
                    swk.Dispose();
                    OpenLegacyMenu();
                };
                swk.OnClose += () =>
                {
                    if (_voteCallMenu == swk)
                        Pressed = false;
                };
                _voteCallMenu = swk;
                swk.OpenCentered();
                return;
            }

            OpenLegacyMenu();
            // Arcane-End
        }

        // Arcane-Start
        private void OpenLegacyMenu()
        {
            var legacy = new VoteCallMenu();
            legacy.OnClose += () =>
            {
                if (_voteCallMenu == legacy)
                    Pressed = false;
            };
            _voteCallMenu = legacy;
            Pressed = true;
            legacy.OpenCentered();
        }
        // Arcane-End

        protected override void EnteredTree()
        {
            base.EnteredTree();

            UpdateCanCall(_voteManager.CanCallVote);
            _voteManager.CanCallVoteChanged += UpdateCanCall;
        }

        protected override void ExitedTree()
        {
            base.ExitedTree();

            if (_voteCallMenu is { IsOpen: true })
                _voteCallMenu.Close();

            _voteManager.CanCallVoteChanged += UpdateCanCall;
        }

        private void UpdateCanCall(bool canCall)
        {
            Disabled = !canCall;
        }
    }
}
