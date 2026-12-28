using System.Linq;
using Content.Client.Materials;
using Content.Shared.Materials;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

internal static class SwkMaterialList
{
    public static void Write(
        SwkJsonWriter w,
        Dictionary<ProtoId<MaterialPrototype>, int> materials,
        bool canEjectMaterials,
        IPrototypeManager prototypes,
        MaterialStorageSystem storage,
        Func<string, SpriteSpecifier, string> requestIcon)
    {
        w.Property("materials").StartArray();
        foreach (var (matId, volume) in materials.OrderBy(kv => kv.Key.Id, StringComparer.Ordinal))
        {
            if (volume <= 0 || !prototypes.Resolve(matId, out var matProto))
                continue;

            var sheetVol = Math.Max(1, storage.GetSheetVolume(matProto));
            var sheets = (float) volume / sheetVol;
            w.StartObject()
                .Prop("id", matId.Id)
                .Prop("spriteKey", requestIcon($"material-{matId.Id}", matProto.Icon))
                .Prop("amountText", Loc.GetString("lathe-menu-material-amount", ("amount", sheets), ("unit", Loc.GetString(matProto.Unit))))
                .Prop("name", Loc.GetString(matProto.Name))
                .Prop("sheets", sheets)
                .Prop("maxEject", (int) MathF.Floor(sheets))
                .Prop("unit", Loc.GetString(matProto.Unit))
                .Prop("canEject", canEjectMaterials)
            .EndObject();
        }
        w.EndArray();
    }
}
