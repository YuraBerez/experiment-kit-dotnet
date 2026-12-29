using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.AspNetCore.Tests;

/// <summary>Scenarios S-API-1 to S-API-9 and S-API-12.</summary>
public sealed class EndpointTests
{
    private const string Key = SharedExample.Key;

    [Fact]
    public async Task S_API_1_authenticated_user_gets_assignment_without_exposure()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(EndpointHost.Get("/experiments/assignments"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(json.RootElement.GetProperty("assignments").EnumerateArray());
        Assert.Equal("control", item.GetProperty("variant").GetString());
        Assert.Equal("checkout-button-color:1:control:user-42", item.GetProperty("deduplicationKey").GetString());
        Assert.Empty(host.Sink.Events);
    }

    [Theory]
    [InlineData("/experiments/assignments")]
    [InlineData("/experiments/assignments/checkout-button-color")]
    public async Task S_API_2_anonymous_call_without_AllowAnonymous_gives_401(string path)
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(EndpointHost.Get(path, user: null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task S_API_2_post_exposures_without_authentication_gives_401()
    {
        await using var host = await EndpointHost.StartAsync(options: o => o.MapExposureEndpoint = true, seed: SharedExample.Running());

        using var response = await host.Client.PostAsync("/experiments/exposures", Body(Key, "control"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("?track=false", 0)]
    [InlineData("?track=FALSE", 0)]
    [InlineData("?track=true", 1)]
    public async Task S_API_3_single_endpoint_sends_exposure_unless_track_is_false(string? query, int expected)
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(EndpointHost.Get($"/experiments/assignments/{Key}{query}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, host.Sink.Events.Count);
        if (expected == 1)
        {
            Assert.Equal("checkout-button-color:1:control:user-42", host.Sink.Events[0].DeduplicationKey);
        }
    }

    [Fact]
    public async Task S_API_4_exposure_with_the_assigned_variant_gives_204_and_one_exposure()
    {
        await using var host = await EndpointHost.StartAsync(options: o => o.MapExposureEndpoint = true, seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(Post(host, Body(Key, "control")));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Single(host.Sink.Events);
        Assert.Equal("control", host.Sink.Events[0].VariantKey);
    }

    [Theory]
    [InlineData(Key, "green")]
    [InlineData("missing", "control")]
    public async Task S_API_4_exposure_with_another_variant_gives_409_problem_and_no_exposure(string experiment, string variant)
    {
        await using var host = await EndpointHost.StartAsync(options: o => o.MapExposureEndpoint = true, seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(Post(host, Body(experiment, variant)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Empty(host.Sink.Events);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"experiment":"checkout-button-color"}""")]
    [InlineData("""{"experiment":"","variant":"control"}""")]
    [InlineData("not json")]
    public async Task S_API_4_exposure_with_an_invalid_body_gives_400(string body)
    {
        await using var host = await EndpointHost.StartAsync(options: o => o.MapExposureEndpoint = true, seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(Post(host, new StringContent(body, System.Text.Encoding.UTF8, "application/json")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task S_API_4_exposure_with_a_body_that_is_not_json_content_gives_the_documented_400()
    {
        await using var host = await EndpointHost.StartAsync(options: o => o.MapExposureEndpoint = true, seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(Post(host, new StringContent("experiment=a", System.Text.Encoding.UTF8, "text/plain")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task S_API_4_exposure_endpoint_is_not_mapped_by_default()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(Post(host, Body(Key, "control")));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task S_API_6_resolver_without_subject_gives_400_problem_details()
    {
        await using var host = await EndpointHost.StartAsync(
            configure: b => b.AddSubjectResolver<NoSubjectResolver>(),
            options: o => o.MapExposureEndpoint = true,
            seed: SharedExample.Running());

        foreach (var request in new[]
        {
            EndpointHost.Get("/experiments/assignments"),
            EndpointHost.Get($"/experiments/assignments/{Key}"),
            Post(host, Body(Key, "control")),
        })
        {
            using var response = await host.Client.SendAsync(request);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            Assert.Null(response.Headers.ETag);
        }
    }

    [Fact]
    public async Task S_API_6_subject_id_longer_than_256_characters_gives_400()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(EndpointHost.Get("/experiments/assignments", new string('a', 257)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task S_API_7_golden_list_body_is_byte_for_byte()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(EndpointHost.Get("/experiments/assignments"));

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Golden.Read("assignments-list.json"), await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task S_API_7_golden_single_body_for_a_subject_that_is_not_targeted()
    {
        var experiment = SharedExample.Running() with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])],
        };
        await using var host = await EndpointHost.StartAsync(seed: experiment);

        using var response = await host.Client.SendAsync(EndpointHost.Get($"/experiments/assignments/{Key}"));

        Assert.Equal(Golden.Read("assignment-not-targeted.json"), await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task S_API_7_golden_single_body_for_a_subject_that_is_in_the_experiment()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(EndpointHost.Get($"/experiments/assignments/{Key}?track=false"));

        Assert.Equal(Golden.Read("assignment-in-experiment.json"), await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task S_API_7_golden_single_body_for_a_forced_subject()
    {
        var experiment = SharedExample.Running() with
        {
            ForcedVariants = new Dictionary<string, string> { ["user-42"] = "green" },
        };
        await using var host = await EndpointHost.StartAsync(seed: experiment);

        using var response = await host.Client.SendAsync(EndpointHost.Get($"/experiments/assignments/{Key}?track=false"));

        Assert.Equal(Golden.Read("assignment-forced.json"), await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(AssignmentReason.NotFound, "notFound")]
    [InlineData(AssignmentReason.Forced, "forced")]
    [InlineData(AssignmentReason.NotRunning, "notRunning")]
    [InlineData(AssignmentReason.NotTargeted, "notTargeted")]
    [InlineData(AssignmentReason.NotInTraffic, "notInTraffic")]
    [InlineData(AssignmentReason.Assigned, "assigned")]
    [InlineData(AssignmentReason.Unavailable, "unavailable")]
    public void S_API_7_each_reason_has_its_wire_string(AssignmentReason reason, string expected)
    {
        Assert.Equal(expected, AssignmentJson.ReasonName(reason));
        var body = AssignmentJson.WriteSingle(new ExperimentAssignment("k", null, null, reason, null));
        using var json = JsonDocument.Parse(body);
        Assert.Equal(expected, json.RootElement.GetProperty("reason").GetString());
    }

    [Fact]
    public void S_API_7_every_reason_value_is_covered()
    {
        foreach (var reason in Enum.GetValues<AssignmentReason>())
        {
            Assert.NotEmpty(AssignmentJson.ReasonName(reason));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => AssignmentJson.ReasonName((AssignmentReason)99));
    }

    [Fact]
    public async Task S_API_7_payload_is_raw_json_and_a_missing_payload_is_null()
    {
        var experiment = SharedExample.Running(greenPayload: null) with
        {
            ForcedVariants = new Dictionary<string, string> { ["user-42"] = "green" },
        };
        await using var host = await EndpointHost.StartAsync(seed: experiment);

        using var response = await host.Client.SendAsync(EndpointHost.Get("/experiments/assignments"));

        Assert.Equal(
            """{"assignments":[{"experiment":"checkout-button-color","variant":"green","payload":null,"reason":"forced","deduplicationKey":"checkout-button-color:1:green:user-42"}]}""",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task S_API_8_anonymous_with_default_resolver_gives_400_whatever_the_headers()
    {
        await using var host = await EndpointHost.StartAsync(allowAnonymous: true, seed: SharedExample.Running());
        using var request = EndpointHost.Get("/experiments/assignments", user: null);
        request.Headers.Add("X-Client-Platform", "ios");
        request.Headers.Add("X-Device-Token", "token-7");

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task S_API_9_anonymous_with_host_resolver_gets_the_subject_of_the_token()
    {
        await using var host = await EndpointHost.StartAsync(
            configure: b => b.AddSubjectResolver<DeviceTokenResolver>(), allowAnonymous: true, seed: SharedExample.Running());
        using var valid = EndpointHost.Get("/experiments/assignments", user: null);
        valid.Headers.Add("X-Device-Token", "token-7");
        using var invalid = EndpointHost.Get("/experiments/assignments", user: null);
        invalid.Headers.Add("X-Device-Token", "wrong");

        using var ok = await host.Client.SendAsync(valid);
        using var bad = await host.Client.SendAsync(invalid);

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains("checkout-button-color:1:", await ok.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.EndsWith(":device-7\"}]}", await ok.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task S_API_12_enrich_callback_adds_a_trusted_attribute_after_an_await()
    {
        var experiment = SharedExample.Running() with
        {
            Targeting = [new TargetingRule([new TargetingCondition("plan", TargetingOperator.In, ["premium"])])],
        };
        await using var host = await EndpointHost.StartAsync(
            options: o => o.EnrichSubject = async (_, subject, ct) =>
            {
                await Task.Delay(1, ct);
                subject.SetAttribute("plan", subject.Id == "user-42" ? "premium" : "free");
            },
            seed: experiment);

        using var premium = await host.Client.SendAsync(EndpointHost.Get("/experiments/assignments", "user-42"));
        using var free = await host.Client.SendAsync(EndpointHost.Get("/experiments/assignments", "user-43"));

        Assert.Contains(Key, await premium.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal("""{"assignments":[]}""", await free.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MapExperimentKit_accepts_a_resolver_that_needs_the_request_scope_and_does_not_create_it_at_startup()
    {
        await using var host = await EndpointHost.StartAsync(
            configure: b => b.Services.AddScoped<ScopedDependency>().AddScoped<ISubjectResolver, ScopedDependencyResolver>(),
            allowAnonymous: true,
            seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(EndpointHost.Get("/experiments/assignments", user: null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(":scoped-1\"}]}", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public void MapExperimentKit_without_AddEndpoints_throws_a_clear_error()
    {
        var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder();
        builder.Services.AddExperimentKit().UseInMemoryStore();
        var app = builder.Build();

        var ex = Assert.Throws<InvalidOperationException>(() => app.MapExperimentKit());

        Assert.Contains("AddEndpoints", ex.Message, StringComparison.Ordinal);
    }

    private static StringContent Body(string experiment, string variant) =>
        new(JsonSerializer.Serialize(new { experiment, variant }), System.Text.Encoding.UTF8, "application/json");

    private static HttpRequestMessage Post(EndpointHost host, HttpContent body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/experiments/exposures") { Content = body };
        request.Headers.Add("X-Test-User", "user-42");
        _ = host;
        return request;
    }
}
