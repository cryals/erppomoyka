using Content.Shared.Singularity.Components;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
using Content.Shared.Access.Systems;
using Robust.Client.Player;
// Arcane-End

namespace Content.Client.ParticleAccelerator.UI
{
    public sealed class ParticleAcceleratorBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private ParticleAcceleratorControlMenu? _menu;

        public ParticleAcceleratorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swk = this.OpenSwk<SwkDeviceWindow>(() => OpenLegacy(true));
                Refresh();
                return;
            }

            OpenLegacy();
        }

        private ParticleAcceleratorUIState? _latest;
        private SwkDeviceWindow? _swk;
        private static readonly ParticleAcceleratorPowerState[] Levels =
        [
            ParticleAcceleratorPowerState.Standby, ParticleAcceleratorPowerState.Level0,
            ParticleAcceleratorPowerState.Level1, ParticleAcceleratorPowerState.Level2, ParticleAcceleratorPowerState.Level3,
        ];


        private void Refresh()
        {
            if (_latest is not { } current)
                return;
            if (_swk == null)
            {
                _menu?.DataUpdate(current);
                return;
            }

            static string L(string key) => Loc.GetString("particle-accelerator-control-menu-" + key);
            var allowed = IoCManager.Resolve<IPlayerManager>().LocalSession?.AttachedEntity is { } player &&
                EntMan.System<AccessReaderSystem>().IsAllowed(player, Owner);
            var noScan = current.InterfaceBlock || !allowed;
            var blocked = noScan || current.WirePowerBlock || !current.Assembled;
            var max = current.MaxLevel == ParticleAcceleratorPowerState.Level3 ? 4 : 3;
            var level = Math.Max(0, Array.IndexOf(Levels, current.State));
            var draw = current.Assembled
                ? Loc.GetString("particle-accelerator-control-menu-draw-value",
                    ("watts", $"{current.PowerDraw:N0}"), ("lastReceive", $"{current.PowerReceive:N0}"))
                : L("draw-not-available");
            var alarm = max == 4 && current.Enabled && current.Assembled;
            _swk.ShowRows(L("device-version-label"),
            [
                new(L("status-label"), L(current.Assembled ? "status-operational" : "status-incomplete"),
                    new SwkDeviceWindow.Command("scan", L("scan-parts-button"), SendScanPartsMessage, noScan)),
                new(L("power-label"), "",
                    new("off", L("off-button"), () => SendEnableMessage(false), blocked, !current.Enabled),
                    new("on", L("on-button"), () => SendEnableMessage(true), blocked, current.Enabled)),
                new(L("strength-label"), level.ToString(),
                    new("down", "−", () => SendPowerStateMessage(Levels[level - 1]), blocked || !current.Enabled || level == 0),
                    new("up", "+", () => SendPowerStateMessage(Levels[level + 1]), blocked || !current.Enabled || level >= max)),
                new(L("draw"), draw),
            ], alarm ? L("alarm-control-1") + " " + L("alarm-control-2") : null,
                L("check-containment-field-warning") + " · " + L("service-manual-reference") + " · " +
                L("flavor-left") + " " + L("flavor-right"),
                [current.EndCapExists, true, current.FuelChamberExists, current.PowerBoxExists,
                    current.EmitterStarboardExists, current.EmitterForeExists, current.EmitterPortExists],
                current.Enabled ? level : -1);
        }

        private void OpenLegacy(bool fallback = false)
        {
            _swk = null;
            // Arcane-End
            _menu = fallback ? this.CreateFallbackWindow<ParticleAcceleratorControlMenu>() : this.CreateWindow<ParticleAcceleratorControlMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
            _menu.SetEntity(Owner);

            _menu.OnOverallState += SendEnableMessage;
            _menu.OnPowerState += SendPowerStateMessage;
            _menu.OnScan += SendScanPartsMessage;
            Refresh(); // Arcane
        }

        public void SendEnableMessage(bool enable)
        {
            SendMessage(new ParticleAcceleratorSetEnableMessage(enable));
        }

        public void SendPowerStateMessage(ParticleAcceleratorPowerState state)
        {
            SendMessage(new ParticleAcceleratorSetPowerStateMessage(state));
        }

        public void SendScanPartsMessage()
        {
            SendMessage(new ParticleAcceleratorRescanPartsMessage());
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            // Arcane-Edit-Start
            _latest = (ParticleAcceleratorUIState) state;
            Refresh();
            // Arcane-Edit-End
        }
    }
}
