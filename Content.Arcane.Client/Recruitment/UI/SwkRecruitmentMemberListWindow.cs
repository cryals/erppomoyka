using Content.Arcane.Shared.Recruitment;
using Content.Client._Arcane.SwkWebUI;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Recruitment.UI;

public sealed partial class SwkRecruitmentMemberListWindow : SwkWindow
{
    [Dependency] private IGameTiming _timing = default!;

    public SwkRecruitmentMemberListWindow() : base("recruitment_members", new Vector2(840, 350), new Vector2(360, 245))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("recruitment-list-ui-title");
    }

    public void UpdateState(RecruitmentMemberListBuiState state)
    {
        var message = new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", "recruitment_members")
            .Property("data").StartObject()
            .Prop("organization", Loc.GetString("recruitment-member-list-organization",
                ("organization", Loc.GetString(state.OrganizationName))))
            .Prop("count", Loc.GetString("recruitment-member-list-count", ("count", state.Members.Length)))
            .Prop("empty", Loc.GetString("recruitment-member-list-empty"))
            .Prop("nameHeader", Loc.GetString("recruitment-member-list-header-name"))
            .Prop("recruiterHeader", Loc.GetString("recruitment-member-list-header-recruiter"))
            .Prop("timeHeader", Loc.GetString("recruitment-member-list-header-time"))
            .Property("members").StartArray();

        for (var i = 0; i < state.Members.Length; i++)
        {
            var member = state.Members[i];
            var elapsed = _timing.CurTime - member.RecruitedAt;
            if (elapsed < TimeSpan.Zero)
                elapsed = TimeSpan.Zero;

            message.StartObject()
                .Prop("id", i.ToString())
                .Prop("name", member.Name)
                .Prop("recruiter", member.RecruitedBy)
                .Prop("time", Loc.GetString("recruitment-member-list-time",
                    ("minutes", (int) elapsed.TotalMinutes), ("seconds", elapsed.Seconds)))
                .EndObject();
        }

        PushStateJson(message.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        // The manifest is read-only.
    }
}
