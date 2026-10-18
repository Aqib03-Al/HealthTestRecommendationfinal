using System.Text.Json.Serialization;

namespace HealthTestRecommendation.Web.Services;

public class MlApiOptions
{
    public const string SectionName = "MlApi";
    public string BaseUrl { get; set; } = "http://localhost:8000";
    public int TimeoutSeconds { get; set; } = 15;
}

public class MlPredictRequest
{
    [JsonPropertyName("symptoms")]
    public List<string> Symptoms { get; set; } = new();

    [JsonPropertyName("age")]
    public int Age { get; set; }

    [JsonPropertyName("gender")]
    public string Gender { get; set; } = string.Empty;

    [JsonPropertyName("duration_days")]
    public int DurationDays { get; set; }

    [JsonPropertyName("intensity")]
    public int Intensity { get; set; }

    [JsonPropertyName("frequency")]
    public int Frequency { get; set; } = 1;

    [JsonPropertyName("conditions")]
    public List<string> Conditions { get; set; } = new();
}

public class MlPredictResponse
{
    [JsonPropertyName("severity")]
    public string Severity { get; set; } = string.Empty;

    [JsonPropertyName("severity_confidence")]
    public double SeverityConfidence { get; set; }

    [JsonPropertyName("severity_explanation")]
    public string? SeverityExplanation { get; set; }

    [JsonPropertyName("recommended_tests")]
    public List<MlRecommendedTestDto> RecommendedTests { get; set; } = new();

    [JsonPropertyName("consider_tests")]
    public List<MlConsiderTestDto> ConsiderTests { get; set; } = new();

    [JsonPropertyName("warnings")]
    public List<string> Warnings { get; set; } = new();

    [JsonPropertyName("version")]
    public string? Version { get; set; }
}

public class MlRecommendedTestDto
{
    [JsonPropertyName("test")]
    public string Test { get; set; } = string.Empty;

    [JsonPropertyName("probability")]
    public double Probability { get; set; }

    [JsonPropertyName("priority")]
    public string? Priority { get; set; }

    [JsonPropertyName("explanation")]
    public string? Explanation { get; set; }

    [JsonPropertyName("reasons")]
    public List<string> Reasons { get; set; } = new();
}

public class MlConsiderTestDto
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("probability")]
    public double Probability { get; set; }

    [JsonPropertyName("priority")]
    public string? Priority { get; set; }

    [JsonPropertyName("explanation")]
    public string? Explanation { get; set; }

    [JsonPropertyName("reasons")]
    public List<string> Reasons { get; set; } = new();
}
