using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Infrastructure.Data;

public static class DatabaseInitializer
{
    private const string DoctorModuleMigrationId = "20260518104323_DoctorModule";

    public static async Task InitializeAsync(AppDbContext db, CancellationToken ct = default)
    {
        var applied = await db.Database.GetAppliedMigrationsAsync(ct);
        if (applied.Any())
        {
            await db.Database.MigrateAsync(ct);
        }
        else
        {
            var legacyDb = await TableExistsAsync(db, "Users", ct);
            if (legacyDb)
            {
                await EnsureDoctorTablesAsync(db, ct);
                await RecordMigrationAsync(db, DoctorModuleMigrationId, ct);
            }
            else
            {
                await db.Database.MigrateAsync(ct);
            }
        }

        // Repair: migration history present but doctor tables missing (partial/failed upgrade).
        if (!await TableExistsAsync(db, "DoctorPatients", ct))
            await EnsureDoctorTablesAsync(db, ct);
    }

    private static async Task<bool> TableExistsAsync(AppDbContext db, string tableName, CancellationToken ct)
    {
        var result = await db.Database
            .SqlQueryRaw<int>("SELECT CASE WHEN OBJECT_ID({0}, 'U') IS NOT NULL THEN 1 ELSE 0 END", tableName)
            .ToListAsync(ct);
        return result.FirstOrDefault() == 1;
    }

    private static async Task RecordMigrationAsync(AppDbContext db, string migrationId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = {0})
            INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES ({0}, {1});
            """,
            [migrationId, "8.0.11"],
            ct);
    }

    private static async Task EnsureDoctorTablesAsync(AppDbContext db, CancellationToken ct)
    {
        if (await TableExistsAsync(db, "DoctorPatients", ct) && await TableExistsAsync(db, "DoctorTestDecisions", ct))
            return;

        if (await TableExistsAsync(db, "DoctorPatients", ct) && !await TableExistsAsync(db, "DoctorTestDecisions", ct))
        {
            await db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS [DoctorTestDecisions];", ct);
            await db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS [DoctorSessionReviews];", ct);
            await db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS [DoctorPatients];", ct);
        }

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE [DoctorPatients] (
                [Id] int NOT NULL IDENTITY,
                [DoctorUserId] int NOT NULL,
                [PatientUserId] int NOT NULL,
                [AssignedAt] datetime2 NOT NULL,
                [LastConsultSessionId] int NULL,
                CONSTRAINT [PK_DoctorPatients] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_DoctorPatients_UserSessions_LastConsultSessionId] FOREIGN KEY ([LastConsultSessionId]) REFERENCES [UserSessions] ([Id]) ON DELETE SET NULL,
                CONSTRAINT [FK_DoctorPatients_Users_DoctorUserId] FOREIGN KEY ([DoctorUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_DoctorPatients_Users_PatientUserId] FOREIGN KEY ([PatientUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
            );

            CREATE UNIQUE INDEX [IX_DoctorPatients_DoctorUserId_PatientUserId] ON [DoctorPatients] ([DoctorUserId], [PatientUserId]);
            CREATE INDEX [IX_DoctorPatients_LastConsultSessionId] ON [DoctorPatients] ([LastConsultSessionId]);
            CREATE INDEX [IX_DoctorPatients_PatientUserId] ON [DoctorPatients] ([PatientUserId]);

            CREATE TABLE [DoctorSessionReviews] (
                [Id] int NOT NULL IDENTITY,
                [SessionId] int NOT NULL,
                [DoctorUserId] int NOT NULL,
                [ClinicalNotes] nvarchar(4000) NOT NULL,
                [HealthAdvice] nvarchar(4000) NOT NULL,
                [ReviewedAt] datetime2 NOT NULL,
                CONSTRAINT [PK_DoctorSessionReviews] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_DoctorSessionReviews_UserSessions_SessionId] FOREIGN KEY ([SessionId]) REFERENCES [UserSessions] ([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_DoctorSessionReviews_Users_DoctorUserId] FOREIGN KEY ([DoctorUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
            );

            CREATE INDEX [IX_DoctorSessionReviews_DoctorUserId] ON [DoctorSessionReviews] ([DoctorUserId]);
            CREATE UNIQUE INDEX [IX_DoctorSessionReviews_SessionId] ON [DoctorSessionReviews] ([SessionId]);

            CREATE TABLE [DoctorTestDecisions] (
                [Id] int NOT NULL IDENTITY,
                [DoctorSessionReviewId] int NOT NULL,
                [MedicalTestId] int NOT NULL,
                [RecommendedTestId] int NULL,
                [Decision] int NOT NULL,
                [Comment] nvarchar(1000) NULL,
                CONSTRAINT [PK_DoctorTestDecisions] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_DoctorTestDecisions_DoctorSessionReviews_DoctorSessionReviewId] FOREIGN KEY ([DoctorSessionReviewId]) REFERENCES [DoctorSessionReviews] ([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_DoctorTestDecisions_MedicalTests_MedicalTestId] FOREIGN KEY ([MedicalTestId]) REFERENCES [MedicalTests] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_DoctorTestDecisions_RecommendedTests_RecommendedTestId] FOREIGN KEY ([RecommendedTestId]) REFERENCES [RecommendedTests] ([Id]) ON DELETE NO ACTION
            );

            CREATE INDEX [IX_DoctorTestDecisions_DoctorSessionReviewId] ON [DoctorTestDecisions] ([DoctorSessionReviewId]);
            CREATE INDEX [IX_DoctorTestDecisions_MedicalTestId] ON [DoctorTestDecisions] ([MedicalTestId]);
            CREATE INDEX [IX_DoctorTestDecisions_RecommendedTestId] ON [DoctorTestDecisions] ([RecommendedTestId]);
            """,
            ct);
    }
}
