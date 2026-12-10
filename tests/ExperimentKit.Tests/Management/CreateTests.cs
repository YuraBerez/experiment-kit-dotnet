using System.Text.RegularExpressions;
using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Management;

public partial class CreateTests
{
    [GeneratedRegex("^[0-9a-f]{16}$")]
    private static partial Regex Hex16();

    [Fact]
    public async Task S_DEF_1_Create_gives_a_draft_with_version_1_epoch_1_and_a_random_salt()
    {
        var h = new ManagerHarness();

        var created = await h.Manager.CreateAsync(SharedExample.Definition());

        Assert.Equal(ExperimentStatus.Draft, created.Status);
        Assert.Equal(1, created.Version);
        Assert.Equal(1, created.Epoch);
        Assert.Matches(Hex16(), created.Salt);
        Assert.Equal(h.Time.GetUtcNow(), created.CreatedAt);
        Assert.Equal(created.CreatedAt, created.UpdatedAt);
        Assert.Null(created.StartedAt);
        Assert.Equal(created, await h.Store.GetAsync(SharedExample.Key, CancellationToken.None));
    }

    [Fact]
    public async Task S_DEF_1_Two_creates_give_different_salts()
    {
        var h = new ManagerHarness();

        var a = await h.Manager.CreateAsync(SharedExample.Definition());
        var b = await h.Manager.CreateAsync(SharedExample.Definition() with { Key = "other" });

        Assert.NotEqual(a.Salt, b.Salt);
    }

    [Fact]
    public async Task Create_keeps_a_salt_that_the_caller_gives()
    {
        var h = new ManagerHarness();

        var created = await h.Manager.CreateAsync(SharedExample.Definition() with { Salt = "abcd1234" });

        Assert.Equal("abcd1234", created.Salt);
    }

    [Fact]
    public async Task S_DEF_6_Create_with_an_existing_key_gives_a_duplicate_key_error()
    {
        var h = new ManagerHarness();
        await h.Manager.CreateAsync(SharedExample.Definition());

        var error = await Assert.ThrowsAsync<DuplicateExperimentKeyException>(
            () => h.Manager.CreateAsync(SharedExample.Definition()));

        Assert.Equal(SharedExample.Key, error.Key);
    }

    [Fact]
    public async Task S_DEF_2_Create_with_an_invalid_definition_gives_all_errors_and_saves_nothing()
    {
        var h = new ManagerHarness();
        var definition = SharedExample.Definition() with { Key = "Bad Key", TrafficBasisPoints = 10001 };

        var error = await Assert.ThrowsAsync<ExperimentValidationException>(() => h.Manager.CreateAsync(definition));

        Assert.True(error.Errors.Count >= 2);
        Assert.Empty(await h.Store.ListAsync(null, CancellationToken.None));
    }

    [Fact]
    public async Task Create_copies_the_collections_of_the_definition()
    {
        var h = new ManagerHarness();
        var forced = new Dictionary<string, string> { ["qa-user-1"] = "green" };

        var created = await h.Manager.CreateAsync(SharedExample.Definition() with { ForcedVariants = forced });
        forced["qa-user-2"] = "control";

        Assert.Single(created.ForcedVariants);
    }

    [Fact]
    public async Task Create_needs_a_definition()
    {
        var h = new ManagerHarness();

        await Assert.ThrowsAsync<ArgumentNullException>(() => h.Manager.CreateAsync(null!));
    }
}
