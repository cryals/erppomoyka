// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Lathe;
using Content.Server.Lathe;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Popups;

// Arcane-Start
using System.Linq;
using Robust.Shared.Prototypes;
// Arcane-End

public sealed partial class GoobLatheSystem : EntitySystem
{
    [Dependency] private LatheSystem _lathe = default!;
    [Dependency] private SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private Dictionary<string, int> _totalMaterials = new();

    [SubscribeLocalEvent]
    private void OnLatheQueueResetMessage(Entity<LatheComponent> ent, ref LatheQueueResetMessage args)
    {
        var (uid, comp) = ent;
        if (comp.Queue.Count == 0)
            return;

        _totalMaterials.Clear();

        // refund remaining items in the batch
        // there is no test to make sure this doesn't give infinite mats... goida
        foreach (var batch in comp.Queue)
        {
            var recipe = ProtoMan.Index(batch.Recipe);
            var count = batch.ItemsRequested - batch.ItemsPrinted;
            foreach (var (mat, amount) in recipe.Materials)
            {
                var add = amount * count;
                if (recipe.ApplyMaterialDiscount)
                    add = (int) (add * comp.FinalMaterialMultiplier); // Arcane-Edit: MaterialUseMultiplier > FinalMaterialMultiplier
                if (!_totalMaterials.ContainsKey(mat))
                    _totalMaterials[mat] = 0;
                _totalMaterials[mat] += add;
            }
        }

        // Arcane-Start
        var amounts = _totalMaterials.ToDictionary(entry => new ProtoId<MaterialPrototype>(entry.Key), entry => entry.Value);
        if (_lathe.TryCustomRefund(uid, amounts, comp.Queue.Clear) is { } custom)
        {
            if (!custom)
                _popup.PopupEntity(Loc.GetString("fishing-workbench-refund-no-space"), uid, args.Actor);
            else
                _lathe.UpdateUserInterfaceState(uid, comp);
            return;
        }
        // Arcane-End

        if (!_materialStorage.CanChangeMaterialAmount(uid, _totalMaterials))
        {
            _popup.PopupEntity(Loc.GetString("lathe-queue-reset-material-overflow"), uid, args.Actor);
            return;
        }

        foreach (var (mat, amount) in _totalMaterials)
        {
            _materialStorage.TryChangeMaterialAmount(uid, mat, amount);
        }
        comp.Queue.Clear();
        _lathe.UpdateUserInterfaceState(uid, comp);
    }
}
