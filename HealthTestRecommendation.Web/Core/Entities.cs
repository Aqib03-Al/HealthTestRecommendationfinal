namespace HealthTestRecommendation.Core.Entities;

public enum UserRole { Patient = 0, Admin = 1, Doctor = 2 }
public enum SeverityLevel { Mild = 0, Moderate = 1, Severe = 2 }
public enum DoctorTestDecisionType { Confirmed = 0, Rejected = 1, Added = 2 }
public enum SessionSymptomSource { Selected = 0, FollowUp = 1 }

public class User
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public int? Age { get; set; }
    public string? Gender { get; set; }
    public string? PreExistingConditions { get; set; }
    public UserRole Role { get; set; } = UserRole.Patient;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
    public ICollection<UserSession> Sessions { get; set; } = new List<UserSession>();
}

public class Symptom
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? MlFeatureName { get; set; }
    public string? Category { get; set; }
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }
    public ICollection<Question> Questions { get; set; } = new List<Question>();
}

public class Question
{
    public int Id { get; set; }
    public int SymptomId { get; set; }
    public string QuestionText { get; set; } = string.Empty;
    public string QuestionType { get; set; } = string.Empty;
    public int OrderIndex { get; set; }
    public string? OptionsJson { get; set; }
    public bool IsActive { get; set; } = true;
    public Symptom Symptom { get; set; } = null!;
    public ICollection<UserResponse> UserResponses { get; set; } = new List<UserResponse>();
}

public class MedicalTest
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Category { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<RecommendedTest> RecommendedTests { get; set; } = new List<RecommendedTest>();
}

public class UserSession
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SubmittedAt { get; set; }
    public bool IsSubmitted { get; set; }
    public string? SelectedSymptomIds { get; set; }
    public int? AssessmentAge { get; set; }
    public string? AssessmentGender { get; set; }
    public int? DurationDays { get; set; }
    public int? Intensity { get; set; }
    public int? Frequency { get; set; }
    public string? Conditions { get; set; }
    public string? WizardStep { get; set; }
    public int FollowUpIndex { get; set; }
    public string? FollowUpQueueJson { get; set; }
    public bool RedFlagAcknowledged { get; set; }
    public User User { get; set; } = null!;
    public ICollection<UserResponse> UserResponses { get; set; } = new List<UserResponse>();
    public ICollection<SessionSymptom> SessionSymptoms { get; set; } = new List<SessionSymptom>();
    public SeverityResult? SeverityResult { get; set; }
}

public class SessionSymptom
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public int SymptomId { get; set; }
    public SessionSymptomSource Source { get; set; }
    public string? Prompt { get; set; }
    public UserSession Session { get; set; } = null!;
    public Symptom Symptom { get; set; } = null!;
}

public class UserResponse
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public int QuestionId { get; set; }
    public int SymptomId { get; set; }
    public string Value { get; set; } = string.Empty;
    public DateTime AnsweredAt { get; set; } = DateTime.UtcNow;
    public UserSession Session { get; set; } = null!;
    public Question Question { get; set; } = null!;
}

public class SeverityResult
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public SeverityLevel SeverityLevel { get; set; }
    public float? SeverityConfidence { get; set; }
    public string? SeverityExplanation { get; set; }
    public string? ModelVersion { get; set; }
    public string? AiResponseSnapshotJson { get; set; }
    public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;
    public UserSession Session { get; set; } = null!;
    public ICollection<RecommendedTest> RecommendedTests { get; set; } = new List<RecommendedTest>();
}

public class RecommendedTest
{
    public int Id { get; set; }
    public int SeverityResultId { get; set; }
    public int MedicalTestId { get; set; }
    public string Explanation { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? SeverityJustification { get; set; }
    public float? Probability { get; set; }
    public string? Priority { get; set; }
    public SeverityResult SeverityResult { get; set; } = null!;
    public MedicalTest MedicalTest { get; set; } = null!;
}

public class AdminLog
{
    public int Id { get; set; }
    public int AdminUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public class SystemActivity
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public string ActionType { get; set; } = string.Empty;
    public int? SessionId { get; set; }
    public string? Details { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public class DoctorPatient
{
    public int Id { get; set; }
    public int DoctorUserId { get; set; }
    public int PatientUserId { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public int? LastConsultSessionId { get; set; }
    public User Doctor { get; set; } = null!;
    public User Patient { get; set; } = null!;
    public UserSession? LastConsultSession { get; set; }
}

public class DoctorSessionReview
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public int DoctorUserId { get; set; }
    public string ClinicalNotes { get; set; } = string.Empty;
    public string HealthAdvice { get; set; } = string.Empty;
    public DateTime ReviewedAt { get; set; } = DateTime.UtcNow;
    public UserSession Session { get; set; } = null!;
    public User Doctor { get; set; } = null!;
    public ICollection<DoctorTestDecision> TestDecisions { get; set; } = new List<DoctorTestDecision>();
}

public class DoctorTestDecision
{
    public int Id { get; set; }
    public int DoctorSessionReviewId { get; set; }
    public int MedicalTestId { get; set; }
    public int? RecommendedTestId { get; set; }
    public DoctorTestDecisionType Decision { get; set; }
    public string? Comment { get; set; }
    public DoctorSessionReview Review { get; set; } = null!;
    public MedicalTest MedicalTest { get; set; } = null!;
    public RecommendedTest? RecommendedTest { get; set; }
}
