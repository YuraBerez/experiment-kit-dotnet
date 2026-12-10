using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace ExperimentKit.Tests.Management;

/// <summary>A manager over an in-memory store and a clock that the test moves.</summary>
internal sealed class ManagerHarness
{
    public ManagerHarness()
    {
        Store = new InMemoryExperimentStore();
        Time = new FakeTimeProvider(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero));
        Manager = new ExperimentManager(Store, Time, NullLogger<ExperimentManager>.Instance);
    }

    public InMemoryExperimentStore Store { get; }

    public FakeTimeProvider Time { get; }

    public ExperimentManager Manager { get; }

    /// <summary>Creates the shared example as a draft and moves it to <paramref name="status"/>.</summary>
    public async Task<Experiment> SeedAsync(ExperimentStatus status, string key = SharedExample.Key)
    {
        var definition = SharedExample.Definition() with { Key = key, Salt = SharedExample.Salt };
        var experiment = await Manager.CreateAsync(definition);
        switch (status)
        {
            case ExperimentStatus.Running:
                return await Manager.StartAsync(key);
            case ExperimentStatus.Paused:
                await Manager.StartAsync(key);
                return await Manager.PauseAsync(key);
            case ExperimentStatus.Stopped:
                await Manager.StartAsync(key);
                return await Manager.StopAsync(key);
            default:
                return experiment;
        }
    }
}
