// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.ListEntitySelector;
using JetBrains.Annotations;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
using Content.Shared.IdentityManagement;
// Arcane-End

namespace Content.Trauma.Client.ListEntitySelector;

[UsedImplicitly]
public sealed partial class ListEntitySelectorBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ListEntitySelectorWindow? _window;
    // Arcane-Start
    private SwkChoiceWindow? _swk;
    private ListEntitySelectorState? _latest;
    private readonly Dictionary<string, EntityUid> _entities = [];
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkChoiceWindow>(() => OpenLegacy(true));
            _swk.OnChoice += key =>
            {
                if (_entities.TryGetValue(key, out var entity) && !EntMan.Deleted(entity))
                    OnPressEntity(entity);
            };
            if (_latest != null)
                Populate(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        // Arcane-Edit-Start
        _window = fallback
            ? this.CreateFallbackWindow<ListEntitySelectorWindow>()
            : this.CreateWindow<ListEntitySelectorWindow>();
        // Arcane-Edit-End
        // Arcane-Start
        if (_latest != null)
            Populate(_latest);
        // Arcane-End

        _window.OnPressEntity += OnPressEntity;
    }

    private void OnPressEntity(EntityUid entity)
    {
        SendPredictedMessage(new ListEntitySelectorMessage(EntMan.GetNetEntity(entity)));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not ListEntitySelectorState selectorState)
            return;

        // Arcane-Start
        _latest = selectorState;
        Populate(selectorState);
    }

    private void Populate(ListEntitySelectorState selectorState)
    {
        if (_swk != null)
        {
            _swk.Title = selectorState.Title;
            _entities.Clear();
            var labels = new Dictionary<string, string>();
            foreach (var net in selectorState.Entities)
            {
                var entity = EntMan.GetEntity(net);
                var key = net.ToString();
                _entities[key] = entity;
                labels[key] = Identity.Name(entity, EntMan);
            }

            _swk.SetChoices(labels);
            return;
        }

        // Arcane-End
        _window?.PopulateWindow(selectorState.Entities, selectorState.Title);
    }
}
