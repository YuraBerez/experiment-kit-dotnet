using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>A database of a provider test and the service provider that uses it. Each test has its own database.</summary>
internal abstract class ProviderDatabase : IDisposable
{
    protected ProviderDatabase(ServiceProvider services)
    {
        Services = services;
    }

    public ServiceProvider Services { get; }

    public IExperimentStore Store => Services.GetRequiredService<IExperimentStore>();

    /// <summary>The names of the tables in the default schema.</summary>
    public abstract Task<IReadOnlyList<string>> TablesAsync();

    /// <summary>The migration ids in the history table of the kit, in order.</summary>
    public abstract Task<IReadOnlyList<string>> HistoryAsync();

    /// <summary>Runs a SQL query that gives one number.</summary>
    public abstract Task<long> ScalarAsync(string sql);

    public void Dispose() => Services.Dispose();
}
