using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ExperimentKit.Tests.DependencyInjection;

public class RegistrationTests
{
    private static ServiceCollection NewServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        return services;
    }

    [Fact]
    public async Task UseInMemoryStore_gives_a_working_manager()
    {
        var services = NewServices();
        services.AddExperimentKit().UseInMemoryStore();
        await using var provider = services.BuildServiceProvider(validateScopes: true);

        await using (var scope = provider.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IExperimentManager>();
            await manager.CreateAsync(SharedExample.Definition());
        }

        await using var other = provider.CreateAsyncScope();
        var list = await other.ServiceProvider.GetRequiredService<IExperimentManager>().ListAsync();
        Assert.Equal(SharedExample.Key, Assert.Single(list).Key);
    }

    [Fact]
    public async Task UseInMemoryStore_starts_with_the_seed()
    {
        var services = NewServices();
        services.AddExperimentKit().UseInMemoryStore([SharedExample.Running()]);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var found = await scope.ServiceProvider.GetRequiredService<IExperimentManager>().GetAsync(SharedExample.Key);

        Assert.Equal(ExperimentStatus.Running, found?.Status);
    }

    [Fact]
    public void Without_a_store_resolving_the_manager_gives_a_clear_message()
    {
        var services = NewServices();
        services.AddExperimentKit();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var error = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IExperimentManager>());

        Assert.Contains("UseInMemoryStore", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Options_have_the_default_interval_of_10_seconds()
    {
        var services = NewServices();
        services.AddExperimentKit().UseInMemoryStore();
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<ExperimentKitOptions>>().Value;

        Assert.Equal(TimeSpan.FromSeconds(10), options.ChangeCheckInterval);
    }

    [Fact]
    public void Options_accept_the_minimum_interval_of_one_second()
    {
        var services = NewServices();
        services.AddExperimentKit(o => o.ChangeCheckInterval = TimeSpan.FromSeconds(1)).UseInMemoryStore();
        using var provider = services.BuildServiceProvider();

        Assert.Equal(TimeSpan.FromSeconds(1), provider.GetRequiredService<IOptions<ExperimentKitOptions>>().Value.ChangeCheckInterval);
    }

    [Fact]
    public void An_interval_below_one_second_fails_the_options_validation()
    {
        var services = NewServices();
        services.AddExperimentKit(o => o.ChangeCheckInterval = TimeSpan.FromMilliseconds(999)).UseInMemoryStore();
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<ExperimentKitOptions>>().Value);
    }

    [Fact]
    public void An_interval_below_one_second_fails_at_start()
    {
        var services = NewServices();
        services.AddExperimentKit(o => o.ChangeCheckInterval = TimeSpan.Zero).UseInMemoryStore();
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
    }

    [Fact]
    public void A_second_AddExperimentKit_call_does_not_register_the_manager_twice()
    {
        var services = NewServices();
        services.AddExperimentKit().UseInMemoryStore();
        services.AddExperimentKit();

        Assert.Single(services, d => d.ServiceType == typeof(IExperimentManager));
        Assert.Single(services, d => d.ServiceType == typeof(IExperimentStore));
    }

    [Fact]
    public void The_manager_uses_a_registered_time_provider()
    {
        var services = NewServices();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(DateTimeOffset.UnixEpoch));
        services.AddExperimentKit().UseInMemoryStore();

        Assert.Single(services, d => d.ServiceType == typeof(TimeProvider));
    }

    [Fact]
    public void The_builder_needs_a_service_collection()
    {
        Assert.Throws<ArgumentNullException>(() => new ExperimentKitBuilder(null!));
        Assert.Throws<ArgumentNullException>(() => ExperimentKitServiceCollectionExtensions.AddExperimentKit(null!));
        Assert.Throws<ArgumentNullException>(() => ExperimentKitBuilderExtensions.UseInMemoryStore(null!));
    }
}
