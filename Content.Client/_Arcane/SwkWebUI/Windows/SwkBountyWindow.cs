using System.Linq;
using System.Numerics;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkBountyWindow : SwkWindow
{
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly HashSet<string> _ids = [];
    private TimeSpan _ready;
    private int _revision;

    public event Action<string>? Print;
    public event Action<string>? Skip;

    public SwkBountyWindow() : base("bounty", new Vector2(560, 540), new Vector2(340, 250))
    {
        Title = Loc.GetString("bounty-console-menu-title");
    }

    public void ShowBounties(CargoBountyConsoleState state)
    {
        _ids.Clear();
        _ready = _timing.CurTime + state.UntilNextSkip;
        var w = new SwkJsonWriter().StartObject().Prop("type", "state").Prop("view", "bounty")
            .Property("data").StartObject().Prop("revision", ++_revision)
            .Prop("available", Loc.GetString("bounty-console-tab-available-label"))
            .Prop("history", Loc.GetString("bounty-console-tab-history-label"))
            .Prop("empty", Loc.GetString("bounty-console-history-empty-label"))
            .Prop("print", Loc.GetString("bounty-console-label-button-text"))
            .Prop("skip", Loc.GetString("bounty-console-skip-button-text"))
            .Prop("left", Loc.GetString("bounty-console-flavor-left"))
            .Prop("right", Loc.GetString("bounty-console-flavor-right"))
            .Prop("delay", Math.Max(0, state.UntilNextSkip.TotalMilliseconds))
            .Property("entries").StartArray();
        foreach (var b in state.Bounties)
        {
            if (!_prototypes.Resolve(b.Bounty, out var prototype))
                continue;
            _ids.Add(b.Id);
            Start(b.Id, b.Reward, prototype);
            Mark("description", Loc.GetString("bounty-console-description-label",
                ("description", Loc.GetString(prototype.Description))));
            w.EndObject();
        }
        w.EndArray().Property("previous").StartArray();
        for (var i = state.History.Count - 1; i >= 0; i--)
        {
            var b = state.History[i];
            if (!_prototypes.Resolve(b.Bounty, out var prototype))
                continue;
            Start(b.Id, b.Reward, prototype);
            w.Prop("time", b.Timestamp.ToString(@"hh\:mm\:ss"));
            Mark("notice", b.Result == CargoBountyHistoryData.BountyResult.Completed
                ? Loc.GetString("bounty-console-history-notice-completed-label")
                : Loc.GetString("bounty-console-history-notice-skipped-label", ("id", b.ActorName ?? "")));
            w.EndObject();
        }
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());

        void Mark(string key, string text)
        {
            w.Property(key).StartArray();
            SwkDocumentMarkup.Write(w, FormattedMessage.FromMarkupPermissive(text));
            w.EndArray();
        }

        void Start(string id, int reward, CargoBountyPrototype prototype)
        {
            var items = prototype.Entries.Select(e => Loc.GetString("bounty-console-manifest-entry",
                ("amount", e.Amount), ("item", Loc.GetString(e.Name))));
            w.StartObject().Prop("id", id).Prop("label", Loc.GetString("bounty-console-id-label", ("id", id)));
            Mark("manifest", Loc.GetString("bounty-console-manifest-label", ("item", string.Join(", ", items))));
            Mark("reward", Loc.GetString("bounty-console-reward-label", ("reward", reward)));
        }
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        var id = payload.GetString("id");
        if (!IsOpen || payload.GetInt("revision") != _revision || !_ids.Contains(id))
            return;
        if (action == "print")
            Print?.Invoke(id);
        if (action == "skip" && _timing.CurTime >= _ready)
            Skip?.Invoke(id);
    }
}
