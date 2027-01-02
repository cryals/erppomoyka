namespace Content.Arcane.Server.Fishing;

public sealed partial class FloatCycleSystem
{
    // Do not duplicate or change the gameplay drag-step calibration in a UI estimator.
    internal static int GearPreviewDragSteps => MeasuredDragSteps;
}
