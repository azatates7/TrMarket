using Microsoft.EntityFrameworkCore;
using Quartz;
using TrMarket.Data;
using TrMarket.Data.Entities;
using TrMarket.Logger.Notifications;

namespace TrMarket.Worker.Jobs;

/// <summary>
/// Records Worker job runs in JobRuns and e-mails the admin when a job throws.
/// </summary>
/// <remarks>
/// One Quartz listener for every job, so jobs only set context.Result to the number of records they processed.
/// - Stored: failed runs and runs with Result greater than zero; empty runs are skipped to keep the table small.
/// - Fail-open: a failed history write is logged and never fails the job.
/// - The admin sees the history at GET /v1/admin/job-runs.
/// </remarks>
/// <param name="scopes">Creates a scope per write, because the listener is a singleton and the DbContext is scoped.</param>
/// <param name="notifier">Admin error notifier.</param>
/// <param name="logger">Logger.</param>
public sealed class JobRunListener(IServiceScopeFactory scopes, IErrorNotifier notifier, ILogger<JobRunListener> logger) : IJobListener
{
    private const int MaxErrorLength = 2000;

    public string Name => nameof(JobRunListener);

    /// <inheritdoc />
    public Task JobToBeExecuted(IJobExecutionContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task JobExecutionVetoed(IJobExecutionContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>
    /// Notifies on failure and stores the run when it failed or processed records.
    /// </summary>
    /// <param name="context">The finished job's context; Result holds the processed count.</param>
    /// <param name="jobException">Quartz's wrapper around the job's exception, or null on success.</param>
    /// <param name="cancellationToken">Cancellation token; not used for the write, so a run finishing at shutdown is still recorded.</param>
    /// <returns>A task that completes when the run is recorded.</returns>
    public async Task JobWasExecuted(IJobExecutionContext context, JobExecutionException? jobException, CancellationToken cancellationToken = default)
    {
        var job = context.JobDetail.Key.Name;
        var processed = context.Result is int count ? count : 0;
        var error = jobException?.InnerException ?? jobException;

        if (error is not null)
        {
            Notify(job, context, error);
        }

        if (error is null && processed == 0)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MarketDbContext>();
            db.JobRuns.Add(new JobRun
            {
                Job = job,
                StartedAt = context.FireTimeUtc,
                FinishedAt = context.FireTimeUtc + context.JobRunTime,
                Succeeded = error is null,
                Processed = processed,
                Error = error is null ? null : Truncate($"{error.GetType().Name}: {error.Message}")
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Job run of {Job} could not be recorded", job);
        }
    }

    private void Notify(string job, IJobExecutionContext context, Exception error)
    {
        try
        {
            notifier.Notify(new ErrorNotification(
                DateTimeOffset.UtcNow,
                "Job",
                "JOB",
                job,
                null,
                500,
                error.Message,
                error.GetType().FullName ?? error.GetType().Name,
                error.StackTrace,
                context.FireInstanceId));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error notification for job {Job} could not be queued", job);
        }
    }

    private static string Truncate(string text) => text.Length <= MaxErrorLength ? text : text[..MaxErrorLength];
}

/// <summary>
/// Deletes job runs older than 30 days, once a day.
/// </summary>
/// <param name="db">Database.</param>
/// <param name="time">Clock.</param>
[DisallowConcurrentExecution]
public sealed class JobRunRetentionJob(MarketDbContext db, TimeProvider time) : IJob
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <summary>
    /// Removes old rows and reports how many were deleted.
    /// </summary>
    /// <param name="context">Quartz execution context.</param>
    /// <returns>A task that completes when old rows are deleted.</returns>
    public async Task Execute(IJobExecutionContext context)
    {
        var cutoff = time.GetUtcNow() - Retention;
        context.Result = await db.JobRuns.Where(r => r.StartedAt < cutoff).ExecuteDeleteAsync(context.CancellationToken);
    }
}
