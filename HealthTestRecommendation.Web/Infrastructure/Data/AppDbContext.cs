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
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<UserResponse> UserResponses => Set<UserResponse>();
    public DbSet<SessionSymptom> SessionSymptoms => Set<SessionSymptom>();
    public DbSet<SeverityResult> SeverityResults => Set<SeverityResult>();
    public DbSet<RecommendedTest> RecommendedTests => Set<RecommendedTest>();
    public DbSet<AdminLog> AdminLogs => Set<AdminLog>();
    public DbSet<SystemActivity> SystemActivities => Set<SystemActivity>();
    public DbSet<DoctorPatient> DoctorPatients => Set<DoctorPatient>();
    public DbSet<DoctorSessionReview> DoctorSessionReviews => Set<DoctorSessionReview>();
    public DbSet<DoctorTestDecision> DoctorTestDecisions => Set<DoctorTestDecision>();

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
            e.Property(x => x.MlFeatureName).HasMaxLength(100);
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
            e.Property(x => x.AssessmentGender).HasMaxLength(20);
            e.Property(x => x.Conditions).HasMaxLength(200);
            e.Property(x => x.WizardStep).HasMaxLength(40);
            e.Property(x => x.FollowUpQueueJson).HasColumnType("nvarchar(max)");
        });
        b.Entity<SessionSymptom>(e =>
        {
            e.Property(x => x.Prompt).HasMaxLength(500);
            e.HasOne(x => x.Session).WithMany(s => s.SessionSymptoms).HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Symptom).WithMany().HasForeignKey(x => x.SymptomId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.SessionId);
        });
        b.Entity<UserResponse>(e =>
        {
            e.Property(x => x.Value).HasMaxLength(500).IsRequired();
        });
        b.Entity<SeverityResult>(e =>
        {
            // Full ML JSON can exceed 4000 characters once explanations are included.
            e.Property(x => x.AiResponseSnapshotJson).HasColumnType("nvarchar(max)");
            e.Property(x => x.SeverityExplanation).HasMaxLength(1000);
            e.Property(x => x.ModelVersion).HasMaxLength(50);
        });
        b.Entity<RecommendedTest>(e =>
        {
            e.Property(x => x.Explanation).HasMaxLength(2000).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.SeverityJustification).HasMaxLength(1000);
            e.Property(x => x.Priority).HasMaxLength(30);
        });

        b.Entity<DoctorPatient>(e =>
        {
            e.HasIndex(x => new { x.DoctorUserId, x.PatientUserId }).IsUnique();
            e.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.LastConsultSession).WithMany().HasForeignKey(x => x.LastConsultSessionId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DoctorSessionReview>(e =>
        {
            e.HasIndex(x => x.SessionId).IsUnique();
            e.Property(x => x.ClinicalNotes).HasMaxLength(4000).IsRequired();
            e.Property(x => x.HealthAdvice).HasMaxLength(4000).IsRequired();
            e.HasOne(x => x.Session).WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorUserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DoctorTestDecision>(e =>
        {
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.HasOne(x => x.Review).WithMany(r => r.TestDecisions).HasForeignKey(x => x.DoctorSessionReviewId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.MedicalTest).WithMany().HasForeignKey(x => x.MedicalTestId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.RecommendedTest).WithMany().HasForeignKey(x => x.RecommendedTestId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
