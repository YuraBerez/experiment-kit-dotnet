using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ExperimentKit;

/// <summary>The default <see cref="IExperimentEvaluator"/>. A singleton over the snapshot cache.</summary>
internal sealed class ExperimentEvaluator : IExperimentEvaluator
{
    private static readonly EvaluationOptions defaultOptions = new();

    private readonly ExperimentSnapshotCache cache;
    private readonly IExposureSink? sink;
    private readonly ExperimentKitMetrics metrics;
    private readonly TimeProvider time;
    private readonly ILogger logger;

    public ExperimentEvaluator(
        ExperimentSnapshotCache cache,
        IExposureSink sink,
        ExperimentKitMetrics metrics,
        TimeProvider time,
        ILogger<ExperimentEvaluator> logger,
        IServiceScopeFactory scopes,
        ExposureDeduplicationSettings? deduplication = null)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(scopes);
        this.cache = cache;
        this.metrics = metrics;
        this.time = time;
        this.logger = logger;

        // A start without a store fails here with the message of the store registration. Only the
        // resolve is the check: a store that fails on disposal, or that has only an async
        // disposal, must not stop the start.
        var scope = scopes.CreateScope();
        try
        {
            _ = scope.ServiceProvider.GetRequiredService<IExperimentStore>();
        }
        finally
        {
            DisposeQuietly(scope);
        }

        if (sink is not NullExposureSink)
        {
            IExposureSink metered = new MeteredSink(sink, metrics);
            this.sink = deduplication is null ? metered : new DeduplicatingExposureSink(metered, deduplication, time);
        }
    }

    public async Task<ExperimentAssignment> EvaluateAsync(
        string key, ExperimentSubject subject, EvaluationOptions? options = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        CheckSubject(subject);

        var snapshot = await cache.GetAsync(ct).ConfigureAwait(false);
        if (snapshot?.Find(key) is not { } experiment)
        {
            // The key of the caller is not a tag: an unknown key would make a new time series.
            var reason = snapshot is null ? AssignmentReason.Unavailable : AssignmentReason.NotFound;
            metrics.Evaluated(ExperimentKitMetrics.UnknownExperiment, reason);
            return new ExperimentAssignment(key, null, null, reason, null);
        }

        var assignment = ExperimentAssigner.Assign(experiment, subject);
        metrics.Evaluated(experiment.Key, assignment.Reason);
        if (assignment.InExperiment && (options ?? defaultOptions).TrackExposure)
        {
            await SendAsync(assignment, experiment.Epoch, subject, ct).ConfigureAwait(false);
        }

        return assignment;
    }

    public async Task<IReadOnlyList<ExperimentAssignment>> EvaluateAllAsync(ExperimentSubject subject, CancellationToken ct = default)
    {
        CheckSubject(subject);

        var snapshot = await cache.GetAsync(ct).ConfigureAwait(false);
        if (snapshot is null)
        {
            return [];
        }

        var result = new List<ExperimentAssignment>();
        foreach (var experiment in snapshot.Experiments)
        {
            var assignment = ExperimentAssigner.Assign(experiment, subject);
            metrics.Evaluated(experiment.Key, assignment.Reason);
            if (assignment.InExperiment)
            {
                result.Add(assignment);
            }
        }

        return result;
    }

    public Task TrackExposureAsync(ExperimentAssignment assignment, ExperimentSubject subject, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        CheckSubject(subject);
        if (!assignment.InExperiment)
        {
            return Task.CompletedTask;
        }

        return SendAsync(assignment, EpochOf(assignment, subject), subject, ct);
    }

    private static void DisposeQuietly(IServiceScope scope)
    {
        try
        {
            scope.Dispose();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The disposal does not tell if a store is registered.
        }
    }

    private static void CheckSubject(ExperimentSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentException.ThrowIfNullOrEmpty(subject.Id, nameof(subject));
        if (subject.Id.Length > ExperimentSubject.MaxIdLength)
        {
            throw new ArgumentException($"The subject ID is longer than {ExperimentSubject.MaxIdLength} characters.", nameof(subject));
        }
    }

    // The deduplication key is key:epoch:variantKey:subjectId (spec R-39). A key has no colon (spec R-2).
    private static int EpochOf(ExperimentAssignment assignment, ExperimentSubject subject)
    {
        var dedup = assignment.DeduplicationKey;
        var prefix = assignment.ExperimentKey + ":";
        var suffix = ":" + assignment.VariantKey + ":" + subject.Id;
        if (dedup is not null
            && dedup.Length > prefix.Length + suffix.Length
            && dedup.StartsWith(prefix, StringComparison.Ordinal)
            && dedup.EndsWith(suffix, StringComparison.Ordinal)
            && int.TryParse(
                dedup.AsSpan(prefix.Length, dedup.Length - prefix.Length - suffix.Length),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var epoch))
        {
            return epoch;
        }

        throw new ArgumentException("The deduplication key of the assignment is not for this experiment, variant and subject.", nameof(assignment));
    }

    private async Task SendAsync(ExperimentAssignment assignment, int epoch, ExperimentSubject subject, CancellationToken ct)
    {
        if (sink is null || assignment.VariantKey is not { } variantKey || assignment.DeduplicationKey is not { } dedup)
        {
            return;
        }

        var exposure = new ExposureEvent(
            assignment.ExperimentKey, epoch, variantKey, subject.Id, assignment.Reason, time.GetUtcNow(), dedup);
        try
        {
            await sink.OnExposureAsync(exposure, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Log.ExposureSinkFailed(logger, assignment.ExperimentKey, ex);
        }
    }

    // Counts the exposures that reach the host sink (spec R-66).
    private sealed class MeteredSink(IExposureSink inner, ExperimentKitMetrics metrics) : IExposureSink
    {
        public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct)
        {
            metrics.Exposed(exposure.ExperimentKey, exposure.VariantKey);
            return inner.OnExposureAsync(exposure, ct);
        }
    }
}
