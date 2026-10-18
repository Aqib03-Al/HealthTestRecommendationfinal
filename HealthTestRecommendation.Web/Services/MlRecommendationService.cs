using System.Net.Http.Json;
using System.Text.Json;
using HealthTestRecommendation.Core.DTOs;
using HealthTestRecommendation.Core.Interfaces;

namespace HealthTestRecommendation.Web.Services;

public class MlRecommendationService : IRecommendationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly IMedicalTestRepository _medicalTests;
    private readonly ILogger<MlRecommendationService> _logger;

    public MlRecommendationService(
        HttpClient http,
        IMedicalTestRepository medicalTests,
        ILogger<MlRecommendationService> logger)
    {
        _http = http;
        _medicalTests = medicalTests;
        _logger = logger;
    }

    public async Task<RecommendationResultDto> GetRecommendationsAsync(
        SymptomAnalysisRequestDto request,
        CancellationToken ct = default)
    {
        var symptoms = new List<string>();
        foreach (var symptom in request.Symptoms)
        {
            if (string.IsNullOrWhiteSpace(symptom.MlFeatureName))
            {
                _logger.LogWarning(
                    "Skipping symptom '{Name}' (id {Id}): MlFeatureName is not set.",
                    symptom.Name,
                    symptom.Id);
                continue;
            }

            var feature = symptom.MlFeatureName.Trim();
            if (!symptoms.Contains(feature, StringComparer.Ordinal))
                symptoms.Add(feature);
        }

        if (symptoms.Count == 0)
            throw new InvalidOperationException("None of the selected symptoms are linked to the analysis model.");

        if (!request.Age.HasValue || request.Age.Value < 1 || request.Age.Value > 120)
            throw new InvalidOperationException("Age is required and must be between 1 and 120.");

        var gender = MlInputMapper.MapGender(request.Gender);

        var frequency = MlInputMapper.MapFrequency(request.Frequency, out var frequencyDefault);
        if (frequencyDefault)
        {
            _logger.LogWarning(
                "Frequency '{Frequency}' is missing or unrecognized. Using default 1.",
                request.Frequency);
        }

        var duration = MlInputMapper.MapDurationDays(request.DurationDays, out var durationDefault);
        if (durationDefault)
            _logger.LogWarning("Duration was missing. Using default 1 day.");

        var intensity = MlInputMapper.MapIntensity(request.Intensity, out var intensityDefault);
        if (intensityDefault)
            _logger.LogWarning("Intensity was missing. Using default 5.");

        if (duration < 0 || duration > 365)
            throw new InvalidOperationException("Duration must be between 0 and 365 days.");
        if (intensity < 1 || intensity > 10)
            throw new InvalidOperationException("Intensity must be between 1 and 10.");

        var body = new MlPredictRequest
        {
            Symptoms = symptoms,
            Age = request.Age.Value,
            Gender = gender,
            DurationDays = duration,
            Intensity = intensity,
            Frequency = frequency,
            Conditions = MlInputMapper.MapConditions(request.PreExistingConditions).ToList()
        };

        string raw;
        MlPredictResponse parsed;
        try
        {
            using var response = await _http.PostAsJsonAsync("predict", body, ct);
            raw = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("ML API returned {Status}: {Body}", (int)response.StatusCode, raw);
                throw new MlServiceUnavailableException(
                    $"The analysis service returned HTTP {(int)response.StatusCode}.");
            }

            parsed = JsonSerializer.Deserialize<MlPredictResponse>(raw, JsonOptions)
                ?? throw new MlServiceUnavailableException("The analysis service returned an empty response.");
        }
        catch (MlServiceUnavailableException)
        {
            throw;
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "ML API timed out.");
            throw new MlServiceUnavailableException("The analysis service timed out.", ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "ML API request failed.");
            throw new MlServiceUnavailableException("The analysis service is currently unavailable.", ex);
        }

        foreach (var warning in parsed.Warnings)
            _logger.LogWarning("ML API warning: {Warning}", warning);

        var catalogue = await _medicalTests.GetAllActiveAsync(ct);
        var testsByName = catalogue
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var items = new List<RecommendedTestItemDto>();
        foreach (var test in parsed.RecommendedTests)
            AddMatchedTest(items, testsByName, test.Test, test.Probability, test.Priority, test.Explanation, test.Reasons);

        foreach (var test in parsed.ConsiderTests)
            AddMatchedTest(
                items,
                testsByName,
                test.Name,
                test.Probability,
                string.IsNullOrWhiteSpace(test.Priority) ? "Consider" : test.Priority,
                test.Explanation,
                test.Reasons);

        return new RecommendationResultDto
        {
            SeverityLevel = parsed.Severity,
            SeverityConfidence = parsed.SeverityConfidence,
            SeverityExplanation = parsed.SeverityExplanation,
            ModelVersion = parsed.Version,
            RawJson = raw,
            RecommendedTests = items
        };
    }

    private void AddMatchedTest(
        List<RecommendedTestItemDto> items,
        Dictionary<string, Core.Entities.MedicalTest> testsByName,
        string testName,
        double probability,
        string? priority,
        string? explanation,
        List<string>? reasons)
    {
        if (string.IsNullOrWhiteSpace(testName))
            return;

        if (!testsByName.TryGetValue(testName.Trim(), out var medicalTest))
        {
            _logger.LogWarning("ML recommended test '{TestName}' was not found in MedicalTests.", testName);
            return;
        }

        var reason = reasons == null || reasons.Count == 0
            ? null
            : string.Join(", ", reasons);

        items.Add(new RecommendedTestItemDto
        {
            TestId = medicalTest.Id,
            TestName = medicalTest.Name,
            Explanation = string.IsNullOrWhiteSpace(explanation) ? "No explanation returned." : explanation.Trim(),
            Reason = reason,
            Probability = probability,
            Priority = priority
        });
    }
}
