using Scheduler.Application;

namespace Scheduler.UI;

/// <summary>The construction steps as the user sees them.</summary>
internal static class StepNames
{
    public static string Of(ConstructionStep step) =>
        step == ConstructionStep.FinalAssembly ? "Final assembly" : step.ToString();
}
