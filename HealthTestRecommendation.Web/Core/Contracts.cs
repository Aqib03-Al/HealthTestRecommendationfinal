using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Core.DTOs
{
    public class RecommendationResultDto
    {
        public string SeverityLevel { get; set; } = string.Empty;
        public double? SeverityConfidence { get; set; }
        public string? SeverityExplanation { get; set; }
        public string? ModelVersion { get; set; }
        public string? RawJson { get; set; }
        public List<RecommendedTestItemDto> RecommendedTests { get; set; } = new();
    }

    public class RecommendedTestItemDto
    {
        public int TestId { get; set; }
        public string TestName { get; set; } = string.Empty;
        public string Explanation { get; set; } = string.Empty;
        public string? Reason { get; set; }
        public string? SeverityJustification { get; set; }
        public double? Probability { get; set; }
        public string? Priority { get; set; }
    }

    public class SymptomAnalysisRequestDto
    {
        public int SessionId { get; set; }
        public List<SymptomInputDto> Symptoms { get; set; } = new();
        public int? DurationDays { get; set; }
        public string? Frequency { get; set; }
        public int? Intensity { get; set; }
        public int? Age { get; set; }
        public string? Gender { get; set; }
        public List<string> PreExistingConditions { get; set; } = new();
    }

    public class SymptomInputDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? MlFeatureName { get; set; }
    }
}

namespace HealthTestRecommendation.Core.Interfaces
{
    public interface IUserRepository
    {
        Task<User?> GetByIdAsync(int id, CancellationToken ct = default);
        Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
        Task<User> AddAsync(User user, CancellationToken ct = default);
        Task UpdateAsync(User user, CancellationToken ct = default);
    }

    public interface ISymptomRepository
    {
        Task<List<Symptom>> GetAllAsync(CancellationToken ct = default);
        Task<List<Symptom>> GetAllActiveAsync(CancellationToken ct = default);
        Task<Symptom?> GetByIdWithQuestionsAsync(int id, CancellationToken ct = default);
        Task<Symptom?> GetByIdAsync(int id, CancellationToken ct = default);
        Task<Symptom> AddAsync(Symptom symptom, CancellationToken ct = default);
        Task UpdateAsync(Symptom symptom, CancellationToken ct = default);
    }

    public interface IQuestionRepository
    {
        Task<List<Question>> GetBySymptomIdAsync(int symptomId, CancellationToken ct = default);
        Task<Question?> GetByIdAsync(int id, CancellationToken ct = default);
    }

    public interface IMedicalTestRepository
    {
        Task<List<MedicalTest>> GetAllAsync(CancellationToken ct = default);
        Task<List<MedicalTest>> GetAllActiveAsync(CancellationToken ct = default);
        Task<MedicalTest?> GetByIdAsync(int id, CancellationToken ct = default);
        Task<MedicalTest> AddAsync(MedicalTest test, CancellationToken ct = default);
        Task UpdateAsync(MedicalTest test, CancellationToken ct = default);
    }

    public interface IUserSessionRepository
    {
        Task<UserSession?> GetByIdWithResponsesAndResultAsync(int id, CancellationToken ct = default);
        Task<UserSession?> GetByIdAsync(int id, CancellationToken ct = default);
        Task<UserSession> AddAsync(UserSession session, CancellationToken ct = default);
        Task UpdateAsync(UserSession session, CancellationToken ct = default);
        Task<List<UserSession>> GetByUserIdAsync(int userId, CancellationToken ct = default);
    }

    public interface ISeverityRuleRepository
    {
        Task<List<SeverityRule>> GetAllActiveAsync(CancellationToken ct = default);
    }

    public interface ISeverityResultRepository
    {
        Task<SeverityResult> AddAsync(SeverityResult result, CancellationToken ct = default);
    }

    public interface IRecommendedTestRepository
    {
        Task AddRangeAsync(IEnumerable<RecommendedTest> recommendedTests, CancellationToken ct = default);
    }

    public interface IRecommendationService
    {
        Task<HealthTestRecommendation.Core.DTOs.RecommendationResultDto> GetRecommendationsAsync(HealthTestRecommendation.Core.DTOs.SymptomAnalysisRequestDto request, CancellationToken ct = default);
    }
}
