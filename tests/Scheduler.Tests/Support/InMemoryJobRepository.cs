using Scheduler.Application;
using Scheduler.Domain;

namespace Scheduler.Tests.Support;

/// <summary>
/// A repository kept in memory. Like the SQLite one it hands out copies, so mutating a job
/// returned by <see cref="GetAll"/> never changes what is stored until Update is called.
/// </summary>
internal sealed class InMemoryJobRepository : IJobRepository
{
    private readonly List<Job> _jobs = [];
    private int _nextId = 1;

    public int UpdateCount { get; private set; }

    public IReadOnlyList<Job> GetAll(bool failFast = false) => _jobs.Select(TestJobs.Clone).ToList();

    public void Add(Job job)
    {
        var stored = TestJobs.Clone(job);
        stored.Id = _nextId++;
        _jobs.Add(stored);
    }

    public SaveResult Update(Job job, Job? expected = null)
    {
        UpdateCount++;
        return WriteIfUnchanged(job.Id, expected, index => _jobs[index] = TestJobs.Clone(job));
    }

    public SaveResult Delete(int id, Job? expected = null) =>
        WriteIfUnchanged(id, expected, _jobs.RemoveAt);

    private SaveResult WriteIfUnchanged(int id, Job? expected, Action<int> write)
    {
        var index = _jobs.FindIndex(j => j.Id == id);
        if (index < 0)
        {
            return new SaveResult(SaveStatus.Missing);
        }

        if (expected is not null && !_jobs[index].HasSameValues(expected))
        {
            return new SaveResult(SaveStatus.Conflict, TestJobs.Clone(_jobs[index]));
        }

        write(index);
        return new SaveResult(SaveStatus.Saved);
    }

    /// <summary>Adds a job and returns it as stored (with its assigned Id).</summary>
    public Job Seed(Job job)
    {
        Add(job);
        return _jobs[^1];
    }

    public Job Get(int id) => TestJobs.Clone(_jobs.Single(j => j.Id == id));
}
