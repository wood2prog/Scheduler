using Scheduler.Domain;

namespace Scheduler.Application;

public enum JobSortOrder
{
    StartDate,
    EndDate,
    Name,

    /// <summary>Furthest through the shop first: finished, delivery, the construction steps backwards, design.</summary>
    Progress
}

public sealed class JobService
{
    private readonly IJobRepository _repository;
    private readonly TimeProvider _time;

    // Every job as stored when GetJobs last ran, before pins and before filtering.
    private IReadOnlyList<Job> _lastLoaded = [];

    /// <param name="time">The clock "today" comes from; the system clock unless a test supplies its own.</param>
    public JobService(IJobRepository repository, TimeProvider? time = null)
    {
        _repository = repository;
        _time = time ?? TimeProvider.System;
    }

    private DateTime Today => _time.GetLocalNow().Date;

    public IReadOnlyList<Job> GetJobs(JobSortOrder sortOrder, bool includeCompleted = true)
    {
        _lastLoaded = _repository.GetAll();
        var today = Today;
        var jobs = _lastLoaded
            .Where(j => includeCompleted || !j.Completed)
            .Select(j => ForDisplay(j, today))
            .ToList();

        // Prospects have nothing on the timeline yet, so they always sit below scheduled jobs,
        // ordered by delivery target (undated ones last), then by name.
        var scheduled = jobs.Where(j => j.Phase != JobPhase.Prospect);
        var prospects = jobs
            .Where(j => j.Phase == JobPhase.Prospect)
            .OrderBy(j => j.DeliveryTargetDate.HasValue ? 0 : 1)
            .ThenBy(j => j.DeliveryTargetDate)
            .ThenBy(j => j.Name, StringComparer.CurrentCultureIgnoreCase);

        var sorted = sortOrder switch
        {
            JobSortOrder.EndDate => scheduled.OrderBy(j => j.EndDate),
            JobSortOrder.Name => scheduled.OrderBy(j => j.Name, StringComparer.CurrentCultureIgnoreCase),
            JobSortOrder.Progress => scheduled
                .OrderByDescending(JobPhases.GetProgress)
                .ThenBy(j => JobPhases.GetProgressDate(j).Date)
                .ThenBy(j => j.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => scheduled.OrderBy(j => j.StartDate)
        };

        return sorted.Concat(prospects).ToList();
    }

    /// <summary>One job as of the last <see cref="GetJobs"/>, whether or not it was filtered out; null if it wasn't there.</summary>
    public Job? GetLoadedJob(int id) =>
        _lastLoaded.FirstOrDefault(j => j.Id == id) is { } job ? ForDisplay(job, Today) : null;

    /// <summary>
    /// Whether the stored jobs differ from what <see cref="GetJobs"/> last returned, i.e. another
    /// program changed them. Throws if the storage can't be read right now.
    /// </summary>
    public bool HasOutsideChanges()
    {
        var stored = _repository.GetAll(failFast: true);
        return stored.Count != _lastLoaded.Count
            || stored.Zip(_lastLoaded).Any(pair => !pair.First.HasSameValues(pair.Second));
    }

    // A copy with its pins applied, which remembers the stored version it came from.
    private static Job ForDisplay(Job stored, DateTime today)
    {
        var job = stored.Clone();
        job.Stored = stored;
        ApplyPins(job, today);
        return job;
    }

    // Pinned dates track the current day until the job is completed; completing it freezes
    // whatever dates it had at that point. A pinned start can overtake a fixed end as days
    // pass, so the end is pushed forward to keep the job at least one day long.
    private static void ApplyPins(Job job, DateTime today)
    {
        if (job.Completed)
        {
            return;
        }

        if (job.PinStartToToday)
        {
            job.StartDate = today;
        }

        if (job.PinEndToToday)
        {
            job.EndDate = today;
        }

        // An unfinished phased job is still running, so it always extends to today.
        if (job.Phase is not null)
        {
            job.EndDate = today;
        }

        if (job.EndDate < job.StartDate)
        {
            job.EndDate = job.StartDate;
        }
    }

    // Returns null when there are too few completed jobs for a meaningful curve. Pins never
    // apply to completed jobs, so their stored dates are final.
    public DurationReport? GetDurationReport() =>
        DurationReport.Build("Completed Job Durations",
            _repository.GetAll().Where(j => j.Completed).Select(DurationPoint.ForWholeJob));

    // One phase's lengths, over the jobs that have finished that phase (they needn't be finished
    // overall). Null when there are too few of them.
    public DurationReport? GetPhaseDurationReport(JobPhase phase)
    {
        var today = Today;
        var points = new List<DurationPoint>();
        foreach (var job in _repository.GetAll())
        {
            if (JobPhases.GetCompletedPhaseDays(job, phase, today) is { } days)
            {
                points.Add(new DurationPoint(job, days));
            }
        }

        return DurationReport.Build($"{phase} Phase Durations", points);
    }

    public void ChangeStage(Job job, JobStage stage) => JobPhases.ChangeStage(job, stage, Today);

    public void ChangeStep(Job job, ConstructionStep step) => JobPhases.ChangeStep(job, step, Today);

    public IReadOnlyList<PhaseSegment> GetSegments(Job job) => JobPhases.GetSegments(job, Today);

    // The saving methods below write only if the stored job is still the version this one was
    // loaded from (Job.Stored). To overwrite after a conflict, set Stored to the conflicting
    // version the user was told about and save again.

    public SaveResult MovePhaseStart(Job job, JobPhase phase, DateTime date)
    {
        JobPhases.SetPhaseStart(job, phase, date);
        return UpdateJob(job);
    }

    public void AddJob(Job job) => _repository.Add(job);

    public SaveResult UpdateJob(Job job) => _repository.Update(job, job.Stored);

    public SaveResult DeleteJob(Job job) => _repository.Delete(job.Id, job.Stored);
}
