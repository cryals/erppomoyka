// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client.Research;
using Content.Client.UserInterface.Controls;
using Content.Goobstation.Common.Research;
using Content.Goobstation.Shared.Research;
using Content.Shared.Access.Systems;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Client.Player;
using Robust.Shared.Input;
// Arcane-Start
using Content.Arcane.Common.Research;
using Content.Client.Research.UI;
using Content.Shared.Research;
using Robust.Client.Graphics;
// Arcane-End

namespace Content.Goobstation.Client.Research.UI;

[GenerateTypedNameReferences]
public sealed partial class FancyResearchConsoleMenu : FancyWindow
{
    public Action<string>? OnTechnologyCardPressed;
    public Action? OnServerButtonPressed;
    // Arcane-Start
    private ResearchJournalWindow? _journalWindow;
    private ResearchConsoleBoundInterfaceState? _lastState;
    // Arcane-End

    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private ILocalizationManager _loc = default!; // Arcane

    private readonly ResearchSystem _research;
    private readonly SpriteSystem _sprite;
    private readonly AccessReaderSystem _accessReader;

    /// <summary>
    /// Console entity
    /// </summary>
    public EntityUid Entity;

    /// <summary>
    /// Currently selected tech
    /// Exsists for better UI refreshing
    /// </summary>
    public ProtoId<TechnologyPrototype>? CurrentTech;

    /// <summary>
    /// All technologies and their availablity
    /// </summary>
    public Dictionary<string, ResearchAvailability> List = new();

    /// <summary>
    /// Cached research points
    /// </summary>
//    public int Points = 0; // Arcane-Edit

    /// <summary>
    /// Is tech currently being dragged
    /// </summary>
    private bool _draggin;

    /// <summary>
    /// Global position that all tech relates to.
    /// For dragging mostly
    /// </summary>
    private Vector2 _position = new Vector2(45, 250);
    private float _zoom = 1f;
    private const float MinZoom = 0.5f;
    private const float MaxZoom = 2f;
    private const float ZoomSpeed = 0.125f;

    public FancyResearchConsoleMenu()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        _research = _entity.System<ResearchSystem>();
        _sprite = _entity.System<SpriteSystem>();
        _accessReader = _entity.System<AccessReaderSystem>();
        StaticSprite.SetFromSpriteSpecifier(new SpriteSpecifier.Rsi(new("_Goobstation/Interface/rnd-static.rsi"), "static"));
        StaticSprite.DisplayRect.CanShrink = true;
        StaticSprite.DisplayRect.Stretch = TextureRect.StretchMode.Scale;

        ServerButton.OnPressed += _ => OnServerButtonPressed?.Invoke();
        JournalButton.OnPressed += _ => ToggleJournalWindow(); // Arcane
        DragContainer.OnKeyBindDown += OnKeybindDown;
        DragContainer.OnKeyBindUp += OnKeybindUp;
        RecenterButton.OnPressed += _ => Recenter();

        UpdatePanels(List);
        Recenter();
    }

    public void SetEntity(EntityUid entity)
        => Entity = entity;

    public void UpdatePanels(Dictionary<string, ResearchAvailability> dict)
    {
        DragContainer.RemoveAllChildren();
        List = dict;

        foreach (var tech in List)
        {
            var proto = _prototype.Index<TechnologyPrototype>(tech.Key);

            var control = new FancyResearchConsoleItem(proto, _sprite, _prototype, tech.Value); // Arcane-Edit: _prototype
            DragContainer.AddChild(control);
            control.SetScale(_zoom); // Arcane

            // Set position for all tech, relating to _position
            LayoutContainer.SetPosition(control, _position + proto.Position * 150 * _zoom);
            control.SelectAction += SelectTech;

            if (tech.Key == CurrentTech)
                SelectTech(proto, tech.Value);
        }
    }

    // Arcane-Start
    private bool ShouldShowDisciplineProgress(ResearchConsoleBoundInterfaceState state, TechDisciplinePrototype discipline)
    {
        return state.VisibleTechnologies.Any(technologyId => _prototype.Index(technologyId).Discipline == discipline.ID) ||
               state.AvailableTechnologies.Any(technologyId => _prototype.Index(technologyId).Discipline == discipline.ID) ||
               state.ResearchedTechnologies.Any(technologyId => _prototype.Index(technologyId).Discipline == discipline.ID);
    }
    // Arcane-End

    public void UpdateInformationPanel(ResearchConsoleBoundInterfaceState state) // Arcane-Edit
    {
//        Points = points; // Arcane-Edit
        _lastState = state; // Arcane

        var amountMsg = new FormattedMessage();
        // Arcane-Edit-Start
        var networkId = !string.IsNullOrWhiteSpace(state.NetworkId)
            ? FormattedMessage.EscapeText(state.NetworkId)
            : Loc.GetString("research-machine-common-none");
        amountMsg.AddMarkupOrThrow($"{Loc.GetString("research-console-network-label")} [color=white]{networkId}[/color]");
        // Arcane-Edit-End

        // Arcane-Start
        foreach (var balance in state.PointBalances)
        {
            amountMsg.PushNewline();
            var type = GetLocalizedPointType(balance.Type, _loc);
            amountMsg.AddMarkupOrThrow($"[color=lightgreen]{type}[/color]: {balance.Amount}");
        }
        // Arcane-End
        ResearchAmountLabel.SetMessage(amountMsg);

        UpdateJournalWindow(state); // Arcane

        if (!_entity.TryGetComponent(Entity, out TechnologyDatabaseComponent? database))
            return;

        TierDisplayContainer.RemoveAllChildren();
        foreach (var disciplineId in database.SupportedDisciplines)
        {
            var discipline = _prototype.Index<TechDisciplinePrototype>(disciplineId);

            // Arcane-Start
            if (!ShouldShowDisciplineProgress(state, discipline))
                continue;
            // Arcane-End

            var tier = _research.GetTierCompletionPercentage(database, discipline, _prototype);

            // i'm building the small-ass control here to spare me some mild annoyance in making a new file
            var texture = new TextureRect
            {
                TextureScale = new Vector2(2, 2),
                VerticalAlignment = VAlignment.Center
            };
            var label = new RichTextLabel();
            texture.Texture = _sprite.Frame0(discipline.Icon);
            label.SetMessage(Loc.GetString("research-console-tier-percentage", ("perc", tier)));

            var control = new BoxContainer
            {
                Children =
                {
                    texture,
                    label,
                    new Control
                    {
                        MinWidth = 10
                    }
                }
            };
            TierDisplayContainer.AddChild(control);
        }
    }

    // Arcane-Start
    internal static string GetLocalizedPointType(string type, ILocalizationManager loc)
    {
        var key = $"research-point-type-{type.ToLowerInvariant()}";
        return loc.TryGetString(key, out var localized) ? localized : type;
    }

    internal static string GetLocalizedLogCategory(string category, ILocalizationManager loc)
    {
        var key = NormalizeLogCategoryKey(category);
        return loc.TryGetString(key, out var localized) ? localized : category;
    }

    private static string NormalizeLogCategoryKey(string category)
    {
        const string prefix = "research-log-category-";

        if (category.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return category.ToLowerInvariant();

        var normalized = category.Trim().Replace("_", "-").Replace(" ", "-").ToLowerInvariant();
        return $"{prefix}{normalized}";
    }

    private void ToggleJournalWindow()
    {
        if (_journalWindow == null)
        {
            _journalWindow = ResearchJournalWindow.Factory?.Invoke();
            if (_journalWindow == null)
                return;
            _journalWindow.OnClose += () => _journalWindow = null;
        }

        if (_journalWindow.IsOpen)
            _journalWindow.Close();
        else
            _journalWindow.OpenCentered();

        if (_lastState != null)
            UpdateJournalWindow(_lastState);
    }

    private void UpdateJournalWindow(ResearchConsoleBoundInterfaceState state)
    {
        if (_journalWindow == null)
            return;

        var experimentEntries = new List<Control>();
        foreach (var experiment in state.Experiments)
        {
            if (!_prototype.TryIndex<ResearchExperimentPrototype>(experiment.Id, out var proto))
                continue;

            experimentEntries.Add(BuildExperimentEntry(proto, experiment));
        }

        if (experimentEntries.Count == 0)
        {
            experimentEntries.Add(new Label
            {
                Text = Loc.GetString("research-console-experiments-empty"),
                Modulate = Color.Gray,
            });
        }

        var logsMessage = new FormattedMessage();
        if (state.Logs.Count == 0)
        {
            logsMessage.AddMarkupOrThrow($"[color=gray]{Loc.GetString("research-console-logs-empty")}[/color]");
        }
        else
        {
            foreach (var log in state.Logs)
            {
                if (!logsMessage.IsEmpty)
                    logsMessage.PushNewline();

                var category = GetLocalizedLogCategory(log.Category, _loc);
                logsMessage.AddMarkupOrThrow($"[color=gray]{FormattedMessage.EscapeText(category)}[/color] ");
                logsMessage.AddText(log.Message);
            }
        }

        _journalWindow.SetExperimentEntries(experimentEntries);
        _journalWindow.SetLogsMessage(logsMessage);
    }

    internal static string ExperimentStateText(ResearchExperimentState state) => state switch
    {
        ResearchExperimentState.Active => Loc.GetString("research-console-experiment-state-active"),
        ResearchExperimentState.Available => Loc.GetString("research-console-experiment-state-available"),
        ResearchExperimentState.Completed => Loc.GetString("research-console-experiment-state-completed"),
        ResearchExperimentState.Skipped => Loc.GetString("research-console-experiment-state-skipped"),
        _ => Loc.GetString("research-console-experiment-state-unavailable"),
    };

    private Control BuildExperimentEntry(ResearchExperimentPrototype proto, ResearchConsoleExperimentData experiment)
    {
        var stateText = ExperimentStateText(experiment.State);
        var rewardText = GetExperimentRewardSummary(proto, _prototype, _loc);

        var stateLabel = new RichTextLabel
        {
            HorizontalExpand = true,
            MaxWidth = 540,
        };

        var rewardLabel = new RichTextLabel
        {
            HorizontalExpand = true,
            MaxWidth = 540,
        };

        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            Margin = new Thickness(6),
            Children =
            {
                stateLabel,
                new Label
                {
                    Text = Loc.GetString(proto.Name),
                    ClipText = false,
                    HorizontalExpand = true,
                },
                new Label
                {
                    Text = $"{experiment.Progress}/{experiment.Target}",
                    Modulate = Color.LightGray,
                },

                rewardLabel,
            },
        };

        var stateMessage = new FormattedMessage();
        stateMessage.AddMarkupOrThrow($"[color=lightblue]{FormattedMessage.EscapeText(stateText)}[/color]");
        stateLabel.SetMessage(stateMessage);

        var rewardMessage = new FormattedMessage();
        rewardMessage.AddMarkupOrThrow($"[color=lightgreen]{FormattedMessage.EscapeText(rewardText)}[/color]");
        rewardLabel.SetMessage(rewardMessage);

        return new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#23232A"),
                BorderColor = Color.FromHex("#4A4A56"),
                BorderThickness = new Thickness(1),
            },
            HorizontalExpand = true,
            Children = { content },
        };
    }

    internal static string GetExperimentRewardSummary(ResearchExperimentPrototype experiment,
        IPrototypeManager prototypes, ILocalizationManager loc)
    {
        var parts = new List<string>();
        var reward = experiment.Reward;

        if (reward.ResearchPoints != 0)
            parts.Add(Loc.GetString("research-console-experiment-reward-points", ("type", GetLocalizedPointType("general", loc)), ("amount", reward.ResearchPoints)));

        foreach (var pointReward in reward.PointRewards)
        {
            var pointType = GetLocalizedPointType(pointReward.Type, loc);
            parts.Add(Loc.GetString("research-console-experiment-reward-points", ("type", pointType), ("amount", pointReward.Amount)));
        }

        if (reward.FlatDiscount > 0)
            parts.Add(Loc.GetString("research-console-experiment-reward-flat-discount", ("amount", reward.FlatDiscount)));

        if (reward.PercentageDiscount > 0)
            parts.Add(Loc.GetString("research-console-experiment-reward-percent-discount", ("percent", MathF.Round(reward.PercentageDiscount * 100f, 1))));

        var discountedTechnologies = new List<string>();
        foreach (var technology in prototypes.EnumeratePrototypes<TechnologyPrototype>())
        {
            if (!technology.DiscountExperimentCosts.TryGetValue(experiment.ID, out var discount) || discount <= 0)
                continue;

            discountedTechnologies.Add(Loc.GetString("research-console-experiment-reward-technology-discount-entry",
                ("technology", Loc.GetString(technology.Name)),
                ("amount", discount)));
        }

        if (discountedTechnologies.Count > 0)
        {
            parts.Add(Loc.GetString("research-console-experiment-reward-technology-discounts",
                ("technologies", string.Join(", ", discountedTechnologies))));
        }

        if (reward.UnlockExperiments.Count > 0)
            parts.Add(Loc.GetString("research-console-experiment-reward-unlock-experiments", ("count", reward.UnlockExperiments.Count)));

        if (reward.RevealTechnologies.Count > 0)
            parts.Add(Loc.GetString("research-console-experiment-reward-reveal-technologies", ("count", reward.RevealTechnologies.Count)));

        var technologiesUnlockedByCompletion = new List<string>();
        foreach (var technology in prototypes.EnumeratePrototypes<TechnologyPrototype>())
        {
            if (!technology.RequiredExperiments.Contains(experiment.ID))
                continue;

            technologiesUnlockedByCompletion.Add(Loc.GetString(technology.Name));
        }

        if (technologiesUnlockedByCompletion.Count > 0)
        {
            parts.Add(Loc.GetString("research-console-experiment-reward-unlocked-technologies",
                ("technologies", string.Join(", ", technologiesUnlockedByCompletion))));
        }

        return parts.Count == 0
            ? Loc.GetString("research-console-experiment-reward-none")
            : string.Join(", ", parts);
    }
    // Arcane-End

    #region Drag handle
    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (!_draggin)
            return;

        _position += args.Relative;

        // Move all tech
        foreach (var child in DragContainer.Children)
        {
            LayoutContainer.SetPosition(child, child.Position + args.Relative);
        }
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);

        var oldZoom = _zoom;

        if (args.Delta.Y > 0)
            _zoom += ZoomSpeed;
        else
            _zoom -= ZoomSpeed;

        _zoom = Math.Clamp(_zoom, MinZoom, MaxZoom);

        if (MathHelper.CloseTo(oldZoom, _zoom))
            return;

        foreach (var child in DragContainer.Children)
        {
            if (child is not FancyResearchConsoleItem research)
                continue;

            var pos = research.Prototype.Position * 150;
            LayoutContainer.SetPosition(child, _position + pos * _zoom);
            research.SetScale(_zoom);
        }
        args.Handle();
    }

    /// <summary>
    /// Raised when LMB is pressed at <see cref="DragContainer"/>
    /// </summary>
    private void OnKeybindDown(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.Use)
            _draggin = true;
    }

    /// <summary>
    /// Raised when LMB is unpressed at <see cref="DragContainer"/>
    /// </summary>
    private void OnKeybindUp(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.Use)
            _draggin = false;
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
        => _draggin ? DragMode.None : base.GetDragModeFor(relativeMousePos);
    #endregion

    /// <summary>
    /// Selects a tech prototype and opens info panel
    /// </summary>
    /// <param name="proto">Tech proto</param>
    /// <param name="availability">Tech availablity</param>
    public void SelectTech(TechnologyPrototype proto, ResearchAvailability availability)
    {
        InfoContainer.RemoveAllChildren();
        if (!_player.LocalEntity.HasValue)
            return;

        // Arcane-Edit-Start
        CurrentTech = proto.ID;
        var lockReason = GetLockReason(proto);
        _entity.TryGetComponent(Entity, out TechnologyDatabaseComponent? database);
        var control = new FancyTechnologyInfoPanel(proto, _accessReader.IsAllowed(_player.LocalEntity.Value, Entity), availability, lockReason, _sprite, _prototype, database);
        // Arcane-Edit-End
        control.BuyAction += args => OnTechnologyCardPressed?.Invoke(args.ID);
        InfoContainer.AddChild(control);
    }

    // Arcane-Start
    private ResearchTechnologyLockReason GetLockReason(TechnologyPrototype proto)
    {
        return !_entity.TryGetComponent(Entity, out TechnologyDatabaseComponent? database)
            ? ResearchTechnologyLockReason.None
            : Content.Shared.Research.Systems.SharedResearchSystem.GetTechnologyLockReason(database, proto);
    }
    // Arcane-End

    /// <summary>
    /// Sets <see cref="_position"/> to its default value
    /// </summary>
    public void Recenter()
    {
        _position = new(45, 250);
        foreach (var item in DragContainer.Children)
        {
            if (item is not FancyResearchConsoleItem research)
                continue;

            LayoutContainer.SetPosition(item, _position + research.Prototype.Position * 150 * _zoom);
        }
    }

    public override void Close()
    {
        base.Close();

        DragContainer.RemoveAllChildren();
        InfoContainer.RemoveAllChildren();
        // Arcane-Start
        _journalWindow?.Close();
        _journalWindow = null;
        // Arcane-End
    }

    private sealed partial class DisciplineButton(TechDisciplinePrototype proto) : Button
    {
        public TechDisciplinePrototype Proto = proto;
    }
}
