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
            db => db.Experiments.AsNoTracking().AnyAsync(e => e.Key == experiment.Key && e.Salt == experiment.Salt && e.Version == experiment.Version, ct),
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

                // Lock order: experiment row first, then the variant rows, as in insert, delete and the
                // list query (ADR-0009). The UPDATE has "WHERE version = <loaded version>": a row changed
                // without the store makes it affect no row.
                ExperimentMapper.CopyTo(experiment, row);
                try
                {
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                }
                catch (DbUpdateConcurrencyException)
                {
                    throw new ExperimentConcurrencyException(experiment.Key, expectedVersion);
                }

                await db.Variants.Where(v => v.ExperimentId == row.Id).ExecuteDeleteAsync(ct).ConfigureAwait(false);
                db.Variants.AddRange(ExperimentMapper.ToVariantRows(experiment, row.Id));
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            },
            db => VerifyUpdateAsync(db, experiment, expectedVersion, ct),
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
            async db => !await db.Experiments.AsNoTracking().AnyAsync(e => e.Key == key, ct).ConfigureAwait(false),
            ct).ConfigureAwait(false);
    }

    // One write = one context, one transaction, one commit, run by the execution strategy of the provider.
    // On a transient error, such as a deadlock victim on SQL Server, the strategy runs the unit again.
    // If the error came from the commit, the strategy first calls "verify": it checks that the data of this
    // write is saved, so a write that did commit is reported as a success and not as a duplicate or a
    // concurrency error. The default strategy of a provider (SQLite) runs the unit once.
    private async Task WriteAsync(
        Func<ExperimentKitDbContext, Task> write,
        Func<ExperimentKitDbContext, Task<bool>> verify,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.Database.CreateExecutionStrategy().ExecuteInTransactionAsync(
            db,
            async (context, _) =>
            {
                context.ChangeTracker.Clear();
                await LockWritersAsync(context, ct).ConfigureAwait(false);
                await write(context).ConfigureAwait(false);
            },
            async (context, _) =>
            {
                context.ChangeTracker.Clear();
                return await verify(context).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false);
    }

    // The verify step of an update: the row has the new version and the new update time (to the
    // microsecond, the precision of PostgreSQL).
    private static async Task<bool> VerifyUpdateAsync(ExperimentKitDbContext db, Experiment experiment, int expectedVersion, CancellationToken ct)
    {
        var row = await db.Experiments.AsNoTracking().Where(e => e.Key == experiment.Key)
            .Select(e => new { e.Version, e.UpdatedAt }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return row is not null
            && row.Version == experiment.Version
            && (experiment.Version != expectedVersion || row.UpdatedAt.UtcTicks / 10 == experiment.UpdatedAt.UtcTicks / 10);
    }

    // Each write takes the row of the change counter first and increments it. A parallel writer waits
    // here until the transaction ends, so the writers run one after the other and always take their
    // locks in the same order (counter row, then the experiment row, then the variant rows). The reads
    // that follow see the committed data of the earlier writer at the default isolation level of
    // each provider, and no range lock is needed (no Serializable level, so no deadlock on SQL Server
    // and no serialization failure on PostgreSQL).
    private static async Task LockWritersAsync(ExperimentKitDbContext db, CancellationToken ct)
    {
        var rows = await db.Changes.Where(c => c.Id == ChangeRow.SingleRowId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.Counter, c => c.Counter + 1), ct).ConfigureAwait(false);
        if (rows != 1)
        {
            throw new InvalidOperationException(
                "The table experimentkit_changes has no counter row. Apply the migrations of the experiment tables (MigrateExperimentKitAsync) and do not delete this row.");
        }
    }

    private async Task<bool> KeyExistsAsync(string key, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Experiments.AsNoTracking().AnyAsync(e => e.Key == key, ct).ConfigureAwait(false);
    }
}
