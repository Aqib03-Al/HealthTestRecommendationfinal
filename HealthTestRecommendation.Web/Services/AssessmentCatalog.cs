using System.Text.Json;

namespace HealthTestRecommendation.Web.Services;

public sealed class FollowUpQuestion
{
    public string Trigger { get; init; } = "";
    public string QuestionEn { get; init; } = "";
    public string QuestionRomanUrdu { get; init; } = "";
    public string AddsFeature { get; init; } = "";
    public int Order { get; init; }
}

public sealed class RedFlagRule
{
    public string Id { get; init; } = "";
    public IReadOnlyList<string> AllOf { get; init; } = Array.Empty<string>();
    public string MessageEn { get; init; } = "";
    public string MessageRomanUrdu { get; init; } = "";
}

/// <summary>
/// ML symptom list plus follow-up and red-flag rows whose feature names exist in that list.
/// Context columns (age, gender, duration, and so on) are not symptoms.
/// </summary>
public sealed class AssessmentCatalog
{
    public const int MaxFollowUps = 8;

    public static readonly string[] ContextFeatures =
    {
        "age", "gender", "is_female", "duration_days", "intensity", "frequency",
        "has_diabetes", "has_hypertension", "has_asthma", "symptoms"
    };

    public static readonly (string Label, string Feature)[] CommonSymptoms =
    {
        ("Fever", "high_fever"),
        ("Cough", "cough"),
        ("Headache", "headache"),
        ("Stomach pain", "stomach_pain"),
        ("Burning urination", "burning_micturition"),
        ("Diarrhoea", "diarrhoea"),
        ("Fatigue", "fatigue"),
        ("Chest pain", "chest_pain"),
        ("Itching", "itching"),
        ("Sore throat", "throat_irritation")
    };

    /// <summary>Simple body regions for the symptom picker. General covers fever/fatigue and anything else.</summary>
    public static readonly (string Id, string Label)[] BodyRegions =
    {
        ("head", "Head"),
        ("throat", "Throat"),
        ("chest", "Chest"),
        ("abdomen", "Stomach"),
        ("back", "Back"),
        ("urinary", "Urinary"),
        ("skin", "Skin"),
        ("general", "Whole body")
    };

    public static string RegionForFeature(string feature) => feature switch
    {
        "headache" or "dizziness" or "pain_behind_the_eyes" or "blurred_and_distorted_vision"
            or "sensitivity_to_light" or "slurred_speech" or "weakness_of_one_body_side"
            or "face_drooping" or "spinning_movements" or "loss_of_balance" => "head",
        "throat_irritation" or "patches_in_throat" or "swollen_tonsils" or "painful_swallowing"
            or "runny_nose" or "continuous_sneezing" or "sinus_pressure" => "throat",
        "chest_pain" or "cough" or "breathlessness" or "phlegm" or "blood_in_sputum"
            or "wheezing" or "fast_heart_rate" or "palpitations" or "whooping_cough" => "chest",
        "stomach_pain" or "abdominal_pain" or "belly_pain" or "diarrhoea" or "nausea"
            or "vomiting" or "constipation" or "bloody_stool" or "acidity" or "indigestion"
            or "cramps" or "distention_of_abdomen" or "swelling_of_stomach" => "abdomen",
        "back_pain" or "flank_pain" or "neck_pain" or "pain_radiating_to_groin" => "back",
        "burning_micturition" or "blood_in_urine" or "foul_smell_of_urine" or "polyuria"
            or "continuous_feel_of_urine" or "dark_urine" or "yellow_urine" or "reduced_urine" => "urinary",
        "itching" or "skin_rash" or "itching_worse_at_night" or "rash_between_fingers"
            or "skin_peeling" or "blister" or "red_spots_over_body" or "nodal_skin_eruptions" => "skin",
        _ => "general"
    };

    private readonly Dictionary<string, List<FollowUpQuestion>> _byTrigger;

    public IReadOnlySet<string> SymptomFeatures { get; }
    public IReadOnlyList<string> SymptomFeaturesOrdered { get; }
    public IReadOnlyList<FollowUpQuestion> FollowUps { get; }
    public IReadOnlyList<RedFlagRule> RedFlags { get; }
    public int SkippedFollowUpRows { get; }
    public int SkippedRedFlagRows { get; }
    public int SkippedRowCount => SkippedFollowUpRows + SkippedRedFlagRows;

    private AssessmentCatalog(
        IReadOnlySet<string> symptoms,
        IReadOnlyList<string> ordered,
        IReadOnlyList<FollowUpQuestion> followUps,
        IReadOnlyList<RedFlagRule> redFlags,
        int skippedFollowUps,
        int skippedRedFlags)
    {
        SymptomFeatures = symptoms;
        SymptomFeaturesOrdered = ordered;
        FollowUps = followUps;
        RedFlags = redFlags;
        SkippedFollowUpRows = skippedFollowUps;
        SkippedRedFlagRows = skippedRedFlags;
        _byTrigger = followUps
            .GroupBy(q => q.Trigger, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(q => q.Order).ToList(), StringComparer.Ordinal);
    }

    public static string ToDisplayName(string feature)
    {
        var spaced = feature.Replace('_', ' ').Trim();
        if (spaced.Length == 0) return spaced;
        return char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }

    public static bool IsContextFeature(string name) =>
        ContextFeatures.Contains(name, StringComparer.Ordinal);

    public static AssessmentCatalog Load(Action<string>? log = null)
    {
        var root = FindRepoRoot();
        return LoadFiles(
            Path.Combine(root, "ai-model", "data", "processed", "feature_list.json"),
            Path.Combine(root, "ai-model", "data", "mapping", "follow_up_questions.csv"),
            Path.Combine(root, "ai-model", "data", "mapping", "red_flags.csv"),
            log);
    }

    public static AssessmentCatalog LoadFiles(string featureListPath, string followUpPath, string redFlagPath, Action<string>? log = null)
    {
        var features = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(featureListPath)) ?? new List<string>();
        var followRows = ReadCsv(followUpPath);
        var redRows = ReadCsv(redFlagPath);
        return Create(features, followRows.Skip(1), redRows.Skip(1), log);
    }

    public static AssessmentCatalog Create(
        IEnumerable<string> featureList,
        IEnumerable<string[]> followUpRows,
        IEnumerable<string[]> redFlagRows,
        Action<string>? log = null)
    {
        var symptoms = featureList
            .Select(name => name.Trim())
            .Where(name => name.Length > 0 && !IsContextFeature(name))
            .ToHashSet(StringComparer.Ordinal);

        var followUps = new List<FollowUpQuestion>();
        var skippedFollow = 0;
        var line = 1;
        foreach (var row in followUpRows)
        {
            line++;
            if (row.Length < 5)
            {
                skippedFollow++;
                log?.Invoke($"Skipping follow-up CSV row {line}: not enough columns.");
                continue;
            }

            var trigger = row[0].Trim();
            var adds = row[3].Trim();
            var invalid = new List<string>();
            if (!symptoms.Contains(trigger)) invalid.Add(trigger);
            if (!symptoms.Contains(adds)) invalid.Add(adds);
            if (invalid.Count > 0)
            {
                skippedFollow++;
                log?.Invoke($"Skipping follow-up CSV row {line}: {string.Join(", ", invalid.Distinct())} is not an ML symptom.");
                continue;
            }

            followUps.Add(new FollowUpQuestion
            {
                Trigger = trigger,
                QuestionEn = row[1].Trim(),
                QuestionRomanUrdu = row[2].Trim(),
                AddsFeature = adds,
                Order = int.TryParse(row[4].Trim(), out var order) ? order : 0
            });
        }

        var redFlags = new List<RedFlagRule>();
        var skippedRed = 0;
        line = 1;
        foreach (var row in redFlagRows)
        {
            line++;
            if (row.Length < 4)
            {
                skippedRed++;
                log?.Invoke($"Skipping red-flag CSV row {line}: not enough columns.");
                continue;
            }

            var parts = row[1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var invalid = parts.Where(part => !symptoms.Contains(part)).ToList();
            if (parts.Length == 0 || invalid.Count > 0)
            {
                skippedRed++;
                var why = parts.Length == 0 ? "all_of is empty" : $"{string.Join(", ", invalid)} is not an ML symptom";
                log?.Invoke($"Skipping red-flag CSV row {line} ({row[0].Trim()}): {why}.");
                continue;
            }

            redFlags.Add(new RedFlagRule
            {
                Id = row[0].Trim(),
                AllOf = parts,
                MessageEn = row[2].Trim(),
                MessageRomanUrdu = row[3].Trim()
            });
        }

        var ordered = symptoms
            .OrderBy(name => ToDisplayName(name), StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new AssessmentCatalog(symptoms, ordered, followUps, redFlags, skippedFollow, skippedRed);
    }

    /// <summary>
    /// Questions for the selected triggers, in selection order then CSV order.
    /// Skips a question whose feature is already selected. Stops at 8.
    /// </summary>
    public IReadOnlyList<FollowUpQuestion> BuildQueue(IReadOnlyList<string> selectedFeatures)
    {
        var present = new HashSet<string>(selectedFeatures, StringComparer.Ordinal);
        var queue = new List<FollowUpQuestion>();
        foreach (var trigger in selectedFeatures)
        {
            if (!_byTrigger.TryGetValue(trigger, out var questions)) continue;
            foreach (var question in questions)
            {
                if (present.Contains(question.AddsFeature)) continue;
                queue.Add(question);
                if (queue.Count == MaxFollowUps) return queue;
            }
        }

        return queue;
    }

    public IReadOnlyList<RedFlagRule> Match(IEnumerable<string> features)
    {
        var present = features.ToHashSet(StringComparer.Ordinal);
        return RedFlags.Where(flag => flag.AllOf.All(present.Contains)).ToList();
    }

    public static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir != null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "ai-model", "data", "processed", "feature_list.json");
            if (File.Exists(candidate)) return dir.FullName;
            dir = dir.Parent;
        }

        throw new FileNotFoundException("Could not find ai-model/data/processed/feature_list.json above the application folder.");
    }

    private static List<string[]> ReadCsv(string path)
    {
        var rows = new List<string[]>();
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.Trim().Length == 0) continue;
            rows.Add(ParseCsvLine(line));
        }

        return rows;
    }

    private static string[] ParseCsvLine(string line)
    {
        var cells = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else quoted = false;
                }
                else current.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',')
            {
                cells.Add(current.ToString());
                current.Clear();
            }
            else current.Append(ch);
        }

        cells.Add(current.ToString());
        return cells.ToArray();
    }
}
