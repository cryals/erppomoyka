using Content.Arcane.Shared.Recruitment;
using Content.Client._Arcane.SwkWebUI;

namespace Content.Arcane.Client.Recruitment.UI;

public sealed class SwkRecruitmentConfirmationWindow : SwkWindow
{
    public event Action<bool>? OnResponse;

    public SwkRecruitmentConfirmationWindow() : base("recruitment", new Vector2(540, 320), new Vector2(360, 260))
    {
        Title = Loc.GetString("recruitment-ui-title");
    }

    public void UpdateState(RecruitmentConfirmationBuiState state)
    {
        var organization = Loc.GetString(state.OrganizationName);
        var message = new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", "recruitment")
            .Property("data").StartObject()
            .Prop("invitation", Loc.GetString("recruitment-ui-invitation"))
            .Prop("organizationLabel", Loc.GetString("recruitment-ui-organization"))
            .Prop("organization", organization)
            .Prop("implantLabel", Loc.GetString("recruitment-ui-implant"))
            .Prop("implant", state.ImplantName)
            .Prop("warning", Loc.GetString("recruitment-ui-warning"))
            .Prop("description", Loc.GetString("recruitment-ui-warning-text",
                ("organization", organization), ("implant", state.ImplantName)))
            .Prop("accept", Loc.GetString("recruitment-ui-accept"))
            .Prop("decline", Loc.GetString("recruitment-ui-decline"))
            .EndObject().EndObject();
        PushStateJson(message.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen && action is "accept" or "decline")
            OnResponse?.Invoke(action == "accept");
    }
}
