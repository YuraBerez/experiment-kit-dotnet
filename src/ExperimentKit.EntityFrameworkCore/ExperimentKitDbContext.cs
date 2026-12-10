using ExperimentKit.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore;

namespace ExperimentKit.EntityFrameworkCore;

/// <summary>
/// The context of the experiment tables (ADR-0005). The tables have the prefix
/// <c>experimentkit_</c> and use the default schema of the connection. The host does not add
/// this model to its own context. A provider package ships the migrations.
/// </summary>
public sealed class ExperimentKitDbContext : DbContext
{
    /// <summary>The name of the table that holds the migration history of this context.</summary>
    public const string MigrationsHistoryTableName = "experimentkit_migrations_history";

    /// <summary>Initializes a new instance.</summary>
    /// <param name="options">The context options. A provider package sets the provider and the migrations.</param>
    public ExperimentKitDbContext(DbContextOptions<ExperimentKitDbContext> options)
        : base(options)
    {
    }

    internal DbSet<ExperimentRow> Experiments => Set<ExperimentRow>();

    internal DbSet<ChangeRow> Changes => Set<ChangeRow>();

    internal DbSet<VariantRow> Variants => Set<VariantRow>();

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ExperimentKitModel.Configure(modelBuilder, Database.ProviderName);
    }
}
