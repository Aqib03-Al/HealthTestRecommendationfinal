using HealthTestRecommendation.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Symptom> Symptoms => Set<Symptom>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<MedicalTest> MedicalTests => Set<MedicalTest>();
    public DbSet<SeverityRule> SeverityRules => Set<SeverityRule>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<UserResponse> UserResponses => Set<UserResponse>();
    public DbSet<SeverityResult> SeverityResults => Set<SeverityResult>();
    public DbSet<RecommendedTest> RecommendedTests => Set<RecommendedTest>();
    public DbSet<AdminLog> AdminLogs => Set<AdminLog>();
    public DbSet<SystemActivity> SystemActivities => Set<SystemActivity>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
            e.Property(x => x.Gender).HasMaxLength(50);
            e.Property(x => x.PreExistingConditions).HasMaxLength(2000);
        });
        b.Entity<Symptom>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Category).HasMaxLength(100);
        });
        b.Entity<Question>(e =>
        {
            e.Property(x => x.QuestionText).HasMaxLength(500).IsRequired();
            e.Property(x => x.QuestionType).HasMaxLength(100).IsRequired();
            e.Property(x => x.OptionsJson).HasMaxLength(2000);
        });
        b.Entity<MedicalTest>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1000);
        });
        b.Entity<UserSession>(e =>
        {
            e.Property(x => x.SelectedSymptomIds).HasMaxLength(200);
        });
        b.Entity<UserResponse>(e =>
        {
            e.Property(x => x.Value).HasMaxLength(500).IsRequired();
        });
        b.Entity<SeverityResult>(e => e.Property(x => x.AiResponseSnapshotJson).HasMaxLength(4000));
        b.Entity<RecommendedTest>(e =>
        {
            e.Property(x => x.Explanation).HasMaxLength(2000).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.SeverityJustification).HasMaxLength(1000);
        });
    }
}
