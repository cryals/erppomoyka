using System.Linq;
using System.Numerics;
using Content.Client.Roles;
using Content.Shared.Implants;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkChameleonWindow : SwkWindow
{
    private readonly Dictionary<string, List<(string Id, string Name, string Icon)>> _departments = [];
    private readonly HashSet<string> _ids = [];
    private DateTime? _lockedUntil;

    public event Action<ProtoId<ChameleonOutfitPrototype>>? OnJobSelected;

    public SwkChameleonWindow() : base("chameleon", new Vector2(850, 700), new Vector2(330, 300))
    {
        Title = Loc.GetString("chameleon-controller-ui-window-name");
    }

    public void LoadOutfits()
    {
        var manager = IoCManager.Resolve<IPrototypeManager>();
        var jobs = IoCManager.Resolve<IEntityManager>().System<JobSystem>();
        var icons = new HashSet<string>();
        const string unknown = "department-Unknown";
        _departments.Add(unknown, []);
        foreach (var outfit in manager.EnumeratePrototypes<ChameleonOutfitPrototype>())
        {
            manager.Resolve(outfit.Job, out var job);
            var name = outfit.LoadoutName ?? outfit.Name ?? job?.Name ?? "Prototype has no name or job.";
            var icon = manager.Index(outfit.Icon ?? job?.Icon ?? (ProtoId<JobIconPrototype>) "JobIconUnknown");
            if (icons.Add(icon.ID))
                Host.RequestIcon(icon.ID, icon.Icon);

            string department = unknown;
            if (outfit.Job != null && jobs.TryGetLowestWeightDepartment(outfit.Job, out var dept))
                department = dept.Name;

            if (!_departments.TryGetValue(department, out var list))
                _departments[department] = list = [];

            list.Add((outfit.ID, Loc.GetString(name), icon.ID));
            _ids.Add(outfit.ID);
        }

        PushOutfits();
    }

    public void LockFor(TimeSpan duration)
    {
        _lockedUntil = DateTime.Now.Add(duration);
        PushOutfits();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_lockedUntil is not { } until || DateTime.Now < until)
            return;

        _lockedUntil = null;
        PushOutfits();
    }

    private void PushOutfits()
    {
        var state = new SwkJsonWriter(8192).StartObject()
            .Prop("type", "state")
            .Prop("view", "chameleon")
            .Property("data").StartObject()
            .Prop("locked", _lockedUntil != null)
            .Property("departments").StartArray();

        foreach (var (department, outfits) in _departments.OrderBy(pair => pair.Value.Count))
        {
            state.StartObject().Prop("name", Loc.GetString(department)).Property("outfits").StartArray();
            foreach (var (id, name, icon) in outfits)
                state.StartObject().Prop("id", id).Prop("name", name).Prop("icon", icon).EndObject();

            state.EndArray().EndObject();
        }

        PushStateJson(state.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen && _lockedUntil == null && action == "outfit" &&
            payload.Get("id")?.StringValue is { } id && _ids.Contains(id))
            OnJobSelected?.Invoke(id);
    }
}
