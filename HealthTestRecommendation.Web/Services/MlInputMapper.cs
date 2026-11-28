namespace HealthTestRecommendation.Web.Services;

/// <summary>
/// Maps the MVC assessment fields onto the FastAPI predict contract.
/// </summary>
public static class MlInputMapper
{
    public static string MapGender(string? gender)
    {
        var text = (gender ?? string.Empty).Trim().ToLowerInvariant();
        return text switch
        {
            "male" or "m" or "man" => "male",
            "female" or "f" or "woman" => "female",
            _ => throw new ArgumentException($"Unsupported gender value: '{gender}'.")
        };
    }

    /// <summary>
    /// Rarely = 0, Sometimes = 1, Often = 2. Missing or unknown values use 1.
    /// </summary>
    public static int MapFrequency(string? frequency, out bool usedDefault)
    {
        var text = (frequency ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            usedDefault = true;
            return 1;
        }

        if (text.Equals("Rarely", StringComparison.OrdinalIgnoreCase))
        {
            usedDefault = false;
            return 0;
        }

        if (text.Equals("Sometimes", StringComparison.OrdinalIgnoreCase))
        {
            usedDefault = false;
            return 1;
        }

        if (text.Equals("Often", StringComparison.OrdinalIgnoreCase))
        {
            usedDefault = false;
            return 2;
        }

        usedDefault = true;
        return 1;
    }

    public static int MapDurationDays(int? days, out bool usedDefault)
    {
        if (days.HasValue)
        {
            usedDefault = false;
            return days.Value;
        }

        usedDefault = true;
        return 1;
    }

    public static int MapIntensity(int? intensity, out bool usedDefault)
    {
        if (intensity.HasValue)
        {
            usedDefault = false;
            return intensity.Value;
        }

        usedDefault = true;
        return 5;
    }

    /// <summary>
    /// Keyword match only. Allowed API values: diabetes, hypertension, asthma.
    /// </summary>
    public static IReadOnlyList<string> MapConditions(IEnumerable<string>? raw)
    {
        var found = new List<string>();
        foreach (var item in raw ?? Array.Empty<string>())
        {
            var text = item.Trim().ToLowerInvariant();
            if (text.Length == 0) continue;

            if ((text.Contains("diabetes") || text.Contains("sugar")) && !found.Contains("diabetes"))
                found.Add("diabetes");

            if (IsHypertension(text) && !found.Contains("hypertension"))
                found.Add("hypertension");

            if (text.Contains("asthma") && !found.Contains("asthma"))
                found.Add("asthma");
        }

        return found;
    }

    private static bool IsHypertension(string text)
    {
        if (text.Contains("hypertension") || text.Contains("blood pressure"))
            return true;

        var tokens = text.Split(new[] { ' ', ',', ';', '/', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        return tokens.Any(token => token == "bp");
    }
}
