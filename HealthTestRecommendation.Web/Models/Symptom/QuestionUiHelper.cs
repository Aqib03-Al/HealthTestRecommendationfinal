using System.Text.Json;
using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Models.Symptom;

public static class QuestionUiHelper
{
    public static List<string>? ParseOptions(string? optionsJson)
    {
        if (string.IsNullOrWhiteSpace(optionsJson)) return null;
        try
        {
            return JsonSerializer.Deserialize<List<string>>(optionsJson);
        }
        catch
        {
            return null;
        }
    }

    public static List<string>? GetOptionsForQuestion(Question q) => ParseOptions(q.OptionsJson);
}
