using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ExperimentKit.Tests.Fixtures;

/// <summary>
/// One simulated process: a service provider with ExperimentKit, a fake clock, a recording sink,
/// a recording logger and a scripted store over a store that other hosts can share.
/// </summary>
internal sealed class KitHost : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private KitHost(ServiceProvider provider, ScriptedStore store, FakeTimeProvider time, RecordingSink sink, RecordingLoggerProvider logs)
    {
        Provider = provider;
        Store = store;
        Time = time;
        Sink = sink;
        Logs = logs;
    }

    public ServiceProvider Provider { get; }

    public ScriptedStore Store { get; }

    public FakeTimeProvider Time { get; }

    public RecordingSink Sink { get; }

    public RecordingLoggerProvider Logs { get; }

    public IExperimentEvaluator Evaluator => Provider.GetRequiredService<IExperimentEvaluator>();

    public ExperimentSnapshotCache Cache => Provider.GetRequiredService<ExperimentSnapshotCache>();

    public IExperimentSnapshotRefresher Refresher => Provider.GetRequiredService<IExperimentSnapshotRefresher>();

    public static KitHost Create(
        IExperimentStore? shared = null,
        TimeSpan? interval = null,
        bool withSink = true,
        FakeTimeProvider? time = null,
        Action<ExperimentKitBuilder>? configure = null)
    {
        var services = new ServiceCollection();
        var logs = new RecordingLoggerProvider();
        services.AddLogging(b => b.AddProvider(logs).SetMinimumLevel(LogLevel.Trace));
        time ??= new FakeTimeProvider(Start);
        services.AddSingleton<TimeProvider>(time);
        var store = new ScriptedStore(shared ?? new InMemoryExperimentStore());
        var builder = services.AddExperimentKit(o => o.ChangeCheckInterval = interval ?? TimeSpan.FromSeconds(10));
        builder.Services.AddSingleton<IExperimentStore>(store);
        if (withSink)
        {
            builder.AddExposureSink<RecordingSink>();
        }

        configure?.Invoke(builder);
        var provider = services.BuildServiceProvider(validateScopes: true);
        var sink = withSink ? (RecordingSink)provider.GetRequiredService<IExposureSink>() : new RecordingSink();
        return new KitHost(provider, store, time, sink, logs);
    }

    public static async Task<KitHost> WithAsync(params Experiment[] experiments)
    {
        var host = Create();
        foreach (var experiment in experiments)
        {
            await host.Store.InsertAsync(experiment, CancellationToken.None);
        }

        return host;
    }

    /// <summary>Runs <paramref name="action"/> with a manager of a new scope.</summary>
    public async Task<T> ManageAsync<T>(Func<IExperimentManager, Task<T>> action)
    {
        await using var scope = Provider.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IExperimentManager>());
    }

    public Task<ExperimentAssignment> EvaluateAsync(string id, string key = SharedExample.Key, EvaluationOptions? options = null) =>
        Evaluator.EvaluateAsync(key, SharedExample.Subject(id), options);

    public ValueTask DisposeAsync() => Provider.DisposeAsync();
}
