using System.Net;

namespace ExperimentKit.AspNetCore.Tests;

/// <summary>Scenarios S-API-13 to S-API-17 (the assignments tag and the conditional request).</summary>
public sealed class ConditionalRequestTests
{
    private const string Url = "/experiments/assignments";

    [Fact]
    public async Task S_API_13_tag_is_stable_and_is_22_base64url_characters_in_quotes()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());

        using var first = await host.Client.SendAsync(EndpointHost.Get(Url));
        using var second = await host.Client.SendAsync(EndpointHost.Get(Url));

        var tag = Tag(first);
        Assert.Equal(tag, Tag(second));
        Assert.Matches("^\"[A-Za-z0-9_-]{22}\"$", tag);
        Assert.Equal(Golden.Read("assignments-list.json"), await first.Content.ReadAsStringAsync());
        Assert.Equal(EntityTag.Compute(System.Text.Encoding.UTF8.GetBytes(Golden.Read("assignments-list.json"))), tag);
    }

    [Fact]
    public async Task S_API_13_a_400_response_has_no_tag()
    {
        await using var host = await EndpointHost.StartAsync(
            configure: b => b.AddSubjectResolver<NoSubjectResolver>(), seed: SharedExample.Running());

        using var response = await host.Client.SendAsync(EndpointHost.Get(Url));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(response.Headers.Contains("ETag"));
    }

    [Fact]
    public async Task S_API_14_matching_tag_gives_304_without_body_and_without_exposure()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());
        using var first = await host.Client.SendAsync(EndpointHost.Get(Url));
        var tag = Tag(first);

        using var response = await host.Client.SendAsync(Conditional(host, tag));

        Assert.Equal(HttpStatusCode.NotModified, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(tag, Tag(response));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task S_API_15_forced_variant_gives_200_with_a_new_tag_and_unrelated_changes_keep_the_304()
    {
        var other = SharedExample.Running("other-experiment") with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])],
        };
        await using var host = await EndpointHost.StartAsync(seed: [SharedExample.Running(), other]);
        using var first = await host.Client.SendAsync(EndpointHost.Get(Url));
        var tag = Tag(first);

        await host.WithManagerAsync(m => m.PauseAsync("other-experiment"));
        using var unrelated = await host.Client.SendAsync(Conditional(host, tag));
        Assert.Equal(HttpStatusCode.NotModified, unrelated.StatusCode);

        await host.WithManagerAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));
        using var changed = await host.Client.SendAsync(Conditional(host, tag));

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.NotEqual(tag, Tag(changed));
        var body = await changed.Content.ReadAsStringAsync();
        Assert.Contains("\"variant\":\"green\"", body, StringComparison.Ordinal);
        Assert.Contains("\"reason\":\"forced\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task S_API_15_payload_change_of_the_variant_of_the_subject_changes_the_tag()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());
        using var first = await host.Client.SendAsync(EndpointHost.Get(Url));
        var definition = new ExperimentDefinition
        {
            Key = SharedExample.Key,
            Name = "Checkout button color",
            TrafficBasisPoints = 10000,
            Variants = [new Variant("control", 5000, """{"color":"navy"}"""), new Variant("green", 5000, """{"color":"green"}""")],
        };

        await host.WithManagerAsync(m => m.UpdateAsync(definition));
        using var response = await host.Client.SendAsync(Conditional(host, Tag(first)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("navy", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{0}", HttpStatusCode.NotModified)]
    [InlineData("W/{0}", HttpStatusCode.NotModified)]
    [InlineData("\"other\", {0}", HttpStatusCode.NotModified)]
    [InlineData("{0},\"other\"", HttpStatusCode.NotModified)]
    [InlineData("*", HttpStatusCode.NotModified)]
    [InlineData("\"other\"", HttpStatusCode.OK)]
    [InlineData("", HttpStatusCode.OK)]
    [InlineData("NOQUOTES", HttpStatusCode.OK)]
    [InlineData("W/NOQUOTES", HttpStatusCode.OK)]
    public async Task S_API_16_tag_forms(string template, HttpStatusCode expected)
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());
        using var first = await host.Client.SendAsync(EndpointHost.Get(Url));
        var value = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, Tag(first));
        using var request = EndpointHost.Get(Url);
        request.Headers.TryAddWithoutValidation("If-None-Match", value);

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(Tag(first), Tag(response));
    }

    [Fact]
    public async Task S_API_17_set_and_remove_forced_variant_apply_to_the_next_request_at_once()
    {
        await using var host = await EndpointHost.StartAsync(seed: SharedExample.Running());
        using var first = await host.Client.SendAsync(EndpointHost.Get(Url));
        var tag = Tag(first);

        await host.WithManagerAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));
        using var forced = await host.Client.SendAsync(Conditional(host, tag));
        Assert.Equal(HttpStatusCode.OK, forced.StatusCode);
        Assert.NotEqual(tag, Tag(forced));

        await host.WithManagerAsync(m => m.RemoveForcedVariantAsync(SharedExample.Key, "user-42"));
        using var removed = await host.Client.SendAsync(Conditional(host, Tag(forced)));
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.NotEqual(Tag(forced), Tag(removed));
        Assert.Equal(tag, Tag(removed));
    }

    private static string Tag(HttpResponseMessage response) => response.Headers.GetValues("ETag").Single();

    private static HttpRequestMessage Conditional(EndpointHost host, string tag)
    {
        var request = EndpointHost.Get(Url);
        request.Headers.TryAddWithoutValidation("If-None-Match", tag);
        return request;
    }
}
