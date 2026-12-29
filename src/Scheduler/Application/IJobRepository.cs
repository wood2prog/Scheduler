using Scheduler.Domain;

namespace Scheduler.Application;

public enum SaveStatus
{
    Saved,

    /// <summary>Nothing was written: the stored job is not the version the caller expected.</summary>
    Conflict,

    /// <summary>Nothing was written: the job is no longer stored.</summary>
    Missing
}

/// <param name="Current">On a conflict, the job as it is stored now.</param>
public sealed record SaveResult(SaveStatus Status, Job? Current = null);

public interface IJobRepository
{
    /// <param name="failFast">Give up quickly when the storage is busy instead of waiting for it.</param>
    IReadOnlyList<Job> GetAll(bool failFast = false);

    void Add(Job job);

    /// <param name="expected">Write only if the stored job still equals this; null skips the check.
    /// The check and the write are one step, so nothing can change in between.</param>
    SaveResult Update(Job job, Job? expected = null);

    /// <inheritdoc cref="Update"/>
    SaveResult Delete(int id, Job? expected = null);
}
