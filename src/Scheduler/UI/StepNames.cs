using Scheduler.Application;

namespace Scheduler.UI;

/// <summary>The construction steps as the user sees them. Assembly covers first and finish assembly.</summary>
internal static class StepNames
{
    public static string Of(ConstructionStep step) =>
        step == ConstructionStep.FinalAssembly ? "Assembly" : step.ToString();
}
