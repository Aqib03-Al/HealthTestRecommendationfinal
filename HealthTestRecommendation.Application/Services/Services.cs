using HealthTestRecommendation.Core.DTOs;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;

namespace HealthTestRecommendation.Application.Services;

public class StubRecommendationService : IRecommendationService
{
    private readonly IMedicalTestRepository _testRepository;
    public StubRecommendationService(IMedicalTestRepository testRepository) => _testRepository = testRepository;

    public async Task<RecommendationResultDto> GetRecommendationsAsync(SymptomAnalysisRequestDto request, CancellationToken ct = default)
    {
        var first = (await _testRepository.GetAllActiveAsync(ct)).FirstOrDefault();
        if (first == null) return new RecommendationResultDto { SeverityLevel = "Moderate" };
        return new RecommendationResultDto
        {
            SeverityLevel = "Moderate",
            RecommendedTests = new List<RecommendedTestItemDto>
            {
                new()
                {
                    TestId = first.Id,
                    TestName = first.Name,
                    Explanation = $"Based on your inputs, {first.Name} is recommended. (Stub response, AI integration pending.)",
                    Reason = "Initial symptom-analysis flow",
                    SeverityJustification = "Moderate based on current rules."
                }
            }
        };
    }
}

public class SymptomSubmissionService
{
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IRecommendationService _recommendationService;
    private readonly ISeverityResultRepository _severityResultRepository;
    private readonly IRecommendedTestRepository _recommendedTestRepository;
    private readonly IMedicalTestRepository _medicalTestRepository;

    public SymptomSubmissionService(IUserSessionRepository sessionRepository, IRecommendationService recommendationService, ISeverityResultRepository severityResultRepository, IRecommendedTestRepository recommendedTestRepository, IMedicalTestRepository medicalTestRepository)
    {
        _sessionRepository = sessionRepository;
        _recommendationService = recommendationService;
        _severityResultRepository = severityResultRepository;
        _recommendedTestRepository = recommendedTestRepository;
        _medicalTestRepository = medicalTestRepository;
    }

    public async Task<RecommendationResultDto?> SubmitAndGetRecommendationsAsync(int sessionId, int? age, string? preExistingConditions, CancellationToken ct = default)
    {
        var session = await _sessionRepository.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (session == null || session.UserResponses.Count == 0) return null;

        var request = new SymptomAnalysisRequestDto
        {
            SessionId = sessionId,
            Symptoms = session.UserResponses.Select(r => new SymptomInputDto { Id = r.SymptomId, Name = r.Question.Symptom.Name }).DistinctBy(x => x.Id).ToList(),
            DurationDays = ParseInt(session, "Duration"),
            Frequency = ParseString(session, "Frequency"),
            Intensity = ParseInt(session, "Intensity"),
            Age = age,
            PreExistingConditions = (preExistingConditions ?? "").Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList()
        };

        var result = await _recommendationService.GetRecommendationsAsync(request, ct);
        session.IsSubmitted = true;
        session.SubmittedAt = DateTime.UtcNow;
        await _sessionRepository.UpdateAsync(session, ct);

        Enum.TryParse<SeverityLevel>(result.SeverityLevel, true, out var sev);
        var severityResult = await _severityResultRepository.AddAsync(new SeverityResult
        {
            SessionId = sessionId,
            SeverityLevel = sev,
            CalculatedAt = DateTime.UtcNow
        }, ct);

        var recs = new List<RecommendedTest>();
        foreach (var item in result.RecommendedTests)
        {
            var t = await _medicalTestRepository.GetByIdAsync(item.TestId, ct);
            if (t == null) continue;
            recs.Add(new RecommendedTest
            {
                SeverityResultId = severityResult.Id,
                MedicalTestId = t.Id,
                Explanation = item.Explanation,
                Reason = item.Reason,
                SeverityJustification = item.SeverityJustification
            });
        }
        if (recs.Count > 0) await _recommendedTestRepository.AddRangeAsync(recs, ct);

        return result;
    }

    private static int? ParseInt(UserSession session, string type)
    {
        var r = session.UserResponses.FirstOrDefault(x => x.Question.QuestionType.Equals(type, StringComparison.OrdinalIgnoreCase));
        return r != null && int.TryParse(r.Value, out var v) ? v : null;
    }
    private static string? ParseString(UserSession session, string type) =>
        session.UserResponses.FirstOrDefault(x => x.Question.QuestionType.Equals(type, StringComparison.OrdinalIgnoreCase))?.Value;
}
