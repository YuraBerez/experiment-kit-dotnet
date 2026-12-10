using System.Security.Claims;
using System.Text.Encodings.Web;
using ExperimentKit.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ExperimentKit.AspNetCore.Tests;

/// <summary>The shared example of spec section 5.</summary>
internal static class SharedExample
{
    public const string Key = "checkout-button-color";

    public static Experiment Running(string key = Key, string? greenPayload = """{"color":"green"}""") => new()
    {
        Key = key,
        Name = "Checkout button color",
        Status = ExperimentStatus.Running,
        Salt = "a1b2c3d4e5f60708",
        Epoch = 1,
        TrafficBasisPoints = 10000,
        Variants =
        [
            new Variant("control", 5000, """{"color":"blue"}"""),
            new Variant("green", 5000, greenPayload),
        ],
    };
}

/// <summary>An exposure sink that keeps each exposure.</summary>
internal sealed class RecordingSink : IExposureSink
{
    private readonly List<ExposureEvent> events = [];

    public IReadOnlyList<ExposureEvent> Events
    {
        get
        {
            lock (events)
            {
                return [.. events];
            }
        }
    }

    public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct)
    {
        lock (events)
        {
            events.Add(exposure);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// A test authentication scheme. The header <c>X-Test-User</c> is the user ID; without it the
/// request is anonymous. The header <c>X-Test-Claim</c> (<c>type=value</c>) gives the claim type.
/// </summary>
internal sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var user = Request.Headers["X-Test-User"].ToString();
        if (user.Length == 0)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var type = Request.Headers["X-Test-Claim"].ToString();
        var identity = new ClaimsIdentity([new Claim(type.Length == 0 ? "sub" : type, user)], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

/// <summary>A host that gives <c>device-7</c> for the device token <c>token-7</c> and no subject otherwise.</summary>
internal sealed class DeviceTokenResolver : ISubjectResolver
{
    public ValueTask<ExperimentSubject?> ResolveAsync(HttpContext context, CancellationToken ct) =>
        ValueTask.FromResult<ExperimentSubject?>(
            context.Request.Headers["X-Device-Token"] == "token-7" ? new ExperimentSubject("device-7") : null);
}

/// <summary>A resolver that never gives a subject.</summary>
internal sealed class NoSubjectResolver : ISubjectResolver
{
    public ValueTask<ExperimentSubject?> ResolveAsync(HttpContext context, CancellationToken ct) =>
        ValueTask.FromResult<ExperimentSubject?>(null);
}

/// <summary>A resolver that gives a subject with the given ID.</summary>
internal sealed class FixedResolver(string id) : ISubjectResolver
{
    public ValueTask<ExperimentSubject?> ResolveAsync(HttpContext context, CancellationToken ct) =>
        ValueTask.FromResult<ExperimentSubject?>(new ExperimentSubject(id));
}

/// <summary>A scoped service that a resolver needs. It has no value outside a request.</summary>
internal sealed class ScopedDependency(IHttpContextAccessor accessor)
{
    public string Id => accessor.HttpContext is null ? throw new InvalidOperationException("No request.") : "scoped-1";
}

/// <summary>A resolver that depends on the request scope.</summary>
internal sealed class ScopedDependencyResolver(ScopedDependency dependency) : ISubjectResolver
{
    public ValueTask<ExperimentSubject?> ResolveAsync(HttpContext context, CancellationToken ct) =>
        ValueTask.FromResult<ExperimentSubject?>(new ExperimentSubject(dependency.Id));
}

/// <summary>A running ASP.NET Core host on a loopback port with ExperimentKit, the in-memory store and a recording sink.</summary>
internal sealed class EndpointHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private EndpointHost(WebApplication app, RecordingSink sink, Uri address)
    {
        this.app = app;
        Sink = sink;
        Client = new HttpClient { BaseAddress = address };
    }

    public RecordingSink Sink { get; }

    public HttpClient Client { get; }

    public IServiceProvider Services => app.Services;

    public static async Task<EndpointHost> StartAsync(
        Action<ExperimentKitBuilder>? configure = null,
        Action<ExperimentKitEndpointOptions>? options = null,
        bool allowAnonymous = false,
        params Experiment[] seed)
    {
        var sink = new RecordingSink();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication(TestAuthHandler.SchemeName).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
        builder.Services.AddAuthorization();
        builder.Services.AddHttpContextAccessor();

        var kit = builder.Services.AddExperimentKit().UseInMemoryStore(seed).AddEndpoints(options);
        builder.Services.AddSingleton<IExposureSink>(sink);
        configure?.Invoke(kit);

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        var group = app.MapExperimentKit();
        if (allowAnonymous)
        {
            group.AllowAnonymous();
        }

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First(); // Kestrel fills the addresses at start.
        return new EndpointHost(app, sink, new Uri(address));
    }

    public static HttpRequestMessage Get(string path, string? user = "user-42")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (user is not null)
        {
            request.Headers.Add("X-Test-User", user);
        }

        return request;
    }

    public async Task<T> WithManagerAsync<T>(Func<IExperimentManager, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IExperimentManager>());
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
    }
}

internal static class Golden
{
    public static string Read(string name)
    {
        var assembly = typeof(Golden).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("." + name, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!; // The name came from the manifest of this assembly.
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
