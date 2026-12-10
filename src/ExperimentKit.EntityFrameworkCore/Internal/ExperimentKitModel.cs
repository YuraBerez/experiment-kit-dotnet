using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ExperimentKit.EntityFrameworkCore.Internal;

/// <summary>The mapping of the rows to the tables. It uses only features that all providers support.</summary>
internal static class ExperimentKitModel
{
    private const string sqliteProvider = "Microsoft.EntityFrameworkCore.Sqlite";

    public static void Configure(ModelBuilder modelBuilder, string? providerName)
    {
        var sqlite = string.Equals(providerName, sqliteProvider, StringComparison.Ordinal);

        modelBuilder.Entity<ExperimentRow>(b =>
        {
            b.ToTable("experimentkit_experiments");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            b.Property(e => e.Key).HasColumnName("key").HasMaxLength(64).IsRequired();
            b.HasIndex(e => e.Key).IsUnique();
            b.Property(e => e.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            b.Property(e => e.Description).HasColumnName("description").HasMaxLength(2000);
            b.Property(e => e.Status).HasColumnName("status");
            b.Property(e => e.Salt).HasColumnName("salt").HasMaxLength(32).IsRequired();
            b.Property(e => e.Epoch).HasColumnName("epoch");
            b.Property(e => e.TrafficBasisPoints).HasColumnName("traffic_bp");
            b.Property(e => e.Targeting).HasColumnName("targeting").IsRequired();
            b.Property(e => e.ForcedVariants).HasColumnName("forced_variants").IsRequired();
            b.Property(e => e.Version).HasColumnName("version").IsConcurrencyToken();
            b.Property(e => e.WriteId).HasColumnName("write_id");
            Time(b.Property(e => e.CreatedAt).HasColumnName("created_at"), sqlite);
            Time(b.Property(e => e.UpdatedAt).HasColumnName("updated_at"), sqlite);
            Time(b.Property(e => e.StartedAt).HasColumnName("started_at"), sqlite);
            Time(b.Property(e => e.StoppedAt).HasColumnName("stopped_at"), sqlite);
            b.HasMany(e => e.Variants).WithOne().HasForeignKey(v => v.ExperimentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChangeRow>(b =>
        {
            b.ToTable("experimentkit_changes");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(c => c.Counter).HasColumnName("counter");
            b.HasData(new ChangeRow { Id = ChangeRow.SingleRowId, Counter = 0 });
        });

        modelBuilder.Entity<VariantRow>(b =>
        {
            b.ToTable("experimentkit_variants");
            b.HasKey(v => new { v.ExperimentId, v.Position });
            b.Property(v => v.ExperimentId).HasColumnName("experiment_id");
            b.Property(v => v.Position).HasColumnName("position").ValueGeneratedNever();
            b.Property(v => v.Key).HasColumnName("key").HasMaxLength(64).IsRequired();
            b.Property(v => v.WeightBasisPoints).HasColumnName("weight_bp");
            b.Property(v => v.Payload).HasColumnName("payload");
            b.HasIndex(v => new { v.ExperimentId, v.Key }).IsUnique();
        });
    }

    // SQLite has no date type and cannot order or aggregate a DateTimeOffset. The converter stores
    // the UTC time as integer microseconds since the Unix epoch.
    private static void Time(PropertyBuilder<DateTimeOffset> property, bool sqlite)
    {
        if (sqlite)
        {
            property.HasConversion(UnixMicroseconds.ToProvider, UnixMicroseconds.FromProvider);
        }
    }

    private static void Time(PropertyBuilder<DateTimeOffset?> property, bool sqlite)
    {
        if (sqlite)
        {
            property.HasConversion(UnixMicroseconds.ToNullableProvider, UnixMicroseconds.FromNullableProvider);
        }
    }
}
