using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace ExperimentKit.AspNetCore.Tests;

/// <summary>Scenarios S-API-5, S-API-10 and S-API-11 and the claim rules of R-57.</summary>
public sealed class ClaimsSubjectResolverTests
{
    [Fact]
    public async Task S_API_5_query_body_and_plain_header_never_set_a_custom_attribute()
    {
        var context = Context("user-42", "sub");
        context.Request.QueryString = new QueryString("?plan=premium");
        context.Request.Headers["X-Plan"] = "premium";
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream("""{"plan":"premium"}"""u8.ToArray());

        var subject = await Resolve(context);

        Assert.NotNull(subject);
        Assert.Empty(subject.Attributes);
    }

    [Fact]
    public async Task S_API_10_configured_platform_header_is_read_and_the_default_one_is_ignored()
    {
        var context = Context("user-42", "sub");
        context.Request.Headers["X-Os"] = "ios";
        context.Request.Headers["X-Client-Version"] = "2.3.0";
        context.Request.Headers["X-Client-Platform"] = "android";

        var subject = await Resolve(context, o => o.PlatformHeader = "X-Os");

        Assert.Equal("ios", subject!.Platform);
        Assert.Equal("2.3.0", subject.AppVersion);
    }

    [Fact]
    public async Task S_API_11_country_is_read_only_from_the_trusted_header()
    {
        var withoutOption = Context("user-42", "sub");
        withoutOption.Request.Headers["X-Country"] = "UA";
        withoutOption.Request.Headers["X-Geo-Country"] = "UA";
        var withOption = Context("user-42", "sub");
        withOption.Request.Headers["X-Geo-Country"] = "UA";

        Assert.Null((await Resolve(withoutOption))!.Country);
        Assert.Equal("UA", (await Resolve(withOption, o => o.TrustedCountryHeader = "X-Geo-Country"))!.Country);
    }

    [Fact]
    public async Task S_API_11_trusted_country_header_is_null_when_the_request_does_not_have_it()
    {
        Assert.Null((await Resolve(Context("user-42", "sub"), o => o.TrustedCountryHeader = "X-Geo-Country"))!.Country);
    }

    [Fact]
    public async Task Subject_id_comes_from_sub_and_else_from_name_identifier()
    {
        var both = Context("user-42", "sub");
        both.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "other"), new Claim("sub", "user-42")], "Test"));

        Assert.Equal("user-42", (await Resolve(both))!.Id);
        Assert.Equal("user-7", (await Resolve(Context("user-7", ClaimTypes.NameIdentifier)))!.Id);
    }

    [Fact]
    public async Task No_subject_without_authentication_or_without_an_id_claim()
    {
        var anonymous = new DefaultHttpContext();
        var noId = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "x")], "Test")) };
        var emptyId = Context(string.Empty, "sub");

        Assert.Null(await Resolve(anonymous));
        Assert.Null(await Resolve(noId));
        Assert.Null(await Resolve(emptyId));
    }

    [Fact]
    public async Task Enrich_callback_runs_last_and_can_set_every_attribute()
    {
        var context = Context("user-42", "sub");
        context.Request.Headers["X-Client-Platform"] = "web";

        var subject = await Resolve(context, o => o.EnrichSubject = (_, b, _) =>
        {
            b.Platform = "ios";
            b.SetAttribute("country", "UA").SetAttribute("appVersion", "3.0.0").SetAttribute("accountAgeDays", "40").SetAttribute("temp", "x").SetAttribute("temp", null);
            return ValueTask.CompletedTask;
        });

        Assert.Equal("ios", subject!.Platform);
        Assert.Equal("UA", subject.Country);
        Assert.Equal("3.0.0", subject.AppVersion);
        Assert.Equal("40", Assert.Single(subject.Attributes).Value);
    }

    [Fact]
    public async Task Build_subject_gives_an_anonymous_id_the_headers_and_the_enrich_callback()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Client-Platform"] = "ios";
        context.Request.Headers["X-Geo-Country"] = "UA";
        var options = new ExperimentKitEndpointOptions
        {
            TrustedCountryHeader = "X-Geo-Country",
            EnrichSubject = (_, b, _) =>
            {
                b.SetAttribute("plan", "free");
                return ValueTask.CompletedTask;
            },
        };

        var subject = await new ClaimsSubjectResolver(Options.Create(options)).BuildSubjectAsync(context, "device-1", CancellationToken.None);

        Assert.Equal("device-1", subject.Id);
        Assert.Equal("ios", subject.Platform);
        Assert.Equal("UA", subject.Country);
        Assert.Equal("free", subject.Attributes["plan"]);
    }

    [Fact]
    public async Task Build_subject_rejects_a_null_context_and_a_null_id()
    {
        var resolver = new ClaimsSubjectResolver(Options.Create(new ExperimentKitEndpointOptions()));

        await Assert.ThrowsAsync<ArgumentNullException>(async () => await resolver.BuildSubjectAsync(null!, "a", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await resolver.BuildSubjectAsync(new DefaultHttpContext(), null!, CancellationToken.None));
    }

    [Fact]
    public void Builder_rejects_a_null_id_and_an_empty_attribute_name()
    {
        Assert.Throws<ArgumentNullException>(() => new ExperimentSubjectBuilder(null!));
        Assert.Throws<ArgumentException>(() => new ExperimentSubjectBuilder("a").SetAttribute(string.Empty, "x"));
    }

    private static DefaultHttpContext Context(string id, string claimType) => new()
    {
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(claimType, id)], "Test")),
    };

    private static ValueTask<ExperimentSubject?> Resolve(HttpContext context, Action<ExperimentKitEndpointOptions>? configure = null)
    {
        var options = new ExperimentKitEndpointOptions();
        configure?.Invoke(options);
        return new ClaimsSubjectResolver(Options.Create(options)).ResolveAsync(context, CancellationToken.None);
    }
}
