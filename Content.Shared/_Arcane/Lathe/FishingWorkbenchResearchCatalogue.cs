namespace Content.Shared.Lathe;

/// <summary>Exact authored first-family recipe IDs. The native client uses the same IDs to count
/// recipes in the received catalogue; their existence is not station research or authority.</summary>
public static class FishingWorkbenchResearchCatalogue
{
    public static readonly IReadOnlyList<string> MudwaterRecipes = Array.AsReadOnly(new[]
    {
        "ArcaneFishingBodyFloatTele",
        "ArcaneFishingTackleReelRearSpin",
        "ArcaneFishingTackleLineMono018",
        "ArcaneFishingTackleFloatPencil",
    });
}
