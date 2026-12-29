-- Schema of ExperimentKit 0.1.0: the SQL of its migrations (dotnet ef migrations script, at the tag v0.1.0).
IF OBJECT_ID(N'[experimentkit_migrations_history]') IS NULL
BEGIN
    CREATE TABLE [experimentkit_migrations_history] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK_experimentkit_migrations_history] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
CREATE TABLE [experimentkit_changes] (
    [id] int NOT NULL,
    [counter] bigint NOT NULL,
    CONSTRAINT [PK_experimentkit_changes] PRIMARY KEY ([id])
);

CREATE TABLE [experimentkit_experiments] (
    [id] int NOT NULL IDENTITY,
    [key] nvarchar(64) NOT NULL,
    [name] nvarchar(200) NOT NULL,
    [description] nvarchar(2000) NULL,
    [status] int NOT NULL,
    [salt] nvarchar(32) NOT NULL,
    [epoch] int NOT NULL,
    [traffic_bp] int NOT NULL,
    [targeting] nvarchar(max) NOT NULL,
    [forced_variants] nvarchar(max) NOT NULL,
    [version] int NOT NULL,
    [write_id] uniqueidentifier NOT NULL,
    [created_at] datetimeoffset NOT NULL,
    [updated_at] datetimeoffset NOT NULL,
    [started_at] datetimeoffset NULL,
    [stopped_at] datetimeoffset NULL,
    CONSTRAINT [PK_experimentkit_experiments] PRIMARY KEY ([id])
);

CREATE TABLE [experimentkit_variants] (
    [experiment_id] int NOT NULL,
    [position] int NOT NULL,
    [key] nvarchar(64) NOT NULL,
    [weight_bp] int NOT NULL,
    [payload] nvarchar(max) NULL,
    CONSTRAINT [PK_experimentkit_variants] PRIMARY KEY ([experiment_id], [position]),
    CONSTRAINT [FK_experimentkit_variants_experimentkit_experiments_experiment_id] FOREIGN KEY ([experiment_id]) REFERENCES [experimentkit_experiments] ([id]) ON DELETE CASCADE
);

IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'id', N'counter') AND [object_id] = OBJECT_ID(N'[experimentkit_changes]'))
    SET IDENTITY_INSERT [experimentkit_changes] ON;
INSERT INTO [experimentkit_changes] ([id], [counter])
VALUES (1, CAST(0 AS bigint));
IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'id', N'counter') AND [object_id] = OBJECT_ID(N'[experimentkit_changes]'))
    SET IDENTITY_INSERT [experimentkit_changes] OFF;

CREATE UNIQUE INDEX [IX_experimentkit_experiments_key] ON [experimentkit_experiments] ([key]);

CREATE UNIQUE INDEX [IX_experimentkit_variants_experiment_id_key] ON [experimentkit_variants] ([experiment_id], [key]);

INSERT INTO [experimentkit_migrations_history] ([MigrationId], [ProductVersion])
VALUES (N'20261210134336_InitialCreate', N'10.0.15');

COMMIT;
GO

