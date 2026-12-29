-- Schema of ExperimentKit 0.1.0: the SQL of its migrations (dotnet ef migrations script, at the tag v0.1.0).
CREATE TABLE IF NOT EXISTS "experimentkit_migrations_history" (
    "MigrationId" TEXT NOT NULL CONSTRAINT "PK_experimentkit_migrations_history" PRIMARY KEY,
    "ProductVersion" TEXT NOT NULL
);

BEGIN TRANSACTION;
CREATE TABLE "experimentkit_changes" (
    "id" INTEGER NOT NULL CONSTRAINT "PK_experimentkit_changes" PRIMARY KEY,
    "counter" INTEGER NOT NULL
);

CREATE TABLE "experimentkit_experiments" (
    "id" INTEGER NOT NULL CONSTRAINT "PK_experimentkit_experiments" PRIMARY KEY AUTOINCREMENT,
    "key" TEXT NOT NULL,
    "name" TEXT NOT NULL,
    "description" TEXT NULL,
    "status" INTEGER NOT NULL,
    "salt" TEXT NOT NULL,
    "epoch" INTEGER NOT NULL,
    "traffic_bp" INTEGER NOT NULL,
    "targeting" TEXT NOT NULL,
    "forced_variants" TEXT NOT NULL,
    "version" INTEGER NOT NULL,
    "write_id" TEXT NOT NULL,
    "created_at" INTEGER NOT NULL,
    "updated_at" INTEGER NOT NULL,
    "started_at" INTEGER NULL,
    "stopped_at" INTEGER NULL
);

CREATE TABLE "experimentkit_variants" (
    "experiment_id" INTEGER NOT NULL,
    "position" INTEGER NOT NULL,
    "key" TEXT NOT NULL,
    "weight_bp" INTEGER NOT NULL,
    "payload" TEXT NULL,
    CONSTRAINT "PK_experimentkit_variants" PRIMARY KEY ("experiment_id", "position"),
    CONSTRAINT "FK_experimentkit_variants_experimentkit_experiments_experiment_id" FOREIGN KEY ("experiment_id") REFERENCES "experimentkit_experiments" ("id") ON DELETE CASCADE
);

INSERT INTO "experimentkit_changes" ("id", "counter")
VALUES (1, 0);
SELECT changes();


CREATE UNIQUE INDEX "IX_experimentkit_experiments_key" ON "experimentkit_experiments" ("key");

CREATE UNIQUE INDEX "IX_experimentkit_variants_experiment_id_key" ON "experimentkit_variants" ("experiment_id", "key");

INSERT INTO "experimentkit_migrations_history" ("MigrationId", "ProductVersion")
VALUES ('20261210134329_InitialCreate', '10.0.15');

COMMIT;

