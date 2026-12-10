using ExperimentKit.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore;

namespace ExperimentKit.EntityFrameworkCore;

/// <summary>
/// An <see cref="IExperimentStore"/> over <see cref="ExperimentKitDbContext"/>. Each call uses its
/// own context from the factory, so the store is thread-safe. A write is one transaction and one
/// <c>SaveChanges</c> call. The store saves and loads; it has no business rules.
/// </summary>
public sealed class EntityFrameworkExperimentStore : IExperimentStore
{
    private readonly IDbContextFactory<ExperimentKitDbContext> factory;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="factory">The factory of contexts.</param>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
    public EntityFrameworkExperimentStore(IDbContextFactory<ExperimentKitDbContext> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        this.factory = factory;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var query = db.Experiments.AsNoTracking().Include(e => e.Variants).AsQueryable();
        if (status is { } value)
        {
            var code = (int)value;
            query = query.Where(e => e.Status == code);
        }

        var rows = await query.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(ExperimentMapper.ToExperiment)];
    }

    /// <inheritdoc/>
    public async Task<Experiment?> GetAsync(string key, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(key);
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await db.Experiments.AsNoTracking().Include(e => e.Variants)
            .FirstOrDefaultAsync(e => e.Key == key, ct).ConfigureAwait(false);
        return row is null ? null : ExperimentMapper.ToExperiment(row);
    }

    /// <inheritdoc/>
    public async Task<string> GetChangeTokenAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var counter = await db.Changes.AsNoTracking().Where(c => c.Id == ChangeRow.SingleRowId)
            .Select(c => c.Counter).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var rows = db.Experiments.AsNoTracking();
        var count = await rows.CountAsync(ct).ConfigureAwait(false);
        if (count == 0)
        {
            return string.Join('.', ExperimentJson.Number(counter), "0", "0", "0");
        }

        // The counter changes at each write. The sum of the versions and the latest update time also
        // change when a row is edited without the store.
        var versions = await rows.SumAsync(e => (long)e.Version, ct).ConfigureAwait(false);
        var maxUpdated = await rows.MaxAsync(e => e.UpdatedAt, ct).ConfigureAwait(false);
        return string.Join('.', ExperimentJson.Number(counter), ExperimentJson.Number(count), ExperimentJson.Number(versions), ExperimentJson.Number(maxUpdated.UtcTicks));
    }

    /// <inheritdoc/>
    public async Task InsertAsync(Experiment experiment, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        await WriteAsync(
            async db =>
            {
                if (await db.Experiments.AnyAsync(e => e.Key == experiment.Key, ct).ConfigureAwait(false))
                {
                    throw new DuplicateExperimentKeyException(experiment.Key);
                }

                var row = new ExperimentRow();
                ExperimentMapper.CopyTo(experiment, row);
                row.Variants = ExperimentMapper.ToVariantRows(experiment, 0);
                db.Experiments.Add(row);
                try
                {
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                }
                catch (DbUpdateException)
                {
                    // The unique index is a second guard if a row was added outside the store.
                    if (await KeyExistsAsync(experiment.Key, ct).ConfigureAwait(false))
                    {
                        throw new DuplicateExperimentKeyException(experiment.Key);
                    }

                    throw;
                }
            },
            ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task UpdateAsync(Experiment experiment, int expectedVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        await WriteAsync(
            async db =>
            {
                var row = await db.Experiments.FirstOrDefaultAsync(e => e.Key == experiment.Key, ct).ConfigureAwait(false)
                    ?? throw new ExperimentNotFoundException(experiment.Key);
                if (row.Version != expectedVersion)
                {
                    throw new ExperimentConcurrencyException(experiment.Key, expectedVersion);
                }

                await db.Variants.Where(v => v.ExperimentId == row.Id).ExecuteDeleteAsync(ct).ConfigureAwait(false);
                db.Variants.AddRange(ExperimentMapper.ToVariantRows(experiment, row.Id));
                ExperimentMapper.CopyTo(experiment, row);
                try
                {
                    // The UPDATE has "WHERE version = <loaded version>": a row changed without the store makes it affect no row.
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                }
                catch (DbUpdateConcurrencyException)
                {
                    throw new ExperimentConcurrencyException(experiment.Key, expectedVersion);
                }
            },
            ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(string key, int expectedVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(key);
        await WriteAsync(
            async db =>
            {
                var row = await db.Experiments.FirstOrDefaultAsync(e => e.Key == key, ct).ConfigureAwait(false)
                    ?? throw new ExperimentNotFoundException(key);
                if (row.Version != expectedVersion)
                {
                    throw new ExperimentConcurrencyException(key, expectedVersion);
                }

                db.Experiments.Remove(row);
                try
                {
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                }
                catch (DbUpdateConcurrencyException)
                {
                    throw new ExperimentConcurrencyException(key, expectedVersion);
                }
            },
            ct).ConfigureAwait(false);
    }

    // One write = one context, one transaction, one commit. The execution strategy of the provider
    // (a retry on a transient error, such as a deadlock victim on SQL Server) runs the whole unit
    // again with a new context, so the retry never reuses tracked state. The default strategy runs it once.
    private async Task WriteAsync(Func<ExperimentKitDbContext, Task> write, CancellationToken ct)
    {
        await using var strategyContext = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await strategyContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await LockWritersAsync(db, ct).ConfigureAwait(false);
            await write(db).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    // Each write takes the row of the change counter first and increments it. A parallel writer waits
    // here until the transaction ends, so the writers run one after the other and always take their
    // locks in the same order (counter row, then experiment rows, then variant rows). The reads
    // that follow see the committed data of the earlier writer at the default isolation level of
    // each provider, and no range lock is needed (no Serializable level, so no deadlock on SQL Server
    // and no serialization failure on PostgreSQL).
    private static Task<int> LockWritersAsync(ExperimentKitDbContext db, CancellationToken ct) =>
        db.Changes.Where(c => c.Id == ChangeRow.SingleRowId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.Counter, c => c.Counter + 1), ct);

    private async Task<bool> KeyExistsAsync(string key, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Experiments.AsNoTracking().AnyAsync(e => e.Key == key, ct).ConfigureAwait(false);
    }
}
