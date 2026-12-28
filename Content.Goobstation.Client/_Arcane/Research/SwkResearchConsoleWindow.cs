using System.Linq;
using Content.Arcane.Common.Research;
using Content.Client._Arcane.SwkWebUI;
using Content.Client.Lathe;
using Content.Client.Research;
using Content.Goobstation.Common.Research;
using Content.Goobstation.Shared.Research;
using Content.Shared.Access.Systems;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Client.Player;

namespace Content.Goobstation.Client.Research.UI;

public sealed class SwkResearchConsoleWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPlayerManager _player = IoCManager.Resolve<IPlayerManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly ILocalizationManager _loc = IoCManager.Resolve<ILocalizationManager>();
    private readonly HashSet<string> _icons = [];
    private readonly Dictionary<string, string> _rewards = new();
    private EntityUid _owner;
    private ResearchConsoleBoundInterfaceState? _state;
    private string? _selected;
    private string? _tree;
    private bool _journal;

    public event Action? ServerList;
    public event Action<string>? Research;

    public SwkResearchConsoleWindow() : base("research_console", new Vector2(1080, 710), new Vector2(490, 370))
    {
        Title = Loc.GetString("research-console-menu-title");
    }

    public void Refresh(EntityUid owner, ResearchConsoleBoundInterfaceState state, bool reload = false)
    {
        if (reload)
        {
            _icons.Clear();
            _rewards.Clear();
        }
        if (reload || _state == null || !_state.Researches.SequenceEqual(state.Researches))
            _tree = null;

        _owner = owner;
        _state = state;
        if (_selected != null && !state.Researches.ContainsKey(_selected))
            _selected = null;
        Push();
    }

    private bool HasAccess() => _player.LocalEntity is { } actor &&
        _entities.System<AccessReaderSystem>().IsAllowed(actor, _owner);

    private string Icon(string key, SpriteSpecifier icon)
    {
        if (_icons.Add(key))
            Host.RequestIcon(key, icon);
        return key;
    }

    private string PointName(string type) => FancyResearchConsoleMenu.GetLocalizedPointType(type, _loc);

    private void Push()
    {
        if (_state is not { } state)
            return;
        var writer = new SwkJsonWriter(16384).StartObject()
            .Prop("type", "state").Prop("view", "research_console").Property("data").StartObject()
            .Prop("networkLabel", Loc.GetString("research-console-network-label"))
            .Prop("network", string.IsNullOrWhiteSpace(state.NetworkId)
                ? Loc.GetString("research-machine-common-none")
                : state.NetworkId)
            .Prop("serverList", Loc.GetString("research-console-menu-server-selection-button"))
            .Prop("journal", Loc.GetString("research-console-menu-journal-button"))
            .Prop("recenter", Loc.GetString("research-console-menu-recenter-button"))
            .Prop("empty", Loc.GetString("research-machine-common-server-none"))
            .Property("balances").StartArray();
        foreach (var point in state.PointBalances)
            writer.StartObject().Prop("name", PointName(point.Type)).Prop("amount", point.Amount).EndObject();
        writer.EndArray();

        if (_journal)
            WriteJournal(writer, state);
        else
        {
            _entities.TryGetComponent<TechnologyDatabaseComponent>(_owner, out var database);
            writer.PropRaw("nodes", _tree ??= BuildTree(state));
            WriteDisciplines(writer, state, database);
            if (_selected != null && state.Researches.TryGetValue(_selected, out var status) &&
                _prototypes.TryIndex<TechnologyPrototype>(_selected, out var technology))
                WriteSelection(writer, state, database, technology, status);
        }

        PushStateJson(writer.EndObject().EndObject().ToString());
    }

    private string BuildTree(ResearchConsoleBoundInterfaceState state)
    {
        var writer = new SwkJsonWriter(16384).StartArray();
        foreach (var (id, availability) in state.Researches)
        {
            if (!_prototypes.TryIndex<TechnologyPrototype>(id, out var technology))
                continue;
            var discipline = _prototypes.Index(technology.Discipline);
            writer.StartObject().Prop("id", id).Prop("name", Loc.GetString(technology.Name))
                .Prop("x", technology.Position.X).Prop("y", technology.Position.Y)
                .Prop("status", availability.ToString())
                .Prop("icon", Icon($"tech-{id}", technology.Icon))
                .Prop("discipline", Icon($"discipline-{discipline.ID}", discipline.Icon))
                .Property("parents").StartArray();
            foreach (var parent in technology.TechnologyPrerequisites)
                writer.String(parent.Id);
            writer.EndArray().EndObject();
        }
        return writer.EndArray().ToString();
    }

    private void WriteDisciplines(SwkJsonWriter writer, ResearchConsoleBoundInterfaceState state,
        TechnologyDatabaseComponent? database)
    {
        writer.Property("disciplines").StartArray();
        if (database != null)
        {
            var research = _entities.System<ResearchSystem>();
            var disciplines = new HashSet<ProtoId<TechDisciplinePrototype>>();
            foreach (var id in state.VisibleTechnologies.Concat(state.AvailableTechnologies).Concat(state.ResearchedTechnologies))
            {
                if (_prototypes.TryIndex(id, out var tech))
                    disciplines.Add(tech.Discipline);
            }

            foreach (var id in database.SupportedDisciplines)
            {
                if (!disciplines.Contains(id) || !_prototypes.TryIndex(id, out var discipline))
                    continue;
                writer.StartObject()
                    .Prop("icon", Icon($"discipline-{discipline.ID}", discipline.Icon))
                    .Prop("name", Loc.GetString(discipline.Name))
                    .Prop("percent", research.GetTierCompletionPercentage(database, discipline, _prototypes))
                    .EndObject();
            }
        }
        writer.EndArray();
    }

    private void WriteSelection(SwkJsonWriter writer, ResearchConsoleBoundInterfaceState state,
        TechnologyDatabaseComponent? database, TechnologyPrototype tech, ResearchAvailability status)
    {
        var access = HasAccess();
        var reason = state.TechnologyLockReasons.GetValueOrDefault(tech.ID);
        writer.Property("selection").StartObject()
            .Prop("id", tech.ID)
            .Prop("buy", Loc.GetString(status == ResearchAvailability.Researched
                ? "research-console-menu-server-researched-button" : "research-console-menu-server-research-button"))
            .Prop("canBuy", access && status == ResearchAvailability.Available)
            .Prop("warning", !access
                ? Loc.GetString("research-console-no-access-popup")
                : reason == ResearchTechnologyLockReason.MissingExperiments
                    ? Loc.GetString("research-console-tech-missing-experiments") : null)
            .Prop("costLabel", Loc.GetString("research-console-tech-cost-title"))
            .Prop("experimentLabel", Loc.GetString("research-console-tech-required-experiments-title"))
            .Prop("parentLabel", Loc.GetString("research-console-tech-required-technologies-title"))
            .Prop("noRequirements", Loc.GetString("research-console-no-tech-requirements"))
            .Prop("unlockLabel", Loc.GetString("research-console-unlocks-text"))
            .Prop("noUnlocks", Loc.GetString("research-console-tech-empty-unlocks"))
            .Property("costs").StartArray();
        var costs = database == null ? tech.PointCosts :
            _entities.System<ResearchSystem>().GetTechnologyFinalPointCostsForUi(database, tech);
        foreach (var cost in tech.PointCosts)
        {
            var final = costs.FirstOrDefault(p => p.Type == cost.Type);
            writer.StartObject().Prop("name", PointName(cost.Type))
                .Prop("original", cost.Amount).Prop("amount", final == default ? cost.Amount : final.Amount)
                .Prop("balance", state.PointBalances.FirstOrDefault(p => p.Type == cost.Type).Amount).EndObject();
        }

        writer.EndArray().Property("experiments").StartArray();
        foreach (var id in tech.RequiredExperiments)
        {
            if (_prototypes.TryIndex(id, out var entry))
                writer.StartObject().Prop("name", Loc.GetString(entry.Name))
                    .Prop("complete", state.CompletedExperiments.Contains(entry.ID)).EndObject();
        }
        writer.EndArray().Property("parents").StartArray();
        foreach (var id in tech.TechnologyPrerequisites)
        {
            if (_prototypes.TryIndex(id, out var parent))
                writer.StartObject().Prop("id", parent.ID).Prop("name", Loc.GetString(parent.Name))
                    .Prop("complete", state.ResearchedTechnologies.Contains(id)).EndObject();
        }
        writer.EndArray().Property("unlocks").StartArray();
        var lathe = _entities.System<LatheSystem>();
        foreach (var id in tech.RecipeUnlocks)
        {
            if (!_prototypes.TryIndex(id, out var recipe))
                continue;
            writer.StartObject().Prop("name", lathe.GetRecipeName(recipe));
            if (recipe.Description.HasValue)
                writer.Prop("description", lathe.GetRecipeDescription(recipe));
            if (recipe.Icon != null)
                writer.Prop("icon", Icon($"recipe-{id.Id}", recipe.Icon));
            else if (recipe.Result is { } result)
            {
                if (_icons.Add($"product-{result.Id}"))
                    Host.RequestPrototypeSprite(result.Id);
                writer.Prop("product", result.Id);
            }
            writer.EndObject();
        }
        for (var index = 0; index < tech.GenericUnlocks.Count; index++)
        {
            var entry = tech.GenericUnlocks[index];
            writer.StartObject().Prop("name", Loc.GetString(entry.UnlockDescription))
                .Prop("icon", Icon($"unlock-{tech.ID}-{index}", entry.Icon ?? tech.Icon)).EndObject();
        }
        writer.EndArray().EndObject();
    }

    private void WriteJournal(SwkJsonWriter writer, ResearchConsoleBoundInterfaceState state)
    {
        writer.Property("history").StartObject()
            .Prop("experimentsLabel", Loc.GetString("research-console-experiments-title"))
            .Prop("emptyExperiments", Loc.GetString("research-console-experiments-empty"))
            .Prop("logsLabel", Loc.GetString("research-console-journal-recent-logs"))
            .Prop("emptyLogs", Loc.GetString("research-console-logs-empty"))
            .Property("experiments").StartArray();
        foreach (var entry in state.Experiments)
        {
            if (!_prototypes.TryIndex<ResearchExperimentPrototype>(entry.Id, out var experiment))
                continue;
            if (!_rewards.TryGetValue(entry.Id, out var reward))
            {
                reward = FancyResearchConsoleMenu.GetExperimentRewardSummary(experiment, _prototypes, _loc);
                _rewards[entry.Id] = reward;
            }
            writer.StartObject().Prop("id", entry.Id).Prop("name", Loc.GetString(experiment.Name))
                .Prop("status", FancyResearchConsoleMenu.ExperimentStateText(entry.State))
                .Prop("progress", entry.Progress).Prop("target", entry.Target).Prop("reward", reward).EndObject();
        }

        writer.EndArray().Property("logs").StartArray();
        foreach (var entry in state.Logs)
        {
            writer.StartObject().Prop("category", FancyResearchConsoleMenu.GetLocalizedLogCategory(entry.Category, _loc))
                .Prop("time", $"{(int) entry.Timestamp.TotalHours:00}:{entry.Timestamp.Minutes:00}:{entry.Timestamp.Seconds:00}")
                .Prop("message", entry.Message).EndObject();
        }
        writer.EndArray().EndObject();
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _state == null)
            return;
        switch (action)
        {
            case "serverList":
                ServerList?.Invoke();
                break;
            case "journal":
                _journal = !_journal;
                Push();
                break;
            case "select" when !_journal:
                var id = payload.GetString("id");
                if (_state.Researches.ContainsKey(id))
                {
                    _selected = id;
                    Push();
                }
                break;
            case "buy" when !_journal && _selected != null && _selected == payload.GetString("id"):
                if (_state.Researches.TryGetValue(_selected, out var status) &&
                    status == ResearchAvailability.Available && HasAccess())
                    Research?.Invoke(_selected);
                break;
        }
    }
}
