using AdminKit;
using ExperimentKit.AdminKit.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor.Services;

namespace ExperimentKit.AdminKit.Tests;

/// <summary>
/// A bUnit context with the module services, a real manager over the in-memory store, a fake
/// authorization and a recording audit log. Call <see cref="Start"/> before the first render.
/// </summary>
public abstract class ModuleContext : BunitContext, IAsyncLifetime
{
    private readonly NotifierLog notifierLog = new();

    // MudBlazor services (the key interceptor) implement only IAsyncDisposable, so the context disposes
    // asynchronously; a synchronous dispose of the provider would throw.
    public Task InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    internal RecordingAudit Audit { get; } = new();

    internal RecordingSink Sink { get; } = new();

    internal List<AssignmentsChangedEvent> Changes => notifierLog.Events;

    protected ModuleContext()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSupplyValueFromQueryProvider();
        Services.AddLocalization();
        Services.AddOptions<AdminKitOptions>();
        Services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
    }

    internal void Start(string[] permissions, IEnumerable<Experiment>? seed = null, bool notifier = false, Action<ExperimentKitAdminOptions>? configure = null)
    {
        var options = new ExperimentKitAdminOptions();
        configure?.Invoke(options);
        Services.AddSingleton<IAdminAuthorization>(new FakeAccess(permissions));
        Services.AddSingleton<IAdminAuditLog>(Audit);
        Services.AddSingleton(options);
        var kit = Services.AddExperimentKit(o => o.ChangeCheckInterval = TimeSpan.FromSeconds(30)).UseInMemoryStore(seed);
        Services.AddSingleton<IExposureSink>(Sink);
        if (notifier)
        {
            Services.AddSingleton(notifierLog);
            kit.AddAssignmentsChangedNotifier<RecordingNotifier>();
        }

        Services.AddScoped<ExperimentReadService>();
        Services.AddScoped<ExperimentAdminService>();
        Services.AddScoped<ForcedVariantService>();
    }

    /// <summary>Reads an experiment from the store (a helper, so a test does not block on a task).</summary>
    internal Experiment? Stored(string key = "checkout-button-color") => Manager.GetAsync(key).GetAwaiter().GetResult();

    /// <summary>Pauses an experiment behind the back of an open page.</summary>
    internal void PauseBehindThePage(string key = "checkout-button-color") => Manager.PauseAsync(key).GetAwaiter().GetResult();

    internal IExperimentManager Manager => Services.GetRequiredService<IExperimentManager>();

}
