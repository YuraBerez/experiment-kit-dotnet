using System.Security.Cryptography;
using Microsoft.Extensions.Logging;

namespace ExperimentKit;

/// <summary>The default <see cref="IExperimentManager"/>: all business rules of the management operations.</summary>
internal sealed partial class ExperimentManager : IExperimentManager
{
    private const string HexDigits = "0123456789abcdef";
    private const int SaltBytes = 8;

    private readonly IExperimentStore store;
    private readonly TimeProvider time;
    private readonly ILogger logger;

    public ExperimentManager(IExperimentStore store, TimeProvider time, ILogger<ExperimentManager> logger)
    {
        this.store = store;
        this.time = time;
        this.logger = logger;
    }

    public async Task<Experiment> CreateAsync(ExperimentDefinition definition, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ExperimentValidator.ThrowIfInvalid(definition);

        var now = time.GetUtcNow();
        var experiment = new Experiment
        {
            Key = definition.Key,
            Name = definition.Name,
            Description = definition.Description,
            Status = ExperimentStatus.Draft,
            Salt = definition.Salt ?? NewSalt(),
            Epoch = 1,
            TrafficBasisPoints = definition.TrafficBasisPoints,
            Variants = [.. definition.Variants],
            Targeting = [.. definition.Targeting],
            ForcedVariants = new Dictionary<string, string>(definition.ForcedVariants, StringComparer.Ordinal),
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await store.InsertAsync(experiment, ct).ConfigureAwait(false);
        LogChanged(experiment.Key, experiment.Version);
        return experiment;
    }

    public async Task<Experiment?> GetAsync(string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return await store.GetAsync(key, ct).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status = null, CancellationToken ct = default) =>
        store.ListAsync(status, ct);

    public async Task<Experiment> UpdateAsync(ExperimentDefinition definition, int? expectedVersion = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrEmpty(definition.Key, nameof(definition));

        var current = await LoadAsync(definition.Key, ct).ConfigureAwait(false);
        RequireNotStopped(current, "update");
        ExperimentValidator.ThrowIfInvalidUpdate(current, WithStoredSalt(current, definition));
        return await WriteAsync(current, Apply(current, definition), expectedVersion, ct).ConfigureAwait(false);
    }

    public Task<Experiment> StartAsync(string key, int? expectedVersion = null, CancellationToken ct = default) =>
        TransitionAsync(key, "start", [ExperimentStatus.Draft], ExperimentStatus.Running, expectedVersion, ct);

    public Task<Experiment> PauseAsync(string key, int? expectedVersion = null, CancellationToken ct = default) =>
        TransitionAsync(key, "pause", [ExperimentStatus.Running], ExperimentStatus.Paused, expectedVersion, ct);

    public Task<Experiment> ResumeAsync(string key, int? expectedVersion = null, CancellationToken ct = default) =>
        TransitionAsync(key, "resume", [ExperimentStatus.Paused], ExperimentStatus.Running, expectedVersion, ct);

    public Task<Experiment> StopAsync(string key, int? expectedVersion = null, CancellationToken ct = default) =>
        TransitionAsync(key, "stop", [ExperimentStatus.Running, ExperimentStatus.Paused], ExperimentStatus.Stopped, expectedVersion, ct);

    public async Task DeleteDraftAsync(string key, int? expectedVersion = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var current = await LoadAsync(key, ct).ConfigureAwait(false);
        if (current.Status != ExperimentStatus.Draft)
        {
            throw new InvalidExperimentStateException(key, current.Status, "delete");
        }

        CheckVersion(current, expectedVersion);
        await store.DeleteAsync(key, current.Version, ct).ConfigureAwait(false);
        LogChanged(key, current.Version);
    }

    public async Task<Experiment> SetForcedVariantAsync(
        string key, string subjectId, string variantKey, int? expectedVersion = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(subjectId);
        ArgumentNullException.ThrowIfNull(variantKey);

        var current = await LoadAsync(key, ct).ConfigureAwait(false);
        RequireNotStopped(current, "set forced variant");
        var forced = new Dictionary<string, string>(current.ForcedVariants, StringComparer.Ordinal) { [subjectId] = variantKey };
        var next = current with { ForcedVariants = forced };
        ExperimentValidator.ThrowIfInvalidUpdate(current, ToDefinition(next));
        return await WriteAsync(current, next, expectedVersion, ct).ConfigureAwait(false);
    }

    public async Task<Experiment> RemoveForcedVariantAsync(
        string key, string subjectId, int? expectedVersion = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(subjectId);

        var current = await LoadAsync(key, ct).ConfigureAwait(false);
        RequireNotStopped(current, "remove forced variant");
        if (!current.ForcedVariants.ContainsKey(subjectId))
        {
            CheckVersion(current, expectedVersion);
            return current;
        }

        var forced = new Dictionary<string, string>(current.ForcedVariants, StringComparer.Ordinal);
        forced.Remove(subjectId);
        return await WriteAsync(current, current with { ForcedVariants = forced }, expectedVersion, ct).ConfigureAwait(false);
    }

    public async Task<Experiment> ReshuffleAsync(string key, int? expectedVersion = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var current = await LoadAsync(key, ct).ConfigureAwait(false);
        if (current.Status is not (ExperimentStatus.Draft or ExperimentStatus.Paused))
        {
            throw new InvalidExperimentStateException(key, current.Status, "reshuffle");
        }

        string salt;
        do
        {
            salt = NewSalt();
        }
        while (string.Equals(salt, current.Salt, StringComparison.Ordinal));

        return await WriteAsync(current, current with { Salt = salt, Epoch = current.Epoch + 1 }, expectedVersion, ct)
            .ConfigureAwait(false);
    }

    public async Task<ExperimentPreview> PreviewAsync(string key, ExperimentSubject subject, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(subject);

        var experiment = await LoadAsync(key, ct).ConfigureAwait(false);
        var assignment = ExperimentAssigner.Assign(experiment, subject);
        return new ExperimentPreview(
            assignment,
            BucketHasher.GetBucket(experiment.Salt, experiment.Key, BucketHasher.AllocationPurpose, subject.Id),
            BucketHasher.GetBucket(experiment.Salt, experiment.Key, BucketHasher.VariantPurpose, subject.Id));
    }

    public ReassignmentEstimate EstimateReassignment(Experiment current, ExperimentDefinition proposed)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(proposed);

        ExperimentValidator.ThrowIfInvalidUpdate(current, WithStoredSalt(current, proposed));
        return ReassignmentEstimator.Estimate(current, Apply(current, proposed));
    }

    // An update ignores the salt of the definition, so it must not reject a malformed one.
    private static ExperimentDefinition WithStoredSalt(Experiment current, ExperimentDefinition definition) =>
        definition with { Salt = current.Salt };

    private static Experiment Apply(Experiment current, ExperimentDefinition definition) => current with
    {
        Name = definition.Name,
        Description = definition.Description,
        TrafficBasisPoints = definition.TrafficBasisPoints,
        Variants = [.. definition.Variants],
        Targeting = [.. definition.Targeting],
        ForcedVariants = new Dictionary<string, string>(definition.ForcedVariants, StringComparer.Ordinal),
    };

    private static ExperimentDefinition ToDefinition(Experiment experiment) => new()
    {
        Key = experiment.Key,
        Name = experiment.Name,
        Description = experiment.Description,
        TrafficBasisPoints = experiment.TrafficBasisPoints,
        Variants = experiment.Variants,
        Targeting = experiment.Targeting,
        ForcedVariants = experiment.ForcedVariants,
        Salt = experiment.Salt,
    };

    private static string NewSalt()
    {
        Span<byte> bytes = stackalloc byte[SaltBytes];
        RandomNumberGenerator.Fill(bytes);
        return string.Create(SaltBytes * 2, bytes.ToArray(), static (chars, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                chars[2 * i] = HexDigits[source[i] >> 4];
                chars[(2 * i) + 1] = HexDigits[source[i] & 0xF];
            }
        });
    }

    private static void RequireNotStopped(Experiment experiment, string operation)
    {
        if (experiment.Status == ExperimentStatus.Stopped)
        {
            throw new InvalidExperimentStateException(experiment.Key, experiment.Status, operation);
        }
    }

    private static void CheckVersion(Experiment current, int? expectedVersion)
    {
        if (expectedVersion is { } expected && expected != current.Version)
        {
            throw new ExperimentConcurrencyException(current.Key, expected);
        }
    }

    private async Task<Experiment> LoadAsync(string key, CancellationToken ct) =>
        await store.GetAsync(key, ct).ConfigureAwait(false) ?? throw new ExperimentNotFoundException(key);

    private async Task<Experiment> TransitionAsync(
        string key,
        string operation,
        ExperimentStatus[] allowedFrom,
        ExperimentStatus to,
        int? expectedVersion,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var current = await LoadAsync(key, ct).ConfigureAwait(false);
        if (!allowedFrom.Contains(current.Status))
        {
            throw new InvalidExperimentStateException(key, current.Status, operation);
        }

        var now = time.GetUtcNow();
        var next = current with
        {
            Status = to,
            StartedAt = current.StartedAt ?? (to == ExperimentStatus.Running ? now : null),
            StoppedAt = to == ExperimentStatus.Stopped ? now : current.StoppedAt,
        };
        var saved = await WriteAsync(current, next, expectedVersion, ct).ConfigureAwait(false);
        LogStatusChanged(key, current.Status, to);
        return saved;
    }

    private async Task<Experiment> WriteAsync(Experiment current, Experiment next, int? expectedVersion, CancellationToken ct)
    {
        CheckVersion(current, expectedVersion);
        var saved = next with { Version = current.Version + 1, UpdatedAt = time.GetUtcNow() };
        await store.UpdateAsync(saved, current.Version, ct).ConfigureAwait(false);
        LogChanged(saved.Key, saved.Version);
        return saved;
    }

    [LoggerMessage(EventId = 7010, Level = LogLevel.Information, Message = "The experiment {Key} changed status from {From} to {To}.")]
    private partial void LogStatusChanged(string key, ExperimentStatus from, ExperimentStatus to);

    [LoggerMessage(EventId = 7011, Level = LogLevel.Information, Message = "The experiment {Key} changed. Version: {Version}.")]
    private partial void LogChanged(string key, int version);
}
