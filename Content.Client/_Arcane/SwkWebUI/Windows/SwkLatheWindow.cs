using System.Linq;
using System.Numerics;
using Content.Client.Lathe;
using Content.Client.Materials;
using Content.Client.Materials.UI;
using Content.Shared.AlertLevel;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Materials;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Research.Prototypes;
using Content.Shared.Station.Systems;
using Content.Trauma.Common.Salvage;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkLatheWindow : SwkWindow
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly LatheSystem _lathe;
    private readonly MaterialStorageSystem _materialStorage;
    private readonly AlertLevelSystem _alertLevel;
    private readonly CommonMiningPointsSystem _miningPoints;
    private readonly StationSystem _station;
    private readonly MaterialStorageUIController _materialUiController;

    private EntityUid _entity;
    private List<ProtoId<LatheRecipePrototype>> _recipes = [];
    private LatheRecipeBatch[] _queue = [];
    private ProtoId<LatheRecipePrototype>? _currentlyProducing;
    private ProtoId<AlertLevelPrototype>? _currentAlert;
    private int _amount = 1;
    private float _pollAccumulator;
    private string? _lastPushedJson;
    private readonly HashSet<string> _requestedSprites = [];

    public event Action? OnServerListButtonPressed;
    public event Action<string, int>? RecipeQueueAction;
    public event Action<int>? QueueDeleteAction;
    public event Action<int>? QueueMoveUpAction;
    public event Action<int>? QueueMoveDownAction;
    public event Action? DeleteFabricatingAction;
    public event Action? OnResetQueueList;
    public event Action? OnClaimMiningPoints;

    public SwkLatheWindow() : base("lathe", new Vector2(860, 580), new Vector2(640, 420))
    {
        IoCManager.InjectDependencies(this);
        _lathe = _entityManager.System<LatheSystem>();
        _materialStorage = _entityManager.System<MaterialStorageSystem>();
        _alertLevel = _entityManager.System<AlertLevelSystem>();
        _miningPoints = _entityManager.System<CommonMiningPointsSystem>();
        _station = _entityManager.System<StationSystem>();
        _materialUiController = UserInterfaceManager.GetUIController<MaterialStorageUIController>();
    }

    public void SetEntity(EntityUid uid)
    {
        _entity = uid;
        if (_entityManager.TryGetComponent<MetaDataComponent>(uid, out var meta))
            Title = meta.EntityName;

        if (_entityManager.TryGetComponent<LatheComponent>(uid, out var latheComp))
            _amount = Math.Clamp(latheComp.DefaultProductionAmount, 1, LatheSystem.MaxItemsPerRequest);

        UpdateAlertLevel();
        PushCurrentState(force: true);
    }

    public void UpdateLatheState(LatheUpdateState msg)
    {
        _recipes = msg.Recipes;
        _queue = msg.Queue;
        _currentlyProducing = msg.CurrentlyProducing;
        UpdateAlertLevel();
        PushCurrentState(force: true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_entity == EntityUid.Invalid || _entityManager.Deleted(_entity))
            return;

        _pollAccumulator += args.DeltaSeconds;
        if (_pollAccumulator < 0.25f)
            return;

        _pollAccumulator = 0f;
        UpdateAlertLevel();
        PushCurrentState(force: false);
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "queue":
                var recipe = payload.GetString("recipe");
                var amount = Math.Clamp(payload.GetInt("amount", _amount), 1, LatheSystem.MaxItemsPerRequest);
                if (!string.IsNullOrEmpty(recipe))
                    RecipeQueueAction?.Invoke(recipe, amount);
                break;
            case "setAmount":
                _amount = Math.Clamp(payload.GetInt("amount", 1), 1, LatheSystem.MaxItemsPerRequest);
                PushCurrentState(force: true);
                break;
            case "queueDelete":
                QueueDeleteAction?.Invoke(payload.GetInt("index"));
                break;
            case "queueMoveUp":
                QueueMoveUpAction?.Invoke(payload.GetInt("index"));
                break;
            case "queueMoveDown":
                QueueMoveDownAction?.Invoke(payload.GetInt("index"));
                break;
            case "abortFabricating":
                DeleteFabricatingAction?.Invoke();
                break;
            case "resetQueue":
                OnResetQueueList?.Invoke();
                break;
            case "claimMiningPoints":
                OnClaimMiningPoints?.Invoke();
                break;
            case "serverList":
                OnServerListButtonPressed?.Invoke();
                break;
            case "ejectMaterial":
                var mat = payload.GetString("material");
                var sheets = payload.GetInt("sheets", 1);
                if (!string.IsNullOrEmpty(mat) && sheets > 0)
                    _materialUiController.SendLatheEjectMessage(_entity, mat, sheets);
                break;
        }
    }

    private void UpdateAlertLevel()
    {
        _currentAlert = _station.GetOwningStation(_entity) is { } station && _alertLevel.TryGetLevel(station, out var level)
            ? level
            : null;
    }

    private string RequestIcon(string key, SpriteSpecifier icon)
    {
        if (_requestedSprites.Add(key))
            Host.RequestIcon(key, icon);

        return key;
    }

    private void WriteRecipeSprite(SwkJsonWriter writer, LatheRecipePrototype recipe)
    {
        if (recipe.Icon != null)
            writer.Prop("spriteKey", RequestIcon($"recipe-{recipe.ID}", recipe.Icon));
        else if (recipe.Result is { } result)
        {
            if (_requestedSprites.Add($"product-{result.Id}"))
                Host.RequestPrototypeSprite(result.Id);

            writer.Prop("product", result.Id);
        }
    }

    private void PushCurrentState(bool force)
    {
        if (_entity == EntityUid.Invalid || _entityManager.Deleted(_entity))
            return;

        _entityManager.TryGetComponent(_entity, out LatheComponent? latheComp);
        _entityManager.TryGetComponent(_entity, out MaterialStorageComponent? storageComp);
        var canEjectMaterials = storageComp?.CanEjectStoredMaterials ?? false;
        var materials = _materialStorage.GetStoredMaterials(_entity);
        var siloLinked = _entityManager.TryGetComponent<OreSiloClientComponent>(_entity, out var silo) && silo.Silo != null;

        var hasMiningPoints = _entityManager.TryGetComponent<MiningPointsComponent>(_entity, out var miningComp);
        var miningPoints = miningComp?.Points ?? 0u;
        var canClaimMining = hasMiningPoints &&
                             miningPoints > 0 &&
                             _player.LocalSession?.AttachedEntity is { } localEnt &&
                             _miningPoints.CanClaimPoints(localEnt);

        var title = _entityManager.TryGetComponent<MetaDataComponent>(_entity, out var meta)
            ? meta.EntityName
            : Loc.GetString("lathe-menu-title");

        var categoryIds = new HashSet<ProtoId<LatheCategoryPrototype>>();
        var resolvedRecipes = new List<(LatheRecipePrototype Proto, string Name)>(_recipes.Count);
        foreach (var recipeId in _recipes)
        {
            if (!_prototypeManager.Resolve(recipeId, out var proto))
                continue;

            resolvedRecipes.Add((proto, _lathe.GetRecipeName(recipeId)));
            foreach (var cat in proto.Categories)
                categoryIds.Add(cat);
        }

        resolvedRecipes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));

        var sortedCategories = categoryIds
            .Select(id => _prototypeManager.Index(id))
            .OrderBy(p => Loc.GetString(p.Name), StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var multiplier = latheComp?.FinalMaterialMultiplier ?? 1f;
        var w = new SwkJsonWriter(4096);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "lathe")
            .Prop("title", title)
            .Property("data").StartObject()
                .Prop("title", title)
                .Prop("hasDynamicPacks", latheComp?.DynamicPacks.Any() ?? false)
                .Prop("defaultAmount", _amount)
                .Prop("maxAmount", LatheSystem.MaxItemsPerRequest)
                .Prop("siloLinked", siloLinked)
                .Prop("hasMiningPoints", hasMiningPoints)
                .Prop("miningPoints", miningPoints)
                .Prop("canClaimMiningPoints", canClaimMining)
                .Prop("currentlyProducing", _currentlyProducing is { } cur ? _lathe.GetRecipeName(cur) : null);

        SwkMaterialList.Write(w, materials, canEjectMaterials, _prototypeManager, _materialStorage, RequestIcon);

        w.Property("categories").StartArray();
        foreach (var cat in sortedCategories)
        {
            w.StartObject()
                .Prop("id", cat.ID)
                .Prop("name", Loc.GetString(cat.Name))
            .EndObject();
        }
        w.EndArray();

        w.Property("recipes").StartArray();
        foreach (var (proto, name) in resolvedRecipes)
        {
            var canProduce = _lathe.CanProduce((_entity, latheComp), proto, materials, _amount, alertLevel: _currentAlert);
            var costParts = new List<string>(proto.Materials.Count);
            foreach (var (matId, rawAmount) in proto.Materials)
            {
                if (!_prototypeManager.Resolve(matId, out var matProto))
                    continue;
                var adjusted = SharedLatheSystem.AdjustMaterial(rawAmount, proto.ApplyMaterialDiscount, multiplier);
                var sheetVol = Math.Max(1, _materialStorage.GetSheetVolume(matProto));
                var sheets = adjusted / (float) sheetVol;
                var material = Loc.GetString(matProto.Name);
                var unit = Loc.GetString(matProto.Unit);
                var missing = Math.Max(0, adjusted - _materialStorage.GetMaterialAmount(_entity, matId));
                var amount = Loc.GetString("lathe-menu-material-amount", ("amount", sheets), ("unit", unit));
                costParts.Add(missing > 0
                    ? Loc.GetString("lathe-menu-material-amount-missing", ("amount", sheets),
                        ("missingAmount", missing / (float) sheetVol), ("unit", unit), ("material", material))
                    : Loc.GetString("lathe-menu-tooltip-display", ("material", material), ("amount", amount)));
            }

            var requiredAlerts = string.Empty;
            if (proto.RequiredAlerts is { Count: > 0 } alerts)
            {
                var codes = alerts.Select(id => _prototypeManager.Index(id).LocalizedName)
                    .Distinct()
                    .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase);
                requiredAlerts = Loc.GetString("lathe-menu-alert-codes", ("codes", string.Join(", ", codes)));
            }

            w.StartObject();
            WriteRecipeSprite(w, proto);
            w.Prop("id", proto.ID)
                .Prop("name", name)
                .Prop("description", _lathe.GetRecipeDescription(proto))
                .Property("categories").StartArray();
            foreach (var cat in proto.Categories)
                w.String(cat.Id);
            w.EndArray()
                .Prop("canProduce", canProduce)
                .Prop("costSummary", string.Join(" · ", costParts))
                .Prop("requiredAlerts", requiredAlerts)
            .EndObject();
        }
        w.EndArray();

        w.Property("queue").StartArray();
        for (var i = 0; i < _queue.Length; i++)
        {
            var batch = _queue[i];
            w.StartObject();
            WriteRecipeSprite(w, _prototypeManager.Index(batch.Recipe));
            w.Prop("index", i)
                .Prop("name", _lathe.GetRecipeName(batch.Recipe))
                .Prop("printed", batch.ItemsPrinted)
                .Prop("requested", batch.ItemsRequested)
            .EndObject();
        }
        w.EndArray();

        w.EndObject().EndObject();

        var json = w.ToString();
        if (!force && json == _lastPushedJson)
            return;

        _lastPushedJson = json;
        PushStateJson(json);
    }
}
