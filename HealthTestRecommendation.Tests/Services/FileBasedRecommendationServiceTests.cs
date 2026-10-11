using HealthTestRecommendation.Core.DTOs;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HealthTestRecommendation.Tests.Services;

public class FileBasedRecommendationServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly Mock<IMedicalTestRepository> _tests = new();
    private readonly Mock<IWebHostEnvironment> _env = new();

    public FileBasedRecommendationServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "htr-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_tempRoot, "Data"));
        _env.Setup(e => e.ContentRootPath).Returns(_tempRoot);

            _tests.Setup(t => t.GetAllActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<MedicalTest>
            {
                new() { Id = 1, Name = "Blood Test", IsActive = true },
                new() { Id = 2, Name = "Urine Test", IsActive = true },
                new() { Id = 3, Name = "Chest X-Ray", IsActive = true },
                new() { Id = 4, Name = "CT Scan", IsActive = true },
                new() { Id = 5, Name = "Thyroid Panel", IsActive = true },
                new() { Id = 6, Name = "Kidney Function Test", IsActive = true },
            });
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { /* ignore */ }
    }

    private FileBasedRecommendationService CreateSut() =>
        new(_tests.Object, _env.Object, NullLogger<FileBasedRecommendationService>.Instance);

    private void WriteRules(string json) =>
        File.WriteAllText(Path.Combine(_tempRoot, "Data", "recommendation-rules.json"), json);

    [Fact]
    public async Task Matching_rule_returns_rule_severity_and_tests()
    {
        WriteRules("""
        {
          "rules": [
            {
              "ruleName": "Persistent fever",
              "priority": 90,
              "severityLevel": "Moderate",
              "symptoms": ["Fever"],
              "minDurationDays": 3,
              "recommendedTests": ["Blood Test", "Urine Test"],
              "explanation": "Fever explanation",
              "reason": "Fever reason",
              "severityJustification": "Fever severity"
            }
          ]
        }
        """);

        var sut = CreateSut();
        var result = await sut.GetRecommendationsAsync(new SymptomAnalysisRequestDto
        {
            Symptoms = new List<SymptomInputDto> { new() { Id = 1, Name = "Fever" } },
            DurationDays = 5,
            Intensity = 4,
            Frequency = "Sometimes"
        });

        Assert.Equal("Moderate", result.SeverityLevel);
        Assert.Equal(2, result.RecommendedTests.Count);
        Assert.Contains(result.RecommendedTests, t => t.TestName == "Blood Test");
        Assert.All(result.RecommendedTests, t => Assert.Equal("Fever explanation", t.Explanation));
    }

    [Fact]
    public async Task No_matching_rule_uses_fallback_and_assigns_severity_by_score()
    {
        WriteRules("""{ "rules": [] }""");

        var sut = CreateSut();
        var result = await sut.GetRecommendationsAsync(new SymptomAnalysisRequestDto
        {
            Symptoms = new List<SymptomInputDto> { new() { Id = 2, Name = "Cough" } },
            DurationDays = 8,
            Intensity = 9,
            Frequency = "Often",
            PreExistingConditions = new List<string> { "diabetes" }
        });

        // intensity 9 => +3, duration 8 => +3, Often => +2, conditions => +1 = 9 => Severe
        Assert.Equal("Severe", result.SeverityLevel);
        Assert.Contains(result.RecommendedTests, t => t.TestName == "Chest X-Ray");
        Assert.Contains(result.RecommendedTests, t => t.TestName == "Kidney Function Test");
    }

    [Fact]
    public async Task Missing_rules_file_uses_fallback()
    {
        // no file written
        var sut = CreateSut();
        var result = await sut.GetRecommendationsAsync(new SymptomAnalysisRequestDto
        {
            Symptoms = new List<SymptomInputDto> { new() { Id = 1, Name = "Fatigue" } },
            DurationDays = 1,
            Intensity = 1
        });

        Assert.False(string.IsNullOrWhiteSpace(result.SeverityLevel));
        Assert.Contains(result.RecommendedTests, t => t.TestName == "Thyroid Panel");
    }
}
