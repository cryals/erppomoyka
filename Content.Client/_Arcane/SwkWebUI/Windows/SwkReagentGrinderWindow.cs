using System.Linq;
using System.Numerics;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using Content.Shared.Kitchen.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkReagentGrinderWindow : SwkWindow
{
    private const float LivePollIntervalSeconds = 0.10f;

    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly ItemSlotsSystem _slots;
    private readonly SharedPowerReceiverSystem _power;
    private readonly SharedReagentGrinderSystem _grinder;
    private readonly SharedSolutionContainerSystem _solutionContainer;

    private EntityUid _owner;
    private string? _lastBeakerSpriteSig;
    private readonly HashSet<string> _capturedChamberKeys = new(StringComparer.Ordinal);
    private string? _lastPushedJson;
    private bool _dirty = true;
    private float _pollTimer;

    public event Action? OnToggleAuto;
    public event Action? OnGrind;
    public event Action? OnJuice;
    public event Action? OnEjectAll;
    public event Action? OnEjectBeaker;
    public event Action<EntityUid>? OnEjectChamber;

    public SwkReagentGrinderWindow() : base("reagent_grinder", new Vector2(720, 440), new Vector2(580, 370))
    {
        IoCManager.InjectDependencies(this);
        _slots = _entityManager.System<ItemSlotsSystem>();
        _power = _entityManager.System<SharedPowerReceiverSystem>();
        _grinder = _entityManager.System<SharedReagentGrinderSystem>();
        _solutionContainer = _entityManager.System<SharedSolutionContainerSystem>();
        Title = Loc.GetString("grinder-menu-title");
    }

    public void SetEntity(EntityUid owner)
    {
        _owner = owner;
        if (_entityManager.TryGetComponent<MetaDataComponent>(owner, out var meta))
            Title = meta.EntityName;
        _dirty = true;
        RefreshUiNow();
    }

    public void UpdateUi()
    {
        // Defer during state application / prediction rollback ticks; FrameUpdate flushes
        // the settled post-prediction state cleanly without 404 sprite storms or flicker.
        _dirty = true;
        if (!_timing.ApplyingState && _timing.IsFirstTimePredicted)
            RefreshUiNow();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_owner == EntityUid.Invalid || _entityManager.Deleted(_owner))
            return;

        _pollTimer += args.DeltaSeconds;
        if (!_dirty && _pollTimer < LivePollIntervalSeconds)
            return;

        _dirty = false;
        _pollTimer = 0f;
        RefreshUiNow();
    }

    private void RefreshUiNow()
    {
        if (!_entityManager.TryGetComponent<ReagentGrinderComponent>(_owner, out var grinderComp))
            return;

        var active = _grinder.IsActive((_owner, grinderComp));
        var beaker = _slots.GetItemOrNull(_owner, ReagentGrinderComponent.BeakerSlotId);
        var powered = _power.IsPowered(_owner);
        var contained = grinderComp.InputContainer.ContainedEntities;
        var hasInput = contained.Count > 0;
        var canGrind = !active && powered && beaker.HasValue && hasInput &&
                       contained.All(x => _grinder.CanGrind(x));
        var canJuice = !active && powered && beaker.HasValue && hasInput &&
                       contained.All(x => _grinder.CanJuice(x));

        var program = grinderComp.Program switch
        {
            GrinderProgram.Grind => "grind",
            GrinderProgram.Juice => "juice",
            _ => "none",
        };

        var autoModeLabel = grinderComp.AutoMode switch
        {
            GrinderAutoMode.Grind => Loc.GetString("grinder-menu-grind-button"),
            GrinderAutoMode.Juice => Loc.GetString("grinder-menu-juice-button"),
            _ => Loc.GetString("grinder-menu-auto-button-off"),
        };

        var title = _entityManager.TryGetComponent<MetaDataComponent>(_owner, out var meta)
            ? meta.EntityName
            : Loc.GetString("grinder-menu-title");
        Title = title;

        var beakerName = beaker.HasValue && _entityManager.TryGetComponent<MetaDataComponent>(beaker.Value, out var bMeta)
            ? bMeta.EntityName
            : string.Empty;

        double currentVol = 0d;
        double maxVol = 0d;
        var reagentHash = 0;
        if (beaker.HasValue && _solutionContainer.TryGetFitsInDispenser(beaker.Value, out _, out var sol))
        {
            currentVol = sol.Volume.Double();
            maxVol = sol.MaxVolume.Double();
            var hc = new HashCode();
            foreach (var q in sol.Contents)
            {
                hc.Add(q.Reagent.Prototype);
                hc.Add(q.Quantity);
            }
            reagentHash = hc.ToHashCode();
        }

        var beakerSpriteKey = string.Empty;
        if (beaker.HasValue && !_entityManager.Deleted(beaker.Value))
        {
            beakerSpriteKey = "grinder_beaker";
            var sig = $"{beaker.Value.Id}:{currentVol:F1}:{maxVol:F1}:{reagentHash}";
            if (!string.Equals(sig, _lastBeakerSpriteSig, StringComparison.Ordinal))
            {
                _lastBeakerSpriteSig = sig;
                Host.RequestEntitySprite("grinder_beaker", beaker.Value);
            }
        }
        else if (_lastBeakerSpriteSig != null)
        {
            _lastBeakerSpriteSig = null;
            Host.ClearEntitySprite("grinder_beaker");
        }

        var w = new SwkJsonWriter(2048);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "reagent_grinder")
            .Prop("title", title)
            .Property("data").StartObject()
                .Prop("title", title)
                .Prop("powered", powered)
                .Prop("active", active)
                .Prop("program", program)
                .Prop("autoModeLabel", autoModeLabel)
                .Prop("canGrind", canGrind)
                .Prop("canJuice", canJuice)
                .Prop("capacity", grinderComp.StorageMaxEntities)
                .Prop("hasBeaker", beaker.HasValue)
                .Prop("beakerName", beakerName)
                .Prop("beakerSpriteKey", beakerSpriteKey)
                .Prop("currentVolume", currentVol)
                .Prop("maxVolume", maxVol);

        w.Property("chamberItems").StartArray();
        foreach (var entity in contained)
        {
            if (!_entityManager.TryGetComponent<MetaDataComponent>(entity, out var eMeta))
                continue;

            var netId = _entityManager.GetNetEntity(entity).ToString();
            var spriteKey = "grinder_" + netId;
            // Keep captured chamber sprites cached for the window lifetime so client prediction
            // rollbacks never delete a sprite and trigger 404 / re-capture storms.
            if (_capturedChamberKeys.Add(spriteKey))
                Host.RequestEntitySprite(spriteKey, entity);

            w.StartObject()
                .Prop("netEntity", netId)
                .Prop("name", eMeta.EntityName)
                .Prop("spriteKey", spriteKey)
            .EndObject();
        }
        w.EndArray();

        w.Property("beakerReagents").StartArray();
        if (beaker.HasValue && _solutionContainer.TryGetFitsInDispenser(beaker.Value, out _, out var reagents))
        {
            foreach (var (reagent, qty) in reagents)
            {
                var found = _prototypeManager.TryIndex(reagent.Prototype, out ReagentPrototype? proto);
                w.StartObject()
                    .Prop("name", found && proto != null ? proto.LocalizedName : "???")
                    .Prop("quantity", qty.Double())
                    .Prop("color", found && proto != null ? proto.SubstanceColor.ToHexNoAlpha() : "#838da4")
                .EndObject();
            }
        }
        w.EndArray();

        w.EndObject().EndObject();
        var json = w.ToString();
        if (!string.Equals(json, _lastPushedJson, StringComparison.Ordinal))
        {
            _lastPushedJson = json;
            PushStateJson(json);
        }
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "toggleAuto": OnToggleAuto?.Invoke(); break;
            case "grind": OnGrind?.Invoke(); break;
            case "juice": OnJuice?.Invoke(); break;
            case "ejectAll": OnEjectAll?.Invoke(); break;
            case "ejectBeaker": OnEjectBeaker?.Invoke(); break;
            case "ejectChamber":
                if (NetEntity.TryParse(payload.GetString("netEntity"), out var netEnt) &&
                    _entityManager.TryGetEntity(netEnt, out var uid) &&
                    !_entityManager.Deleted(uid))
                {
                    OnEjectChamber?.Invoke(uid.Value);
                }
                break;
        }
    }
}
