using System.Collections.Concurrent;

namespace Any360Launcher.Core;

/// <summary>A long task (download, disc copy) as the client polls it.</summary>
public sealed record JobView(string TitleId, string Kind, string Phase, long Done, long Total, string Status, string? Message);

/// <summary>What a running job reports.</summary>
public sealed class JobProgress
{
    private long _done;

    public string Phase { get; set; } = "";

    public long Total { get; set; }

    public long Done => Interlocked.Read(ref _done);

    public void Add(long bytes) => Interlocked.Add(ref _done, bytes);

    public void Restart(string phase, long total)
    {
        Phase = phase;
        Total = total;
        Interlocked.Exchange(ref _done, 0);
    }
}

/// <summary>One job per title at a time, run in the background; finished ones stay visible until the next.</summary>
public sealed class JobRegistry
{
    private sealed class Job
    {
        public required string Kind;
        public readonly JobProgress Progress = new();
        public readonly CancellationTokenSource Cancel = new();
        public string Status = "running";
        public string? Message;
        public Task Task = Task.CompletedTask;
    }

    private readonly ConcurrentDictionary<string, Job> _jobs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Starts a job; null when the title already has one running.</summary>
    public string? Start(string titleId, string kind, Func<JobProgress, CancellationToken, Task<string>> work)
    {
        if (_jobs.TryGetValue(titleId, out var current) && current.Status == "running")
        {
            return "Une opération est déjà en cours pour ce jeu.";
        }

        var job = new Job { Kind = kind };
        _jobs[titleId] = job;
        job.Task = Task.Run(async () =>
        {
            try
            {
                job.Message = await work(job.Progress, job.Cancel.Token);
                job.Status = "done";
            }
            catch (OperationCanceledException)
            {
                job.Status = "cancelled";
                job.Message = "Annulé.";
            }
            catch (Exception e)
            {
                job.Status = "error";
                job.Message = e.Message;
                Console.Error.WriteLine($"[jobs] {kind} {titleId}: {e}");
            }
        });
        return null;
    }

    public JobView? Get(string titleId) =>
        _jobs.TryGetValue(titleId, out var job)
            ? new JobView(titleId, job.Kind, job.Progress.Phase, job.Progress.Done, job.Progress.Total, job.Status, job.Message)
            : null;

    public List<JobView> All() => [.. _jobs.Keys.Select(Get).OfType<JobView>()];

    public bool Cancel(string titleId)
    {
        if (_jobs.TryGetValue(titleId, out var job) && job.Status == "running")
        {
            job.Cancel.Cancel();
            return true;
        }

        return false;
    }

    /// <summary>For tests: waits for a title's job to end.</summary>
    public Task WaitAsync(string titleId) => _jobs.TryGetValue(titleId, out var job) ? job.Task : Task.CompletedTask;
}
