using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExperimentKit.EntityFrameworkCore.SqlServer.Migrations;

/// <inheritdoc />
internal partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "experimentkit_changes",
            columns: table => new
            {
                id = table.Column<int>(type: "int", nullable: false),
                counter = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_experimentkit_changes", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "experimentkit_experiments",
            columns: table => new
            {
                id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                status = table.Column<int>(type: "int", nullable: false),
                salt = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                epoch = table.Column<int>(type: "int", nullable: false),
                traffic_bp = table.Column<int>(type: "int", nullable: false),
                targeting = table.Column<string>(type: "nvarchar(max)", nullable: false),
                forced_variants = table.Column<string>(type: "nvarchar(max)", nullable: false),
                version = table.Column<int>(type: "int", nullable: false),
                write_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                stopped_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_experimentkit_experiments", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "experimentkit_variants",
            columns: table => new
            {
                experiment_id = table.Column<int>(type: "int", nullable: false),
                position = table.Column<int>(type: "int", nullable: false),
                key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                weight_bp = table.Column<int>(type: "int", nullable: false),
                payload = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_experimentkit_variants", x => new { x.experiment_id, x.position });
                table.ForeignKey(
                    name: "FK_experimentkit_variants_experimentkit_experiments_experiment_id",
                    column: x => x.experiment_id,
                    principalTable: "experimentkit_experiments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "experimentkit_changes",
            columns: new[] { "id", "counter" },
            values: new object[] { 1, 0L });

        migrationBuilder.CreateIndex(
            name: "IX_experimentkit_experiments_key",
            table: "experimentkit_experiments",
            column: "key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_experimentkit_variants_experiment_id_key",
            table: "experimentkit_variants",
            columns: new[] { "experiment_id", "key" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "experimentkit_changes");

        migrationBuilder.DropTable(
            name: "experimentkit_variants");

        migrationBuilder.DropTable(
            name: "experimentkit_experiments");
    }
}
