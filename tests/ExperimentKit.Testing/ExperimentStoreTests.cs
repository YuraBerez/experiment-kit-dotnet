namespace ExperimentKit.Testing;

/// <summary>
/// The shared test suite of <see cref="IExperimentStore"/> (spec S-STORE-1). Derive one test class
/// for each store and implement <see cref="CreateStore"/>. A new store passes the same tests.
/// </summary>
public abstract class ExperimentStoreTests
{
    private static readonly CancellationToken ct = CancellationToken.None;

    /// <summary>Creates an empty store. Each test calls it once.</summary>
    /// <returns>An empty store.</returns>
    protected abstract IExperimentStore CreateStore();

    [Fact]
    public async Task Golden_experiments_keep_the_variant_order_and_the_assignments_of_the_golden_file()
    {
        var store = CreateStore();
        foreach (var experiment in GoldenAssignments.Experiments)
        {
            await store.InsertAsync(experiment, ct);
        }

        foreach (var experiment in GoldenAssignments.Experiments)
        {
            var loaded = await store.GetAsync(experiment.Key, ct);

            Assert.NotNull(loaded);
            Assert.Equal(experiment.Variants.Select(v => v.Key), loaded.Variants.Select(v => v.Key));
            foreach (var subject in GoldenAssignments.Subjects)
            {
                Assert.Equal(GoldenAssignments.Row(experiment, subject), GoldenAssignments.Row(loaded, subject));
            }
        }
    }

    [Fact]
    public async Task Create_then_get_gives_every_field()
    {
        var store = CreateStore();
        var experiment = StoreSamples.Create(status: ExperimentStatus.Stopped, version: 4);

        await store.InsertAsync(experiment, ct);
        var loaded = await store.GetAsync(experiment.Key, ct);

        Assert.NotNull(loaded);
        Assert.Equal(experiment.Key, loaded.Key);
        Assert.Equal(experiment.Name, loaded.Name);
        Assert.Equal(experiment.Description, loaded.Description);
        Assert.Equal(experiment.Status, loaded.Status);
        Assert.Equal(experiment.Salt, loaded.Salt);
        Assert.Equal(experiment.Epoch, loaded.Epoch);
        Assert.Equal(experiment.TrafficBasisPoints, loaded.TrafficBasisPoints);
        Assert.Equal(experiment.Variants, loaded.Variants);
        Assert.Equal(experiment.Targeting, loaded.Targeting);
        Assert.Equal(experiment.ForcedVariants.OrderBy(p => p.Key), loaded.ForcedVariants.OrderBy(p => p.Key));
        Assert.Equal(experiment.Version, loaded.Version);
        Assert.Equal(experiment.CreatedAt, loaded.CreatedAt);
        Assert.Equal(experiment.UpdatedAt, loaded.UpdatedAt);
        Assert.Equal(experiment.StartedAt, loaded.StartedAt);
        Assert.Equal(experiment.StoppedAt, loaded.StoppedAt);
    }

    [Fact]
    public async Task Get_gives_null_for_an_unknown_key()
    {
        var store = CreateStore();

        Assert.Null(await store.GetAsync("unknown", ct));
    }

    [Fact]
    public async Task Insert_with_an_existing_key_gives_a_duplicate_key_error()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(), ct);

        var error = await Assert.ThrowsAsync<DuplicateExperimentKeyException>(
            () => store.InsertAsync(StoreSamples.Create(), ct));

        Assert.Equal("checkout-button-color", error.Key);
    }

    [Fact]
    public async Task List_gives_all_experiments_in_the_order_of_creation_and_filters_by_status()
    {
        var store = CreateStore();
        var start = StoreSamples.Create().CreatedAt;
        await store.InsertAsync(StoreSamples.Create("exp-draft") with { CreatedAt = start }, ct);
        await store.InsertAsync(StoreSamples.Create("exp-running", ExperimentStatus.Running) with { CreatedAt = start.AddMinutes(1) }, ct);
        await store.InsertAsync(StoreSamples.Create("exp-stopped", ExperimentStatus.Stopped) with { CreatedAt = start.AddMinutes(2) }, ct);

        var all = await store.ListAsync(null, ct);
        var running = await store.ListAsync(ExperimentStatus.Running, ct);
        var paused = await store.ListAsync(ExperimentStatus.Paused, ct);

        Assert.Equal(["exp-draft", "exp-running", "exp-stopped"], all.Select(e => e.Key));
        Assert.Equal(["exp-running"], running.Select(e => e.Key));
        Assert.Empty(paused);
    }

    [Fact]
    public async Task Update_with_the_expected_version_saves_the_change()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(), ct);
        var changed = StoreSamples.Create(status: ExperimentStatus.Running, version: 2) with
        {
            Name = "New name",
            Description = null,
            Variants = [new Variant("control", 2000), new Variant("green", 8000)],
            ForcedVariants = new Dictionary<string, string>(),
            Targeting = [],
        };

        await store.UpdateAsync(changed, 1, ct);
        var loaded = await store.GetAsync(changed.Key, ct);

        Assert.NotNull(loaded);
        Assert.Equal(ExperimentStatus.Running, loaded.Status);
        Assert.Equal(2, loaded.Version);
        Assert.Equal("New name", loaded.Name);
        Assert.Null(loaded.Description);
        Assert.Equal(changed.Variants, loaded.Variants);
        Assert.Empty(loaded.ForcedVariants);
        Assert.Empty(loaded.Targeting);
        Assert.Equal(changed.StartedAt, loaded.StartedAt);
    }

    [Fact]
    public async Task Update_with_an_old_version_gives_a_concurrency_error_and_changes_nothing()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(version: 3), ct);
        await store.UpdateAsync(StoreSamples.Create(version: 4) with { Name = "First" }, 3, ct);

        var error = await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => store.UpdateAsync(StoreSamples.Create(version: 4) with { Name = "Second" }, 3, ct));

        Assert.Equal(3, error.ExpectedVersion);
        Assert.Equal("First", (await store.GetAsync("checkout-button-color", ct))!.Name);
    }

    [Fact]
    public async Task Update_of_an_unknown_experiment_gives_a_not_found_error()
    {
        var store = CreateStore();

        await Assert.ThrowsAsync<ExperimentNotFoundException>(
            () => store.UpdateAsync(StoreSamples.Create(), 1, ct));
    }

    [Fact]
    public async Task Lifecycle_fields_are_saved()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(), ct);
        var running = StoreSamples.Create(status: ExperimentStatus.Running, version: 2);
        var stopped = StoreSamples.Create(status: ExperimentStatus.Stopped, version: 3);

        await store.UpdateAsync(running, 1, ct);
        Assert.Equal(ExperimentStatus.Running, (await store.GetAsync(running.Key, ct))!.Status);
        await store.UpdateAsync(stopped, 2, ct);
        var loaded = (await store.GetAsync(running.Key, ct))!;

        Assert.Equal(ExperimentStatus.Stopped, loaded.Status);
        Assert.Equal(stopped.StartedAt, loaded.StartedAt);
        Assert.Equal(stopped.StoppedAt, loaded.StoppedAt);
    }

    [Fact]
    public async Task Forced_variants_and_the_salt_are_saved()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(), ct);
        var changed = StoreSamples.Create(version: 2) with
        {
            Salt = "ffffeeee00001111",
            Epoch = 3,
            ForcedVariants = new Dictionary<string, string> { ["qa-user-9"] = "control" },
        };

        await store.UpdateAsync(changed, 1, ct);
        var loaded = (await store.GetAsync(changed.Key, ct))!;

        Assert.Equal("ffffeeee00001111", loaded.Salt);
        Assert.Equal(3, loaded.Epoch);
        Assert.Equal("control", Assert.Single(loaded.ForcedVariants).Value);
    }

    [Fact]
    public async Task Delete_with_the_expected_version_removes_the_experiment_and_frees_the_key()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(), ct);

        await store.DeleteAsync("checkout-button-color", 1, ct);

        Assert.Null(await store.GetAsync("checkout-button-color", ct));
        await store.InsertAsync(StoreSamples.Create(), ct);
        Assert.NotNull(await store.GetAsync("checkout-button-color", ct));
    }

    [Fact]
    public async Task Delete_with_an_old_version_gives_a_concurrency_error_and_changes_nothing()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(version: 2), ct);

        await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => store.DeleteAsync("checkout-button-color", 1, ct));

        Assert.NotNull(await store.GetAsync("checkout-button-color", ct));
    }

    [Fact]
    public async Task Delete_of_an_unknown_experiment_gives_a_not_found_error()
    {
        var store = CreateStore();

        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => store.DeleteAsync("unknown", 1, ct));
    }

    [Fact]
    public async Task Change_token_changes_after_each_write_and_stays_the_same_after_a_read()
    {
        var store = CreateStore();
        var tokens = new List<string> { await store.GetChangeTokenAsync(ct) };

        await store.InsertAsync(StoreSamples.Create(), ct);
        tokens.Add(await store.GetChangeTokenAsync(ct));
        await store.UpdateAsync(StoreSamples.Create(version: 2), 1, ct);
        tokens.Add(await store.GetChangeTokenAsync(ct));
        await store.DeleteAsync("checkout-button-color", 2, ct);
        tokens.Add(await store.GetChangeTokenAsync(ct));

        Assert.Equal(tokens.Count, tokens.Distinct(StringComparer.Ordinal).Count());
        _ = await store.ListAsync(null, ct);
        _ = await store.GetAsync("checkout-button-color", ct);
        Assert.Equal(tokens[^1], await store.GetChangeTokenAsync(ct));
    }

    [Fact]
    public async Task Change_token_stays_the_same_after_a_failed_write()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(), ct);
        var before = await store.GetChangeTokenAsync(ct);

        await Assert.ThrowsAsync<DuplicateExperimentKeyException>(() => store.InsertAsync(StoreSamples.Create(), ct));
        await Assert.ThrowsAsync<ExperimentConcurrencyException>(() => store.UpdateAsync(StoreSamples.Create(version: 5), 4, ct));

        Assert.Equal(before, await store.GetChangeTokenAsync(ct));
    }

    [Fact]
    public async Task Parallel_updates_with_the_same_version_save_exactly_one()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create(), ct);

        var results = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
            {
                try
                {
                    await store.UpdateAsync(StoreSamples.Create(version: 2) with { Name = $"Writer {i}" }, 1, ct);
                    return (Exception?)null;
                }
                catch (ExperimentConcurrencyException error)
                {
                    return error;
                }
            })));

        Assert.Equal(1, results.Count(r => r is null));
        Assert.Equal(7, results.Count(r => r is ExperimentConcurrencyException));
        Assert.Equal(2, (await store.GetAsync("checkout-button-color", ct))!.Version);
    }

    [Fact]
    public async Task Parallel_inserts_with_the_same_key_save_exactly_one()
    {
        var store = CreateStore();

        var results = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
            {
                try
                {
                    await store.InsertAsync(StoreSamples.Create(), ct);
                    return (Exception?)null;
                }
                catch (DuplicateExperimentKeyException error)
                {
                    return error;
                }
            })));

        Assert.Equal(1, results.Count(r => r is null));
        Assert.Equal(7, results.Count(r => r is DuplicateExperimentKeyException));
        Assert.Single(await store.ListAsync(null, ct));
    }

    [Fact]
    public async Task Parallel_inserts_updates_deletes_and_reads_of_different_experiments_all_finish()
    {
        var store = CreateStore();
        for (var i = 0; i < 6; i++)
        {
            await store.InsertAsync(StoreSamples.Create($"update-{i}"), ct);
            await store.InsertAsync(StoreSamples.Create($"delete-{i}"), ct);
        }

        var before = await store.GetChangeTokenAsync(ct);
        var writers = Enumerable.Range(0, 6).SelectMany(i => new[]
        {
            Task.Run(async () =>
            {
                await store.UpdateAsync(StoreSamples.Create($"update-{i}", version: 2), 1, ct);
                await store.UpdateAsync(StoreSamples.Create($"update-{i}", version: 3), 2, ct);
            }),
            Task.Run(() => store.DeleteAsync($"delete-{i}", 1, ct)),
            Task.Run(() => store.InsertAsync(StoreSamples.Create($"insert-{i}"), ct)),
        });
        var readers = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            for (var round = 0; round < 5; round++)
            {
                await store.ListAsync(null, ct);
                await store.GetChangeTokenAsync(ct);
                await store.GetAsync("update-0", ct);
                await store.GetAsync($"delete-{round}", ct);
            }
        }));

        await Task.WhenAll(writers.Concat(readers));

        var keys = (await store.ListAsync(null, ct)).Select(e => e.Key).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(
            [.. Enumerable.Range(0, 6).Select(i => $"insert-{i}"), .. Enumerable.Range(0, 6).Select(i => $"update-{i}")],
            keys);
        Assert.All((await store.ListAsync(null, ct)).Where(e => e.Key.StartsWith("update-", StringComparison.Ordinal)), e => Assert.Equal(3, e.Version));
        Assert.NotEqual(before, await store.GetChangeTokenAsync(ct));
    }

    [Fact]
    public async Task S_PRIV_1_Remove_subject_removes_the_forced_variant_from_every_experiment_in_every_status()
    {
        var store = CreateStore();
        var now = new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);
        await store.InsertAsync(StoreSamples.Create("draft-exp", ExperimentStatus.Draft, version: 2), ct);
        await store.InsertAsync(StoreSamples.Create("stopped-exp", ExperimentStatus.Stopped, version: 4), ct);
        await store.InsertAsync(StoreSamples.Create("other-exp", version: 3) with
        {
            ForcedVariants = new Dictionary<string, string> { ["qa-user-2"] = "red" },
        }, ct);
        var before = await store.GetChangeTokenAsync(ct);

        var changed = await store.RemoveSubjectAsync("qa-user-1", now, ct);

        Assert.Equal(["draft-exp", "stopped-exp"], changed.Select(e => e.Key));
        Assert.Equal([3, 5], changed.Select(e => e.Version));
        foreach (var key in new[] { "draft-exp", "stopped-exp" })
        {
            var loaded = await store.GetAsync(key, ct);
            Assert.NotNull(loaded);
            Assert.Equal(new Dictionary<string, string> { ["qa-user-2"] = "red" }, loaded.ForcedVariants);
            Assert.Equal(now, loaded.UpdatedAt);
            Assert.Equal(changed.Single(e => e.Key == key).Version, loaded.Version);
        }

        var untouched = await store.GetAsync("other-exp", ct);
        Assert.Equal(3, untouched!.Version);
        Assert.Equal(StoreSamples.Create("other-exp", version: 3).UpdatedAt, untouched.UpdatedAt);
        Assert.Equal("red", untouched.ForcedVariants["qa-user-2"]);
        Assert.NotEqual(before, await store.GetChangeTokenAsync(ct));
    }

    [Fact]
    public async Task S_PRIV_1_Remove_subject_keeps_everything_else_of_the_experiment()
    {
        var store = CreateStore();
        var original = StoreSamples.Create(status: ExperimentStatus.Running, version: 2);
        await store.InsertAsync(original, ct);

        await store.RemoveSubjectAsync("qa-user-2", original.UpdatedAt.AddDays(1), ct);

        var loaded = (await store.GetAsync(original.Key, ct))!;
        Assert.Equal(original.Variants, loaded.Variants);
        Assert.Equal(original.Targeting, loaded.Targeting);
        Assert.Equal((original.Salt, original.Epoch, original.Status), (loaded.Salt, loaded.Epoch, loaded.Status));
        Assert.Equal((original.StartedAt, original.CreatedAt), (loaded.StartedAt, loaded.CreatedAt));
        Assert.Equal(["qa-user-1"], loaded.ForcedVariants.Keys);
    }

    [Fact]
    public async Task S_PRIV_2_Remove_subject_that_no_experiment_has_changes_nothing()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create("a", version: 2), ct);

        var none = await store.RemoveSubjectAsync("QA-USER-1", DateTimeOffset.UnixEpoch, ct);
        var missing = await store.RemoveSubjectAsync("user-never-seen", DateTimeOffset.UnixEpoch, ct);

        Assert.Empty(none);
        Assert.Empty(missing);
        var loaded = (await store.GetAsync("a", ct))!;
        Assert.Equal(2, loaded.Version);
        Assert.Equal(2, loaded.ForcedVariants.Count);
    }

    [Fact]
    public async Task S_PRIV_2_Remove_subject_a_second_time_finds_nothing()
    {
        var store = CreateStore();
        await store.InsertAsync(StoreSamples.Create("a"), ct);
        await store.RemoveSubjectAsync("qa-user-1", DateTimeOffset.UnixEpoch, ct);

        var again = await store.RemoveSubjectAsync("qa-user-1", DateTimeOffset.UnixEpoch, ct);

        Assert.Empty(again);
        Assert.Equal(2, (await store.GetAsync("a", ct))!.Version);
    }

    [Fact]
    public async Task S_PRIV_2_Remove_subject_with_an_empty_id_gives_an_argument_error()
    {
        var store = CreateStore();

        await Assert.ThrowsAsync<ArgumentException>(() => store.RemoveSubjectAsync("", DateTimeOffset.UnixEpoch, ct));
        await Assert.ThrowsAsync<ArgumentNullException>(() => store.RemoveSubjectAsync(null!, DateTimeOffset.UnixEpoch, ct));
    }

    [Fact]
    public async Task S_PRIV_5_Remove_subject_racing_a_forced_variant_write_never_brings_the_subject_back()
    {
        var store = CreateStore();
        for (var round = 0; round < 20; round++)
        {
            var key = $"race-{round}";
            var subject = $"race-user-{round}";
            await store.InsertAsync(StoreSamples.Create(key, ExperimentStatus.Running, version: 2), ct);
            var read = (await store.GetAsync(key, ct))!;
            var written = read with
            {
                ForcedVariants = new Dictionary<string, string>(read.ForcedVariants, StringComparer.Ordinal) { [subject] = "green" },
                Version = read.Version + 1,
            };
            using var start = new ManualResetEventSlim();

            var write = Task.Run(async () =>
            {
                start.Wait();
                try
                {
                    await store.UpdateAsync(written, read.Version, ct);
                    return (Exception?)null;
                }
                catch (ExperimentConcurrencyException ex)
                {
                    return ex;
                }
            });
            var remove = Task.Run(async () =>
            {
                start.Wait();
                return await store.RemoveSubjectAsync(subject, DateTimeOffset.UnixEpoch, ct);
            });
            start.Set();
            var writeFailure = await write;
            var removed = await remove;

            // Two orders are possible. The removal ran first and found nothing (it changed no experiment), so the
            // write kept its version and the subject is stored: this is a new write, not a resurrection. Or the write
            // ran first and the removal took the subject out, or the write ran after the removal's version bump and
            // failed its version check. In these cases the subject is gone.
            var loaded = (await store.GetAsync(key, ct))!;
            Assert.True(writeFailure is null or ExperimentConcurrencyException);
            if (loaded.ForcedVariants.ContainsKey(subject))
            {
                Assert.Empty(removed);
                Assert.Null(writeFailure);
                Assert.Equal(written.Version, loaded.Version);
            }
            else
            {
                Assert.Equal([key], removed.Select(e => e.Key));
            }
        }
    }
}
