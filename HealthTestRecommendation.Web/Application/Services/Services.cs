using HealthTestRecommendation.Core.DTOs;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;

namespace HealthTestRecommendation.Application.Services;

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

    public async Task<RecommendationResultDto?> SubmitAndGetRecommendationsAsync(int sessionId, int? age, string? preExistingConditions, string? gender, CancellationToken ct = default)
    {
        var session = await _sessionRepository.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        var guided = session?.SessionSymptoms.Count > 0;
        if (session == null || (!guided && session.UserResponses.Count == 0)) return null;

        var resolvedGender = string.IsNullOrWhiteSpace(session.User?.Gender) ? gender : session.User.Gender;
        var request = guided
            ? new SymptomAnalysisRequestDto
            {
                SessionId = sessionId,
                Symptoms = session.SessionSymptoms
                    .OrderBy(s => s.Source)
                    .ThenBy(s => s.Id)
                    .Select(s => new SymptomInputDto
                    {
                        Id = s.SymptomId,
                        Name = s.Symptom.Name,
                        MlFeatureName = s.Symptom.MlFeatureName
                    })
                    .DistinctBy(x => x.Id)
                    .ToList(),
                DurationDays = session.DurationDays,
                Frequency = FrequencyWord(session.Frequency),
                Intensity = session.Intensity,
                Age = session.AssessmentAge ?? age ?? session.User?.Age,
                Gender = string.IsNullOrWhiteSpace(session.AssessmentGender) ? resolvedGender : session.AssessmentGender,
                PreExistingConditions = SplitList(session.Conditions)
            }
            : new SymptomAnalysisRequestDto
            {
                SessionId = sessionId,
                Symptoms = session.UserResponses
                    .Select(r => new SymptomInputDto
                    {
                        Id = r.SymptomId,
                        Name = r.Question.Symptom.Name,
                        MlFeatureName = r.Question.Symptom.MlFeatureName
                    })
                    .DistinctBy(x => x.Id)
                    .ToList(),
                DurationDays = ParseMaxInt(session, "Duration"),
                Frequency = ParseHighestFrequency(session),
                Intensity = ParseMaxInt(session, "Intensity"),
                Age = age ?? session.User?.Age,
                Gender = resolvedGender,
                PreExistingConditions = SplitList(preExistingConditions)
            };

        // Call the model first. A failure must leave the session open and unsaved.
        var result = await _recommendationService.GetRecommendationsAsync(request, ct);
        if (!Enum.TryParse<SeverityLevel>(result.SeverityLevel, true, out var sev))
            throw new InvalidOperationException($"Unsupported severity '{result.SeverityLevel}'.");

        if (string.IsNullOrWhiteSpace(session.User?.Gender) && !string.IsNullOrWhiteSpace(resolvedGender))
            session.User!.Gender = ToProfileGender(resolvedGender);

        session.IsSubmitted = true;
        session.SubmittedAt = DateTime.UtcNow;
        await _sessionRepository.UpdateAsync(session, ct);

        var severityResult = await _severityResultRepository.AddAsync(new SeverityResult
        {
            SessionId = sessionId,
            SeverityLevel = sev,
            SeverityConfidence = result.SeverityConfidence.HasValue ? (float)result.SeverityConfidence.Value : null,
            SeverityExplanation = TrimTo(result.SeverityExplanation, 1000),
            ModelVersion = TrimTo(result.ModelVersion, 50),
            AiResponseSnapshotJson = result.RawJson,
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
                Explanation = TrimTo(item.Explanation, 2000) ?? string.Empty,
                Reason = TrimTo(item.Reason, 1000),
                SeverityJustification = TrimTo(item.SeverityJustification, 1000),
                Probability = item.Probability.HasValue ? (float)item.Probability.Value : null,
                Priority = TrimTo(item.Priority, 30)
            });
        }
        if (recs.Count > 0) await _recommendedTestRepository.AddRangeAsync(recs, ct);

        return result;
    }

    private static List<string> SplitList(string? value) =>
        (value ?? "").Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

    private static string? FrequencyWord(int? frequency) => frequency switch
    {
        0 => "Rarely",
        1 => "Sometimes",
        2 => "Often",
        _ => null
    };

    private static string? ToProfileGender(string gender)
    {
        var mapped = gender.Trim().ToLowerInvariant();
        return mapped is "female" or "f" ? "Female" : mapped is "male" or "m" ? "Male" : gender.Trim();
    }

    private static string? TrimTo(string? value, int max)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return value.Length <= max ? value : value[..max];
    }

    private static int? ParseMaxInt(UserSession session, string type)
    {
        var values = session.UserResponses
            .Where(x => x.Question.QuestionType.Equals(type, StringComparison.OrdinalIgnoreCase))
            .Select(x => int.TryParse(x.Value, out var v) ? v : (int?)null)
            .Where(v => v.HasValue)
            .Select(v => v!.Value)
            .ToList();
        return values.Count == 0 ? null : values.Max();
    }

    private static string? ParseHighestFrequency(UserSession session)
    {
        var values = session.UserResponses
            .Where(x => x.Question.QuestionType.Equals("Frequency", StringComparison.OrdinalIgnoreCase))
            .Select(x => NormalizeFrequency(x.Value))
            .Where(x => !string.IsNullOrEmpty(x))
            .ToList();

        if (values.Count == 0) return null;
        if (values.Any(v => v == "Often")) return "Often";
        if (values.Any(v => v == "Sometimes")) return "Sometimes";
        return "Rarely";
    }

    private static string NormalizeFrequency(string value)
    {
        var cleaned = value.Trim().ToLowerInvariant();
        return cleaned switch
        {
            "often" or "frequent" or "daily" or "always" => "Often",
            "sometimes" or "weekly" or "occasionally" => "Sometimes",
            "rarely" or "monthly" or "seldom" => "Rarely",
            _ => string.Empty
        };
    }
}
