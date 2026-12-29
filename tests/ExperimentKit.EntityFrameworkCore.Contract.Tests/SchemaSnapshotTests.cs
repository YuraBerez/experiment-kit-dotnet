using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Contract.Tests;

/// <summary>
/// ADR-0010, "EF Core schema": the relational schema of each provider is written to a committed snapshot
/// (<c>Schema/&lt;provider&gt;.schema.txt</c>) and compared with the schema of the current model. A line that
/// is added, removed or changed fails the test. A release that adds a table, a nullable column, a column
/// with a default value or a non-unique index updates the snapshot in the same pull request, so a reviewer
/// sees the change. Anything else is breaking and needs a new major version.
/// </summary>
public class SchemaSnapshotTests
{
    private const string UpdateVariable = "EXPERIMENTKIT_UPDATE_SCHEMA";

    [Theory]
    [InlineData("Sqlite")]
    [InlineData("PostgreSql")]
    [InlineData("SqlServer")]
    public void The_schema_of_the_model_is_the_committed_snapshot(string provider)
    {
        var actual = Describe(provider);
        var path = Path.Combine(AppContext.BaseDirectory, "Schema", $"{provider}.schema.txt");

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            var source = Path.Combine(FindRoot(), "tests", "ExperimentKit.EntityFrameworkCore.Contract.Tests", "Schema", $"{provider}.schema.txt");
            File.WriteAllText(source, actual, new UTF8Encoding(false));
            Assert.Fail($"Written {source}. Review the diff and update CHANGELOG.md (ADR-0010).");
        }

        var expected = File.ReadAllText(path);
        var added = Lines(actual).Except(Lines(expected), StringComparer.Ordinal).ToList();
        var removed = Lines(expected).Except(Lines(actual), StringComparer.Ordinal).ToList();

        Assert.True(
            added.Count == 0 && removed.Count == 0 && actual == expected,
            $"The {provider} schema differs from Schema/{provider}.schema.txt (ADR-0010). A minor release only adds: a table, a nullable column, "
            + "a column with a default value or a non-unique index. A unique index, a rename, a drop, a type change or a narrower column is breaking and needs a new major version. "
            + $"If the change is allowed, update the snapshot in the same pull request and list it under \"### Changed\" in CHANGELOG.md. Run with {UpdateVariable}=1 to write it. "
            + $"Lines not in the snapshot: [{string.Join(" | ", added)}]. Lines only in the snapshot: [{string.Join(" | ", removed)}].");
    }

    [Fact]
    public void The_providers_have_the_same_tables_and_columns()
    {
        static List<string> Names(string provider) =>
            [.. Lines(Describe(provider)).Where(l => l.StartsWith("table ", StringComparison.Ordinal) || l.TrimStart().StartsWith("column ", StringComparison.Ordinal))
                .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[..2].Aggregate((a, b) => a + " " + b))];

        Assert.Equal(Names("Sqlite"), Names("PostgreSql"));
        Assert.Equal(Names("Sqlite"), Names("SqlServer"));
    }

    private static string Describe(string provider)
    {
        var services = new ServiceCollection();
        var builder = services.AddExperimentKit();
        _ = provider switch
        {
            "Sqlite" => builder.UseSqlite("Data Source=contract.db"),
            "PostgreSql" => builder.UsePostgreSql("Host=localhost;Database=contract;Username=contract"),
            "SqlServer" => builder.UseSqlServer("Server=localhost;Database=contract;User Id=contract"),
            _ => throw new ArgumentOutOfRangeException(nameof(provider)),
        };

        using var root = services.BuildServiceProvider();
        using var context = root.GetRequiredService<IDbContextFactory<ExperimentKitDbContext>>().CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        var text = new StringBuilder();
        foreach (var table in model.Tables.OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            text.Append("table ").Append(table.Name).Append('\n');
            foreach (var column in table.Columns.OrderBy(c => c.Name, StringComparer.Ordinal))
            {
                text.Append("  column ").Append(column.Name).Append(' ').Append(column.StoreType)
                    .Append(column.IsNullable ? " null" : " not null");
                if (column.MaxLength is { } maxLength)
                {
                    text.Append(" max ").Append(maxLength);
                }

                if (column.DefaultValueSql is not null)
                {
                    text.Append(" default-sql ").Append(column.DefaultValueSql);
                }
                else if (column.DefaultValue is not null)
                {
                    text.Append(" default ").Append(column.DefaultValue);
                }

                text.Append('\n');
            }

            if (table.PrimaryKey is { } key)
            {
                text.Append("  primary-key ").Append(string.Join(',', key.Columns.Select(c => c.Name))).Append('\n');
            }

            foreach (var index in table.Indexes.OrderBy(i => string.Join(',', i.Columns.Select(c => c.Name)), StringComparer.Ordinal))
            {
                text.Append(index.IsUnique ? "  unique-index " : "  index ").Append(string.Join(',', index.Columns.Select(c => c.Name))).Append('\n');
            }

            foreach (var foreignKey in table.ForeignKeyConstraints.OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                text.Append("  foreign-key ").Append(string.Join(',', foreignKey.Columns.Select(c => c.Name)))
                    .Append(" -> ").Append(foreignKey.PrincipalTable.Name).Append('(').Append(string.Join(',', foreignKey.PrincipalColumns.Select(c => c.Name)))
                    .Append(") on-delete ").Append(foreignKey.OnDeleteAction).Append('\n');
            }
        }

        return text.ToString();
    }

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ExperimentKit.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (ExperimentKit.slnx) was not found.");
    }
}
