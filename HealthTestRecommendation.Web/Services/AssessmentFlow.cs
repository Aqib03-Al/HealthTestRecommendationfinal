using System.Text.Json;
using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Services;

public sealed class FollowUpAnswer
{
    public string Trigger { get; set; } = "";
    public string QuestionEn { get; set; } = "";
    public string AddsFeature { get; set; } = "";
    public int Order { get; set; }
    public string? Answer { get; set; }
}

public static class AssessmentSteps
{
    public const string Welcome = "Welcome";
    public const string Start = "Welcome";
    public const string Age = "Age";
    public const string Gender = "Gender";
    public const string Conditions = "Conditions";
    public const string Symptoms = "Symptoms";
    public const string FollowUp = "FollowUp";
    public const string Days = "Days";
    public const string Intensity = "Intensity";
    public const string Frequency = "Frequency";
    public const string Safety = "Safety";
    public const string Review = "Review";
}

public static class AssessmentCopy
{
    public static string Welcome(string? firstName) =>
        string.IsNullOrEmpty(firstName)
            ? "Let’s understand what you’re feeling"
            : $"Hello {firstName}. Let’s understand what you’re feeling";

    public const string WelcomeSub =
        "A few short clinical questions. About two minutes. Pre-Check suggests useful tests — it is not a diagnosis.";

    public const string Age = "How old are you?";
    public const string AgeSub = "This helps tailor what we ask next.";

    public const string Gender = "What is your sex at birth?";
    public const string GenderSub = "Some symptoms and risks differ by sex.";

    public const string Conditions = "Do any of these apply to you?";
    public const string ConditionsSub = "Select all that apply, or choose None.";

    public const string Symptoms = "What are you feeling?";
    public const string SymptomsSub =
        "Pick at least one symptom. Tap the body where it hurts, or search below — you can add more than one.";

    public const string Days = "How many days have you been feeling like this?";
    public const string DaysSub = "An approximate number is fine.";

    public const string Intensity = "How strong is it right now?";
    public const string IntensitySub = "1 is very mild. 10 is the worst you can imagine.";

    public const string Frequency = "How often are you noticing it?";
    public const string FrequencySub = "Choose the option that fits best.";

    public const string SafetyLead = "Please read this carefully before we continue. It doesn’t change the test suggestions.";
    public const string ReviewLead = "Here’s everything I’ll send. Change anything that looks off, then submit.";

    public static string FollowUpAck(string answer) => answer switch
    {
        "Yes" => "Noted — that helps narrow things down.",
        "No" => "Okay, skipping that one.",
        _ => "No problem — we’ll keep going."
    };
}

public static class AssessmentFlow
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static readonly string[] AnswerChoices = { "Yes", "No", "Not sure" };

    public static string FrequencyLabel(int? frequency) => frequency switch
    {
        0 => "Rarely",
        1 => "Sometimes",
        2 => "Often",
        _ => ""
    };

    public static int? FrequencyValue(string? label)
    {
        var text = (label ?? "").Trim();
        if (text.Equals("Rarely", StringComparison.OrdinalIgnoreCase)) return 0;
        if (text.Equals("Sometimes", StringComparison.OrdinalIgnoreCase)) return 1;
        if (text.Equals("Often", StringComparison.OrdinalIgnoreCase)) return 2;
        return null;
    }

    public static string IntensityEmoji(int intensity) => intensity switch
    {
        <= 2 => "🙂",
        <= 4 => "😐",
        <= 6 => "😟",
        <= 8 => "😣",
        _ => "😫"
    };

    public static string ConditionLabel(string key) => key switch
    {
        "diabetes" => "Diabetes",
        "hypertension" => "Hypertension",
        "asthma" => "Asthma",
        _ => key
    };

    public static (int Current, int Total) Progress(string? step, int followUpIndex, int followUpCount, bool includeSafety)
    {
        var safety = includeSafety ? 1 : 0;
        var follow = Math.Max(followUpCount, 0);
        // Welcome, Age, Gender, Conditions, Symptoms, follow-ups, Days, Intensity, Frequency, optional Safety, Review
        var total = 5 + follow + 3 + safety + 1;
        var current = step switch
        {
            AssessmentSteps.Age => 2,
            AssessmentSteps.Gender => 3,
            AssessmentSteps.Conditions => 4,
            AssessmentSteps.Symptoms => 5,
            AssessmentSteps.FollowUp => 6 + Math.Clamp(followUpIndex, 0, Math.Max(follow - 1, 0)),
            AssessmentSteps.Days => 6 + follow,
            AssessmentSteps.Intensity => 7 + follow,
            AssessmentSteps.Frequency => 8 + follow,
            AssessmentSteps.Safety => 9 + follow,
            AssessmentSteps.Review => total,
            _ => 1
        };
        if (current < 1) current = 1;
        if (current > total) current = total;
        return (current, total);
    }

    public static List<FollowUpAnswer> ReadQueue(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<FollowUpAnswer>();
        return JsonSerializer.Deserialize<List<FollowUpAnswer>>(json, Json) ?? new List<FollowUpAnswer>();
    }

    public static string WriteQueue(IReadOnlyList<FollowUpAnswer> queue) =>
        JsonSerializer.Serialize(queue, Json);

    public static List<FollowUpAnswer> ToAnswers(IEnumerable<FollowUpQuestion> questions) =>
        questions.Select(q => new FollowUpAnswer
        {
            Trigger = q.Trigger,
            QuestionEn = q.QuestionEn,
            AddsFeature = q.AddsFeature,
            Order = q.Order
        }).ToList();

    public static int NextUnanswered(IReadOnlyList<FollowUpAnswer> queue, int start, IReadOnlySet<string> present)
    {
        for (var i = Math.Max(start, 0); i < queue.Count; i++)
        {
            if (!string.IsNullOrEmpty(queue[i].Answer)) continue;
            if (present.Contains(queue[i].AddsFeature)) continue;
            return i;
        }

        return -1;
    }

    /// <summary>
    /// Clears the latest answered follow-up. When that answer was Yes, <paramref name="addedFeature"/> is the feature to remove.
    /// </summary>
    public static bool TryUndoLastAnswer(List<FollowUpAnswer> queue, out int index, out string? addedFeature)
    {
        for (var i = queue.Count - 1; i >= 0; i--)
        {
            if (string.IsNullOrEmpty(queue[i].Answer)) continue;
            addedFeature = queue[i].Answer!.Equals("Yes", StringComparison.OrdinalIgnoreCase)
                ? queue[i].AddsFeature
                : null;
            queue[i].Answer = null;
            index = i;
            return true;
        }

        index = -1;
        addedFeature = null;
        return false;
    }
}

public static class SeverityAdvice
{
    public static string For(SeverityLevel level) => level switch
    {
        SeverityLevel.Mild => "Can usually be managed at home",
        SeverityLevel.Moderate => "See a doctor",
        SeverityLevel.Severe => "Seek emergency care",
        _ => "See a doctor"
    };

    public static string BadgeClass(SeverityLevel level) => level switch
    {
        SeverityLevel.Mild => "badge pc-sev pc-sev-mild",
        SeverityLevel.Moderate => "badge pc-sev pc-sev-moderate",
        SeverityLevel.Severe => "badge pc-sev pc-sev-severe",
        _ => "badge text-bg-secondary"
    };

    public static string BadgeClass(string? level)
    {
        if (string.IsNullOrWhiteSpace(level)) return "badge text-bg-secondary";
        if (Enum.TryParse<SeverityLevel>(level.Trim(), ignoreCase: true, out var parsed))
            return BadgeClass(parsed);
        return level.Trim().ToLowerInvariant() switch
        {
            "mild" => "badge pc-sev pc-sev-mild",
            "moderate" => "badge pc-sev pc-sev-moderate",
            "severe" => "badge pc-sev pc-sev-severe",
            _ => "badge text-bg-secondary"
        };
    }

    public static string PriorityBadgeClass(string? priority)
    {
        if (string.IsNullOrWhiteSpace(priority)) return "badge pc-pri-consider";
        var p = priority.Trim();
        if (p.Equals("Recommended", StringComparison.OrdinalIgnoreCase)) return "badge pc-pri-recommended";
        if (p.Equals("Likely needed", StringComparison.OrdinalIgnoreCase)) return "badge pc-pri-likely";
        if (p.Equals("Consider", StringComparison.OrdinalIgnoreCase)) return "badge pc-pri-consider";
        return "badge pc-pri-consider";
    }
}
