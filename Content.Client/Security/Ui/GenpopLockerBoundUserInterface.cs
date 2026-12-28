using Content.Shared.Security.Components;
using JetBrains.Annotations;
// Arcane-Start
using System.Globalization;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
// Arcane-End

namespace Content.Client.Security.Ui;

[UsedImplicitly]
public sealed class GenpopLockerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private GenpopLockerMenu? _menu;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            var window = this.OpenSwk<SwkSettingsWindow>(OpenLegacy);
            var limit = IoCManager.Resolve<IConfigurationManager>().GetCVar(CCVars.MaxIdJobLength);
            window.Configure(EntMan.GetComponent<MetaDataComponent>(Owner).EntityName,
            [
                new("name", Loc.GetString("genpop-locker-ui-label-name"), "", Required: true, Limit: limit),
                new("sentence", Loc.GetString("genpop-locker-ui-label-sentence"), "5", NonNegative: true),
                new("crime", Loc.GetString("genpop-locker-ui-label-crime"),
                    Loc.GetString("genpop-prisoner-id-crime-default"), Required: true, Limit: GenpopLockerComponent.MaxCrimeLength),
            ], Loc.GetString("genpop-locket-ui-button-done"));
            window.Submitted += fields =>
            {
                var time = float.Parse(fields["sentence"], CultureInfo.InvariantCulture);
                SendPredictedMessage(new GenpopLockerIdConfiguredMessage(fields["name"], time, fields["crime"]));
                Close();
            };
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy()
    {
        // Arcane-End
        _menu = new(Owner, EntMan);

        _menu.OnConfigurationComplete += (name, time, crime) =>
        {
            SendPredictedMessage(new GenpopLockerIdConfiguredMessage(name, time, crime));
            Close();
        };

        _menu.OnClose += Close;
        _menu.OpenCentered();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;
        _menu?.Orphan();
        _menu = null;
    }
}
