using AdminKit;
using ExperimentKit.AdminKit.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.AdminKit.Tests;

/// <summary>The module services over a real manager and the in-memory store, with no UI.</summary>
internal sealed class ServiceHarness
{
    private readonly ServiceProvider provider;

    public ServiceHarness(string[] permissions, IEnumerable<Experiment>? seed = null, bool notifier = false)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IAdminAuthorization>(new FakeAccess(permissions));
        services.AddSingleton<IAdminAuditLog>(Audit);
        services.AddSingleton(new ExperimentKitAdminOptions());
        var kit = services.AddExperimentKit().UseInMemoryStore(seed);
        services.AddSingleton<IExposureSink>(Sink);
        if (notifier)
        {
            services.AddSingleton(Log);
            kit.AddAssignmentsChangedNotifier<RecordingNotifier>();
        }

        services.AddScoped<ExperimentAdminService>();
        services.AddScoped<ForcedVariantService>();
        provider = services.BuildServiceProvider();
    }

    public RecordingAudit Audit { get; } = new();

    public RecordingSink Sink { get; } = new();

    public NotifierLog Log { get; } = new();

    public IExperimentManager Manager => provider.GetRequiredService<IExperimentManager>();

    public ExperimentAdminService Admin => provider.GetRequiredService<ExperimentAdminService>();

    public ForcedVariantService Forced => provider.GetRequiredService<ForcedVariantService>();

    public IExperimentEvaluator Evaluator => provider.GetRequiredService<IExperimentEvaluator>();
}
