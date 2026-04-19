using System.Text.Json;
using HealthTestRecommendation.Core.DTOs;
using HealthTestRecommendation.Core.Interfaces;

namespace HealthTestRecommendation.Web.Services;

public class FileBasedRecommendationService : IRecommendationService
{
    private readonly IMedicalTestRepository _medicalTests;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<FileBasedRecommendationService> _logger;
    private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };

    public FileBasedRecommendationService(
        IMedicalTestRepository medicalTests,
        IWebHostEnvironment environment,
        ILogger<FileBasedRecommendationService> logger)
    {
        _medicalTests = medicalTests;
        _environment = environment;
        _logger = logger;
    }

    public async Task<RecommendationResultDto> GetRecommendationsAsync(SymptomAnalysisRequestDto request, CancellationToken ct = default)
    {
        var rules = await LoadRulesAsync(ct);
        var activeTests = await _medicalTests.GetAllActiveAsync(ct);
        var testsByName = activeTests
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var matchedRules = rules
            .Where(r => RuleMatches(r, request))
            .OrderByDescending(r => r.Priority)
            .ToList();

        if (matchedRules.Count == 0)
        {
            return await BuildFallbackResponseAsync(request, testsByName);
        }

        var severity = ResolveSeverity(matchedRules);
        var recommendations = new List<RecommendedTestItemDto>();
        var seenTestIds = new HashSet<int>();

        foreach (var rule in matchedRules)
        {
            foreach (var testName in rule.RecommendedTests)
            {
                if (!testsByName.TryGetValue(testName, out var test)) continue;
                if (!seenTestIds.Add(test.Id)) continue;

                recommendations.Add(new RecommendedTestItemDto
                {
                    TestId = test.Id,
                    TestName = test.Name,
                    Explanation = rule.Explanation,
                    Reason = rule.Reason,
                    SeverityJustification = rule.SeverityJustification
                });
            }
        }

        if (recommendations.Count == 0)
        {
            return await BuildFallbackResponseAsync(request, testsByName);
        }

        return new RecommendationResultDto
        {
            SeverityLevel = severity,
            RecommendedTests = recommendations
        };
    }

    private async Task<List<RecommendationRuleFileModel>> LoadRulesAsync(CancellationToken ct)
    {
        var filePath = Path.Combine(_environment.ContentRootPath, "Data", "recommendation-rules.json");
        if (!File.Exists(filePath))
        {
            _logger.LogWarning("Recommendation rules file was not found at {Path}", filePath);
            return new List<RecommendationRuleFileModel>();
        }

        await using var stream = File.OpenRead(filePath);
        var root = await JsonSerializer.DeserializeAsync<RecommendationRulesFileRoot>(stream, _jsonOptions, ct);
        return root?.Rules ?? new List<RecommendationRuleFileModel>();
    }

    private static bool RuleMatches(RecommendationRuleFileModel rule, SymptomAnalysisRequestDto request)
    {
        if (rule.Symptoms.Count > 0)
        {
            var requestSymptoms = request.Symptoms.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!rule.Symptoms.Any(s => requestSymptoms.Contains(s))) return false;
        }

        if (rule.MinDurationDays.HasValue && (!request.DurationDays.HasValue || request.DurationDays.Value < rule.MinDurationDays.Value)) return false;
        if (rule.MinIntensity.HasValue && (!request.Intensity.HasValue || request.Intensity.Value < rule.MinIntensity.Value)) return false;
        if (rule.MinAge.HasValue && (!request.Age.HasValue || request.Age.Value < rule.MinAge.Value)) return false;

        if (!string.IsNullOrWhiteSpace(rule.Frequency))
        {
            if (!string.Equals(NormalizeFrequency(request.Frequency), NormalizeFrequency(rule.Frequency), StringComparison.OrdinalIgnoreCase)) return false;
        }

        if (rule.RequiredConditions.Count > 0)
        {
            var requestConditions = request.PreExistingConditions.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!rule.RequiredConditions.Any(c => requestConditions.Contains(c))) return false;
        }

        return true;
    }

    private static string ResolveSeverity(IEnumerable<RecommendationRuleFileModel> rules)
    {
        if (rules.Any(r => r.SeverityLevel.Equals("Severe", StringComparison.OrdinalIgnoreCase))) return "Severe";
        if (rules.Any(r => r.SeverityLevel.Equals("Moderate", StringComparison.OrdinalIgnoreCase))) return "Moderate";
        return "Mild";
    }

    private static Task<RecommendationResultDto> BuildFallbackResponseAsync(
        SymptomAnalysisRequestDto request,
        Dictionary<string, Core.Entities.MedicalTest> testsByName)
    {
        var symptomNames = request.Symptoms.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selectedTestNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Blood Test", "Urine Test" };

        if (symptomNames.Contains("Cough") || symptomNames.Contains("Shortness of Breath") || symptomNames.Contains("Sore Throat"))
            selectedTestNames.Add("Chest X-Ray");

        if (symptomNames.Contains("Chest Pain") || symptomNames.Contains("Dizziness"))
            selectedTestNames.Add("ECG");

        if (symptomNames.Contains("Nausea"))
            selectedTestNames.Add("Liver Function Test");

        if (symptomNames.Contains("Fatigue"))
            selectedTestNames.Add("Thyroid Panel");

        if (request.PreExistingConditions.Any(c => c.Equals("diabetes", StringComparison.OrdinalIgnoreCase)))
            selectedTestNames.Add("Kidney Function Test");

        var recs = new List<RecommendedTestItemDto>();
        foreach (var name in selectedTestNames)
        {
            if (!testsByName.TryGetValue(name, out var test)) continue;
            recs.Add(new RecommendedTestItemDto
            {
                TestId = test.Id,
                TestName = test.Name,
                Explanation = $"This test is selected using validated symptom-to-test fallback mapping for {string.Join(", ", symptomNames)}.",
                Reason = "Deterministic clinical fallback mapping",
                SeverityJustification = "Rule fallback applied with consistent symptom-based logic."
            });
        }

        if (recs.Count == 0)
        {
            var first = testsByName.Values.FirstOrDefault();
            if (first != null)
            {
                recs.Add(new RecommendedTestItemDto
                {
                    TestId = first.Id,
                    TestName = first.Name,
                    Explanation = "A baseline test is returned to avoid empty recommendation output.",
                    Reason = "Minimum valid response",
                    SeverityJustification = "No mapped tests were available in active catalog."
                });
            }
        }

        var severityScore = 0;
        if ((request.Intensity ?? 0) >= 8) severityScore += 3;
        else if ((request.Intensity ?? 0) >= 5) severityScore += 2;
        else if ((request.Intensity ?? 0) >= 3) severityScore += 1;

        if ((request.DurationDays ?? 0) >= 7) severityScore += 3;
        else if ((request.DurationDays ?? 0) >= 4) severityScore += 2;
        else if ((request.DurationDays ?? 0) >= 2) severityScore += 1;

        var frequency = NormalizeFrequency(request.Frequency);
        if (frequency == "Often") severityScore += 2;
        else if (frequency == "Sometimes") severityScore += 1;

        if (request.PreExistingConditions.Count > 0) severityScore += 1;

        var severity = severityScore >= 7 ? "Severe" : severityScore >= 4 ? "Moderate" : "Mild";

        return Task.FromResult(new RecommendationResultDto { SeverityLevel = severity, RecommendedTests = recs });
    }

    private static string NormalizeFrequency(string? input)
    {
        var cleaned = (input ?? string.Empty).Trim().ToLowerInvariant();
        return cleaned switch
        {
            "often" or "frequent" or "daily" or "always" => "Often",
            "sometimes" or "weekly" or "occasionally" => "Sometimes",
            "rarely" or "monthly" or "seldom" => "Rarely",
            _ => string.Empty
        };
    }
}

public class RecommendationRulesFileRoot
{
    public List<RecommendationRuleFileModel> Rules { get; set; } = new();
}

public class RecommendationRuleFileModel
{
    public string RuleName { get; set; } = string.Empty;
    public int Priority { get; set; }
    public string SeverityLevel { get; set; } = "Mild";
    public List<string> Symptoms { get; set; } = new();
    public int? MinDurationDays { get; set; }
    public int? MinIntensity { get; set; }
    public string? Frequency { get; set; }
    public int? MinAge { get; set; }
    public List<string> RequiredConditions { get; set; } = new();
    public List<string> RecommendedTests { get; set; } = new();
    public string Explanation { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? SeverityJustification { get; set; }
}
