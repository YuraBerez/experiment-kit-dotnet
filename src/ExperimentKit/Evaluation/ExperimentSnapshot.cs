namespace ExperimentKit;

/// <summary>An immutable snapshot of all experiments that are not stopped (spec R-49).</summary>
internal sealed class ExperimentSnapshot
{
    private readonly Dictionary<string, Experiment> byKey;

    /// <exception cref="ArgumentException">An experiment has a null key, or two experiments have the same key.</exception>
    public ExperimentSnapshot(IEnumerable<Experiment> experiments, string token)
    {
        Experiments = [.. experiments
            .Where(e => e is not null && e.Status != ExperimentStatus.Stopped)
            .OrderBy(e => e.Key, StringComparer.Ordinal)];
        byKey = Experiments.ToDictionary(e => e.Key, StringComparer.Ordinal);
        Token = token;
    }

    /// <summary>Gets the experiments, ordered by key.</summary>
    public IReadOnlyList<Experiment> Experiments { get; }

    /// <summary>Gets the change token that was read before the load.</summary>
    public string Token { get; }

    public Experiment? Find(string key) => byKey.GetValueOrDefault(key);
}
