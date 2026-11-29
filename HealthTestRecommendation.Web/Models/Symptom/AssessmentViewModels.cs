namespace HealthTestRecommendation.Web.Models.Symptom;

public class AssessmentChromeModel
{
    public int SessionId { get; set; }
    public int StepNumber { get; set; }
    public int TotalSteps { get; set; }
    public bool ShowBack { get; set; } = true;
    public int Percent => TotalSteps <= 0 ? 0 : (int)Math.Round(100.0 * StepNumber / TotalSteps);
}

public class ChatLineVm
{
    public bool IsAssistant { get; set; }
    public string Body { get; set; } = string.Empty;
    public bool IsFresh { get; set; }
}

public class StartAssessmentViewModel
{
    public int? SessionId { get; set; }
    public string? FirstName { get; set; }
    public AssessmentChromeModel Chrome { get; set; } = new();
}

public class ProfileStepViewModel
{
    public AssessmentChromeModel Chrome { get; set; } = new();
    public string Kind { get; set; } = "";
    public string Prompt { get; set; } = "";
    public List<ChatLineVm> Transcript { get; set; } = new();
    public int? Age { get; set; }
    public string? Gender { get; set; }
    public HashSet<string> Conditions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class SymptomOptionVm
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Feature { get; set; } = "";
    public string Region { get; set; } = "general";
    public string RegionLabel { get; set; } = "Whole body";
}

public class SymptomPickViewModel
{
    public AssessmentChromeModel Chrome { get; set; } = new();
    public List<ChatLineVm> Transcript { get; set; } = new();
    public List<SymptomOptionVm> Options { get; set; } = new();
    public List<SymptomOptionVm> Common { get; set; } = new();
    public List<int> SelectedIds { get; set; } = new();
}

public class QuestionStepViewModel
{
    public AssessmentChromeModel Chrome { get; set; } = new();
    public string Kind { get; set; } = "";
    public string Prompt { get; set; } = "";
    public string? Pill { get; set; }
    public List<ChatLineVm> Transcript { get; set; } = new();
    public int FollowUpIndex { get; set; }
    public int? Days { get; set; }
    public int Intensity { get; set; } = 5;
}

public class SafetyViewModel
{
    public AssessmentChromeModel Chrome { get; set; } = new();
    public List<string> Messages { get; set; } = new();
}

public class ReviewSymptomVm
{
    public string Name { get; set; } = "";
    public bool FromFollowUp { get; set; }
    public string? Prompt { get; set; }
}

public class ReviewAssessmentViewModel
{
    public int SessionId { get; set; }
    public AssessmentChromeModel Chrome { get; set; } = new();
    public List<ReviewSymptomVm> Symptoms { get; set; } = new();
    public int? Age { get; set; }
    public string? Gender { get; set; }
    public int? Days { get; set; }
    public int? Intensity { get; set; }
    public string Frequency { get; set; } = "";
    public string ConditionsLabel { get; set; } = "None";
}
