using Scheduler.Domain;

namespace Scheduler.Application;

/// <summary>What the Phase dropdown offers. Finished is Delivery plus <see cref="Job.Completed"/>.</summary>
public enum JobStage
{
    NoPhases,
    Prospect,
    Design,
    Construction,
    Delivery,
    Finished
}

/// <summary>The steps inside Construction, in order.</summary>
public enum ConstructionStep
{
    Released,
    Manufacturing,
    Finishing,
    FinalAssembly
}

/// <summary>
/// A stretch of days a job spent (or is spending) in one step of Construction. <see cref="Step"/>
/// is null when the job's steps were never recorded.
/// </summary>
public sealed record StepSegment(ConstructionStep? Step, DateTime Start, DateTime EndExclusive);

/// <summary>
/// A stretch of days a job spent (or is spending) in one phase. <see cref="EndExclusive"/> is the
/// first day after the phase, so adjacent segments share a seam date and lengths are simple
/// subtraction. The days of all segments add up to the job's length, start to finish.
/// </summary>
public sealed record PhaseSegment(JobPhase Phase, DateTime Start, DateTime EndExclusive)
{
    public int Days => (EndExclusive - Start).Days;
}

public static class JobPhases
{
    public static JobStage GetStage(Job job) => job.Phase switch
    {
        null => JobStage.NoPhases,
        JobPhase.Prospect => JobStage.Prospect,
        JobPhase.Design => JobStage.Design,
        JobPhase.Construction => JobStage.Construction,
        _ => job.Completed ? JobStage.Finished : JobStage.Delivery
    };

    /// <summary>
    /// Moves the job to another stage. Moving forward stamps a date on each seam crossed; moving
    /// back clears the dates of the phases being left, so the earlier phase simply runs on up to
    /// today again.
    /// </summary>
    public static void ChangeStage(Job job, JobStage stage, DateTime today)
    {
        today = today.Date;
        var current = GetStage(job);
        if (stage == current)
        {
            return;
        }

        if (stage == JobStage.NoPhases)
        {
            job.Phase = null;
            job.ConstructionStartDate = null;
            ClearStepsAfter(job, ConstructionStep.Released);
            job.DeliveryStartDate = null;
            job.DeliveryTargetDate = null;
            return;
        }

        // A job without phases is treated as already past Prospect, so converting it keeps its
        // real start date.
        int from = current == JobStage.NoPhases ? (int)JobStage.Design : (int)current;
        int to = (int)stage;

        // Converting a job that is already finished must not stamp dates after its end.
        var stamp = job.Completed && today > job.EndDate.Date ? job.EndDate.Date : today;
        if (stamp < job.StartDate.Date)
        {
            stamp = job.StartDate.Date;
        }

        job.Phase = PhaseOf(stage);

        // Phased jobs run to today by themselves, and once construction starts the start date is
        // a fact, not something that should keep following today.
        job.PinEndToToday = false;
        if (to >= (int)JobStage.Construction)
        {
            job.PinStartToToday = false;
        }

        if (to > from)
        {
            if (from == (int)JobStage.Prospect)
            {
                job.StartDate = today;
                stamp = today;
            }

            if (from < (int)JobStage.Construction && to >= (int)JobStage.Construction)
            {
                job.ConstructionStartDate = stamp;

                // Version 1.5 doesn't know the steps, so it can leave old dates on a job in Design.
                ClearStepsAfter(job, ConstructionStep.Released);
            }

            if (from < (int)JobStage.Delivery && to >= (int)JobStage.Delivery)
            {
                job.DeliveryStartDate = stamp;
            }
        }
        else
        {
            if (to < (int)JobStage.Delivery)
            {
                job.DeliveryStartDate = null;
            }

            if (to < (int)JobStage.Construction)
            {
                job.ConstructionStartDate = null;
                ClearStepsAfter(job, ConstructionStep.Released);
            }
        }

        if (stage == JobStage.Finished)
        {
            // An already-finished job being converted keeps the end date it has.
            if (!job.Completed)
            {
                job.EndDate = today;
            }

            job.Completed = true;
        }
        else
        {
            job.Completed = false;
            job.EndDate = today;
        }
    }

    /// <summary>The step a job in Construction is in: the latest one with a date, else Released.</summary>
    public static ConstructionStep GetStep(Job job) =>
        job.AssemblyStartDate is not null ? ConstructionStep.FinalAssembly
        : job.FinishingStartDate is not null ? ConstructionStep.Finishing
        : job.ManufacturingStartDate is not null ? ConstructionStep.Manufacturing
        : ConstructionStep.Released;

    /// <summary>
    /// How far through the shop a job is, for sorting; higher is further along. Any completed job
    /// counts as finished. An unfinished job without phases has no known progress, so it ranks
    /// below Design.
    /// </summary>
    public static int GetProgress(Job job)
    {
        const int stepCount = (int)ConstructionStep.FinalAssembly + 1;
        var stage = job.Completed ? JobStage.Finished : GetStage(job);
        return stage switch
        {
            JobStage.Prospect => 0,
            JobStage.NoPhases => 1,
            JobStage.Design => 2,
            JobStage.Construction => 3 + (int)GetStep(job),
            JobStage.Delivery => 3 + stepCount,
            _ => 4 + stepCount
        };
    }

    /// <summary>
    /// Orders jobs with equal <see cref="GetProgress"/>, earliest first: when the job entered the
    /// stage or step it is in, or its end date if it is finished or has no phases.
    /// </summary>
    public static DateTime GetProgressDate(Job job)
    {
        if (job.Completed || job.Phase is null)
        {
            return job.EndDate;
        }

        var entered = job.Phase switch
        {
            JobPhase.Construction => job.AssemblyStartDate ?? job.FinishingStartDate
                ?? job.ManufacturingStartDate ?? job.ConstructionStartDate,
            JobPhase.Delivery => job.DeliveryStartDate,
            _ => null
        };
        return entered ?? job.StartDate;
    }

    /// <summary>
    /// Moves a job in Construction to another step. The step gets today's date unless it already
    /// has one, and the dates of the steps after it are cleared. Steps skipped stay without a date.
    /// </summary>
    public static void ChangeStep(Job job, ConstructionStep step, DateTime today)
    {
        if (job.Phase != JobPhase.Construction || step == GetStep(job))
        {
            return;
        }

        ClearStepsAfter(job, step);
        var stamp = DateMath.Max(today.Date, job.StartDate.Date);
        switch (step)
        {
            case ConstructionStep.Manufacturing:
                job.ManufacturingStartDate ??= stamp;
                break;
            case ConstructionStep.Finishing:
                job.FinishingStartDate ??= stamp;
                break;
            case ConstructionStep.FinalAssembly:
                job.AssemblyStartDate ??= stamp;
                break;
        }
    }

    private static void ClearStepsAfter(Job job, ConstructionStep step)
    {
        if (step < ConstructionStep.Manufacturing)
        {
            job.ManufacturingStartDate = null;
        }

        if (step < ConstructionStep.Finishing)
        {
            job.FinishingStartDate = null;
        }

        if (step < ConstructionStep.FinalAssembly)
        {
            job.AssemblyStartDate = null;
        }
    }

    // Finished is Delivery plus Completed; NoPhases is handled before this is called.
    private static JobPhase PhaseOf(JobStage stage) => stage switch
    {
        JobStage.Prospect => JobPhase.Prospect,
        JobStage.Design => JobPhase.Design,
        JobStage.Construction => JobPhase.Construction,
        _ => JobPhase.Delivery
    };

    /// <summary>
    /// How many days the job spent in a phase, or null if it hasn't completed that phase yet (or
    /// skipped it, spending no days there) and so has no finished length to report.
    /// </summary>
    public static int? GetCompletedPhaseDays(Job job, JobPhase phase, DateTime today)
    {
        var stage = GetStage(job);
        var completed = phase switch
        {
            JobPhase.Design => stage >= JobStage.Construction,
            JobPhase.Construction => stage >= JobStage.Delivery,
            JobPhase.Delivery => stage == JobStage.Finished,
            _ => false
        };
        if (!completed)
        {
            return null;
        }

        var days = GetSegments(job, today).FirstOrDefault(s => s.Phase == phase)?.Days ?? 0;
        return days > 0 ? days : null;
    }

    /// <summary>Moves the seam that starts <paramref name="phase"/> (Construction or Delivery) to another day.</summary>
    public static void SetPhaseStart(Job job, JobPhase phase, DateTime date)
    {
        switch (phase)
        {
            case JobPhase.Construction:
                job.ConstructionStartDate = date.Date;
                break;
            case JobPhase.Delivery:
                job.DeliveryStartDate = date.Date;
                break;
        }
    }

    /// <summary>
    /// The colored stretches to draw for a phased job. Empty for jobs without phases and for
    /// Prospects (placeholders with nothing on the timeline). A job still in progress runs up to
    /// and including today. Dates that were edited into an impossible order are clamped rather
    /// than rejected, and zero-length phases are left out.
    /// </summary>
    public static IReadOnlyList<PhaseSegment> GetSegments(Job job, DateTime today)
    {
        if (job.Phase is null or JobPhase.Prospect)
        {
            return [];
        }

        var start = job.StartDate.Date;
        var end = (job.Completed ? job.EndDate.Date : DateMath.Max(today.Date, start)).AddDays(1);

        var seam1 = end;
        var seam2 = end;
        if (job.Phase is JobPhase.Construction or JobPhase.Delivery)
        {
            seam1 = job.ConstructionStartDate?.Date ?? start;
            seam2 = job.Phase == JobPhase.Delivery ? job.DeliveryStartDate?.Date ?? seam1 : end;
        }

        seam1 = DateMath.Clamp(seam1, start, end);
        seam2 = DateMath.Clamp(seam2, seam1, end);

        var segments = new List<PhaseSegment>(3);
        AddIfNotEmpty(segments, JobPhase.Design, start, seam1);
        AddIfNotEmpty(segments, JobPhase.Construction, seam1, seam2);
        AddIfNotEmpty(segments, JobPhase.Delivery, seam2, end);
        return segments;
    }

    /// <summary>
    /// Splits the Construction stretch of <see cref="GetSegments"/> into its steps. Dates in an
    /// impossible order are clamped the same way, and zero-length steps are left out. A job past
    /// Construction without any step dates gives one stretch without a step.
    /// </summary>
    public static IReadOnlyList<StepSegment> GetStepSegments(Job job, PhaseSegment construction)
    {
        var current = GetStep(job);
        if (current == ConstructionStep.Released && job.Phase != JobPhase.Construction)
        {
            return [new StepSegment(null, construction.Start, construction.EndExclusive)];
        }

        var segments = new List<StepSegment>(4);
        var step = ConstructionStep.Released;
        var start = construction.Start;
        foreach (var (next, date) in new[]
        {
            (ConstructionStep.Manufacturing, job.ManufacturingStartDate),
            (ConstructionStep.Finishing, job.FinishingStartDate),
            (ConstructionStep.FinalAssembly, job.AssemblyStartDate)
        })
        {
            if (date is not { } d)
            {
                continue;
            }

            var seam = DateMath.Clamp(d.Date, start, construction.EndExclusive);
            if (seam > start)
            {
                segments.Add(new StepSegment(step, start, seam));
            }

            step = next;
            start = seam;
        }

        if (construction.EndExclusive > start)
        {
            segments.Add(new StepSegment(step, start, construction.EndExclusive));
        }

        return segments;
    }

    private static void AddIfNotEmpty(List<PhaseSegment> segments, JobPhase phase, DateTime start, DateTime endExclusive)
    {
        if (endExclusive > start)
        {
            segments.Add(new PhaseSegment(phase, start, endExclusive));
        }
    }

}
