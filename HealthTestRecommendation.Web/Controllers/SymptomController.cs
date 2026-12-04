using HealthTestRecommendation.Application.Services;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Symptom;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
[RequirePatient]
public class SymptomController : Controller
{
    private readonly AppDbContext _db;
    private readonly SymptomSubmissionService _submission;
    private readonly ActivityLogService _activityLog;
    private readonly AssessmentCatalog _catalog;

    public SymptomController(AppDbContext db, SymptomSubmissionService submission, ActivityLogService activityLog, AssessmentCatalog catalog)
    {
        _db = db;
        _submission = submission;
        _activityLog = activityLog;
        _catalog = catalog;
    }

    public async Task<IActionResult> Index(int? sessionId, CancellationToken ct)
    {
        SetPage();
        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");

        if (sessionId.HasValue)
        {
            var owned = await OwnAsync(sessionId.Value, ct);
            if (owned.Error != null) return owned.Error;
            var session = owned.Session!;
            if (session.IsSubmitted) return RedirectToAction("Index", "Results", new { sessionId });
            if (!IsWelcome(session.WizardStep)) return ToStep(session);
            return View(WelcomeVm(session.Id));
        }

        return View(WelcomeVm(null));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Begin(int? sessionId, CancellationToken ct)
    {
        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");
        var user = await _db.Users.FirstAsync(u => u.Id == userId.Value, ct);

        UserSession session;
        if (sessionId.HasValue)
        {
            var owned = await OwnAsync(sessionId.Value, ct);
            if (owned.Error != null) return owned.Error;
            session = owned.Session!;
            if (session.IsSubmitted) return RedirectToAction("Index", "Results", new { sessionId });
        }
        else
        {
            session = new UserSession { UserId = user.Id };
            _db.UserSessions.Add(session);
        }

        session.AssessmentAge ??= user.Age;
        session.AssessmentGender ??= user.Gender;
        if (string.IsNullOrWhiteSpace(session.Conditions) && !string.IsNullOrWhiteSpace(user.PreExistingConditions))
        {
            var mapped = MlInputMapper.MapConditions(Split(user.PreExistingConditions));
            if (mapped.Count > 0)
                session.Conditions = string.Join(",", mapped);
        }
        session.WizardStep = AssessmentSteps.Age;
        await _db.SaveChangesAsync(ct);
        if (!sessionId.HasValue)
            await _activityLog.LogUserAsync(user.Id, "AssessmentStarted", session.Id, "Guided assessment", ct);

        return RedirectToAction(nameof(Age), new { sessionId = session.Id });
    }

    public async Task<IActionResult> Age(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.WizardStep != AssessmentSteps.Age) return ToStep(session);
        SetPage();
        return View("ProfileStep", new ProfileStepViewModel
        {
            Chrome = Chrome(session),
            Kind = "Age",
            Prompt = AssessmentCopy.Age,
            Transcript = BuildTranscript(session, AssessmentSteps.Age),
            Age = session.AssessmentAge
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAge(int sessionId, int? age, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        if (age is null or < 1 or > 120)
        {
            TempData["Error"] = "Age must be between 1 and 120.";
            return RedirectToAction(nameof(Age), new { sessionId });
        }

        var session = owned.Session!;
        session.AssessmentAge = age;
        session.User.Age = age;
        session.WizardStep = AssessmentSteps.Gender;
        RememberReply($"{age}");
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Gender), new { sessionId });
    }

    public async Task<IActionResult> Gender(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.WizardStep != AssessmentSteps.Gender) return ToStep(session);
        SetPage();
        return View("ProfileStep", new ProfileStepViewModel
        {
            Chrome = Chrome(session),
            Kind = "Gender",
            Prompt = AssessmentCopy.Gender,
            Transcript = BuildTranscript(session, AssessmentSteps.Gender),
            Gender = session.AssessmentGender
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveGender(int sessionId, string? gender, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var genderText = (gender ?? "").Trim();
        if (!genderText.Equals("Male", StringComparison.OrdinalIgnoreCase) &&
            !genderText.Equals("Female", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Error"] = "Please choose Male or Female.";
            return RedirectToAction(nameof(Gender), new { sessionId });
        }

        genderText = genderText.Equals("Female", StringComparison.OrdinalIgnoreCase) ? "Female" : "Male";
        var session = owned.Session!;
        session.AssessmentGender = genderText;
        session.User.Gender = genderText;
        session.WizardStep = AssessmentSteps.Conditions;
        RememberReply(genderText);
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Conditions), new { sessionId });
    }

    public async Task<IActionResult> Conditions(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.WizardStep != AssessmentSteps.Conditions) return ToStep(session);
        SetPage();
        return View("ProfileStep", new ProfileStepViewModel
        {
            Chrome = Chrome(session),
            Kind = "Conditions",
            Prompt = AssessmentCopy.Conditions,
            Transcript = BuildTranscript(session, AssessmentSteps.Conditions),
            Conditions = ConditionSet(session.Conditions)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveConditions(int sessionId, string[]? conditions, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;

        var posted = (conditions ?? Array.Empty<string>())
            .Select(value => (value ?? "").Trim().ToLowerInvariant())
            .Where(value => value.Length > 0)
            .Distinct()
            .ToList();
        var choseNone = posted.Contains("none");
        var keys = NormalizeConditions(conditions);

        if (posted.Count == 0 || (!choseNone && keys.Count == 0))
        {
            TempData["Error"] = "Please select at least one condition, or None.";
            return RedirectToAction(nameof(Conditions), new { sessionId });
        }

        if (choseNone)
            keys = new List<string>();

        var session = owned.Session!;
        session.Conditions = choseNone || keys.Count == 0 ? "none" : string.Join(",", keys);
        session.User.PreExistingConditions = keys.Count == 0
            ? null
            : string.Join(", ", keys.Select(AssessmentFlow.ConditionLabel));
        session.WizardStep = AssessmentSteps.Symptoms;
        RememberReply(keys.Count == 0 ? "None" : string.Join(", ", keys.Select(AssessmentFlow.ConditionLabel)));
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Symptoms), new { sessionId });
    }

    public async Task<IActionResult> Symptoms(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.WizardStep != AssessmentSteps.Symptoms) return ToStep(session);

        SetPage();
        var options = await ActiveSymptomsAsync(session.AssessmentGender, ct);
        var selected = session.SessionSymptoms
            .Where(s => s.Source == SessionSymptomSource.Selected)
            .OrderBy(s => s.Id)
            .Select(s => s.SymptomId)
            .ToList();
        var common = new List<SymptomOptionVm>();
        foreach (var chip in AssessmentCatalog.CommonSymptoms)
        {
            var match = options.FirstOrDefault(o => o.Feature == chip.Feature);
            if (match == null) continue;
            common.Add(new SymptomOptionVm
            {
                Id = match.Id,
                Feature = match.Feature,
                Name = chip.Label,
                Region = match.Region,
                RegionLabel = match.RegionLabel
            });
        }

        return View(new SymptomPickViewModel
        {
            Chrome = Chrome(session),
            Transcript = BuildTranscript(session, AssessmentSteps.Symptoms),
            Options = options,
            Common = common,
            SelectedIds = selected
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSymptoms(int sessionId, int[]? symptomIds, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        var posted = (symptomIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToList();
        var known = await _db.Symptoms.Where(s => s.IsActive && s.MlFeatureName != null && posted.Contains(s.Id)).ToListAsync(ct);
        known = known
            .Where(s => BodyMapCatalog.IsVisibleForGender(s.MlFeatureName!, session.AssessmentGender))
            .ToList();
        var byId = known.ToDictionary(s => s.Id);
        var ordered = posted.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        if (ordered.Count == 0)
        {
            TempData["Error"] = "Pick at least one symptom to continue.";
            return RedirectToAction(nameof(Symptoms), new { sessionId });
        }

        _db.SessionSymptoms.RemoveRange(session.SessionSymptoms.ToList());
        session.SessionSymptoms.Clear();
        foreach (var symptom in ordered)
        {
            session.SessionSymptoms.Add(new SessionSymptom
            {
                SymptomId = symptom.Id,
                Source = SessionSymptomSource.Selected
            });
        }

        var queue = AssessmentFlow.ToAnswers(
            _catalog.BuildQueue(ordered.Select(s => s.MlFeatureName!).ToList(), session.AssessmentGender));
        session.FollowUpQueueJson = AssessmentFlow.WriteQueue(queue);
        session.FollowUpIndex = 0;
        session.RedFlagAcknowledged = false;
        var present = ordered.Select(s => s.MlFeatureName!).ToHashSet(StringComparer.Ordinal);
        var next = AssessmentFlow.NextUnanswered(queue, 0, present);
        session.WizardStep = next < 0 ? AssessmentSteps.Days : AssessmentSteps.FollowUp;
        if (next >= 0) session.FollowUpIndex = next;
        RememberReply(string.Join(", ", ordered.Select(s => s.Name).Take(4)) + (ordered.Count > 4 ? "…" : ""));
        await _db.SaveChangesAsync(ct);
        return ToStep(session);
    }

    public async Task<IActionResult> FollowUp(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.WizardStep != AssessmentSteps.FollowUp) return ToStep(session);

        var queue = AssessmentFlow.ReadQueue(session.FollowUpQueueJson);
        var present = FeatureSet(session);
        var index = AssessmentFlow.NextUnanswered(queue, session.FollowUpIndex, present);
        if (index < 0)
        {
            session.WizardStep = AssessmentSteps.Days;
            await _db.SaveChangesAsync(ct);
            return RedirectToAction(nameof(Days), new { sessionId });
        }

        session.FollowUpIndex = index;
        await _db.SaveChangesAsync(ct);
        var item = queue[index];
        SetPage();
        return View("Question", new QuestionStepViewModel
        {
            Chrome = Chrome(session),
            Kind = "FollowUp",
            Prompt = item.QuestionEn,
            Pill = TriggerName(session, item.Trigger),
            FollowUpIndex = index,
            Transcript = BuildFollowUpTranscript(session, queue, index)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AnswerFollowUp(int sessionId, int index, string? value, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        var queue = AssessmentFlow.ReadQueue(session.FollowUpQueueJson);
        var present = FeatureSet(session);
        var expected = AssessmentFlow.NextUnanswered(queue, session.FollowUpIndex, present);
        var choice = AssessmentFlow.AnswerChoices.FirstOrDefault(c => c.Equals((value ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        if (expected < 0 || index != expected || choice == null)
        {
            TempData["Error"] = "Please answer the current question.";
            return RedirectToAction(nameof(FollowUp), new { sessionId });
        }

        queue[index].Answer = choice;
        if (choice == "Yes" && present.Add(queue[index].AddsFeature))
        {
            var symptom = await _db.Symptoms.FirstOrDefaultAsync(s => s.IsActive && s.MlFeatureName == queue[index].AddsFeature, ct);
            if (symptom != null)
            {
                session.SessionSymptoms.Add(new SessionSymptom
                {
                    SymptomId = symptom.Id,
                    Source = SessionSymptomSource.FollowUp,
                    Prompt = queue[index].QuestionEn
                });
            }
        }

        session.RedFlagAcknowledged = false;
        session.FollowUpQueueJson = AssessmentFlow.WriteQueue(queue);
        var next = AssessmentFlow.NextUnanswered(queue, index + 1, present);
        if (next < 0) session.WizardStep = AssessmentSteps.Days;
        else
        {
            session.WizardStep = AssessmentSteps.FollowUp;
            session.FollowUpIndex = next;
        }

        RememberReply(choice);
        await _db.SaveChangesAsync(ct);
        return ToStep(session);
    }

    public async Task<IActionResult> Days(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.WizardStep != AssessmentSteps.Days) return ToStep(session);
        SetPage();
        return View("Question", new QuestionStepViewModel
        {
            Chrome = Chrome(session),
            Kind = "Days",
            Prompt = AssessmentCopy.Days,
            Days = session.DurationDays,
            Transcript = EchoTranscript(AssessmentCopy.Days)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDays(int sessionId, int? days, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        if (days is null or < 0 or > 365)
        {
            TempData["Error"] = "Enter a number of days from 0 to 365.";
            return RedirectToAction(nameof(Days), new { sessionId });
        }

        var session = owned.Session!;
        session.DurationDays = days;
        session.WizardStep = AssessmentSteps.Intensity;
        RememberReply($"{days} day{(days == 1 ? "" : "s")}");
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Intensity), new { sessionId });
    }

    public async Task<IActionResult> Intensity(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.WizardStep != AssessmentSteps.Intensity) return ToStep(session);
        SetPage();
        return View("Question", new QuestionStepViewModel
        {
            Chrome = Chrome(session),
            Kind = "Intensity",
            Prompt = AssessmentCopy.Intensity,
            Intensity = session.Intensity is >= 1 and <= 10 ? session.Intensity.Value : 5,
            Transcript = EchoTranscript(AssessmentCopy.Intensity)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveIntensity(int sessionId, int? intensity, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        if (intensity is null or < 1 or > 10)
        {
            TempData["Error"] = "Intensity must be between 1 and 10.";
            return RedirectToAction(nameof(Intensity), new { sessionId });
        }

        var session = owned.Session!;
        session.Intensity = intensity;
        session.WizardStep = AssessmentSteps.Frequency;
        RememberReply($"{intensity}/10");
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Frequency), new { sessionId });
    }

    public async Task<IActionResult> Frequency(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.WizardStep != AssessmentSteps.Frequency) return ToStep(session);
        SetPage();
        return View("Question", new QuestionStepViewModel
        {
            Chrome = Chrome(session),
            Kind = "Frequency",
            Prompt = AssessmentCopy.Frequency,
            Transcript = EchoTranscript(AssessmentCopy.Frequency)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveFrequency(int sessionId, string? value, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var frequency = AssessmentFlow.FrequencyValue(value);
        if (frequency == null)
        {
            TempData["Error"] = "Choose Rarely, Sometimes, or Often.";
            return RedirectToAction(nameof(Frequency), new { sessionId });
        }

        var session = owned.Session!;
        session.Frequency = frequency;
        var flags = _catalog.Match(FeatureSet(session));
        session.RedFlagAcknowledged = false;
        session.WizardStep = flags.Count > 0 ? AssessmentSteps.Safety : AssessmentSteps.Review;
        RememberReply(AssessmentFlow.FrequencyLabel(frequency));
        await _db.SaveChangesAsync(ct);
        return ToStep(session);
    }

    public async Task<IActionResult> Safety(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        var flags = _catalog.Match(FeatureSet(session));
        if (flags.Count == 0)
        {
            session.WizardStep = AssessmentSteps.Review;
            await _db.SaveChangesAsync(ct);
            return RedirectToAction(nameof(Review), new { sessionId });
        }

        if (session.WizardStep != AssessmentSteps.Safety && session.WizardStep != AssessmentSteps.Review)
            return ToStep(session);

        SetPage();
        return View(new SafetyViewModel
        {
            Chrome = Chrome(session, true),
            Messages = flags.Select(flag => flag.MessageEn).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Acknowledge(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        session.RedFlagAcknowledged = true;
        session.WizardStep = AssessmentSteps.Review;
        RememberReply("I understand");
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Review), new { sessionId });
    }

    public async Task<IActionResult> Review(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        var flags = _catalog.Match(FeatureSet(session));
        if (flags.Count > 0 && !session.RedFlagAcknowledged)
        {
            session.WizardStep = AssessmentSteps.Safety;
            await _db.SaveChangesAsync(ct);
            return RedirectToAction(nameof(Safety), new { sessionId });
        }

        if (session.WizardStep != AssessmentSteps.Review) return ToStep(session);
        SetPage();
        ViewData["Title"] = "Review assessment";
        var conditionKeys = ConditionSet(session.Conditions)
            .Where(key => !key.Equals("none", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return View(new ReviewAssessmentViewModel
        {
            SessionId = sessionId,
            Chrome = Chrome(session, flags.Count > 0),
            Symptoms = session.SessionSymptoms
                .OrderBy(s => s.Source)
                .ThenBy(s => s.Id)
                .Select(s => new ReviewSymptomVm
                {
                    Name = s.Symptom.Name,
                    FromFollowUp = s.Source == SessionSymptomSource.FollowUp,
                    Prompt = s.Prompt
                })
                .ToList(),
            Age = session.AssessmentAge,
            Gender = session.AssessmentGender,
            Days = session.DurationDays,
            Intensity = session.Intensity,
            Frequency = AssessmentFlow.FrequencyLabel(session.Frequency),
            ConditionsLabel = conditionKeys.Count == 0
                ? "None"
                : string.Join(", ", conditionKeys.Select(AssessmentFlow.ConditionLabel))
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        owned.Session!.WizardStep = AssessmentSteps.Welcome;
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index), new { sessionId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Back(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        var queue = AssessmentFlow.ReadQueue(session.FollowUpQueueJson);

        switch (session.WizardStep)
        {
            case AssessmentSteps.Age:
                session.WizardStep = AssessmentSteps.Welcome;
                break;
            case AssessmentSteps.Gender:
                session.WizardStep = AssessmentSteps.Age;
                break;
            case AssessmentSteps.Conditions:
                session.WizardStep = AssessmentSteps.Gender;
                break;
            case AssessmentSteps.Symptoms:
                session.WizardStep = AssessmentSteps.Conditions;
                break;
            case AssessmentSteps.FollowUp:
            case AssessmentSteps.Days:
                if (AssessmentFlow.TryUndoLastAnswer(queue, out var index, out var added))
                {
                    if (!string.IsNullOrEmpty(added)) RemoveFollowUp(session, added);
                    session.FollowUpIndex = index;
                    session.FollowUpQueueJson = AssessmentFlow.WriteQueue(queue);
                    session.WizardStep = AssessmentSteps.FollowUp;
                    session.RedFlagAcknowledged = false;
                }
                else session.WizardStep = AssessmentSteps.Symptoms;
                break;
            case AssessmentSteps.Intensity:
                session.WizardStep = AssessmentSteps.Days;
                break;
            case AssessmentSteps.Frequency:
                session.WizardStep = AssessmentSteps.Intensity;
                break;
            case AssessmentSteps.Safety:
                session.WizardStep = AssessmentSteps.Frequency;
                break;
            case AssessmentSteps.Review:
                session.WizardStep = _catalog.Match(FeatureSet(session)).Count > 0
                    ? AssessmentSteps.Safety
                    : AssessmentSteps.Frequency;
                break;
            default:
                session.WizardStep = AssessmentSteps.Welcome;
                break;
        }

        await _db.SaveChangesAsync(ct);
        return ToStep(session);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int sessionId, CancellationToken ct)
    {
        var owned = await RequireDraftAsync(sessionId, ct);
        if (owned.Error != null) return owned.Error;
        var session = owned.Session!;
        if (session.SessionSymptoms.Count == 0)
        {
            TempData["Error"] = "Pick at least one symptom to continue.";
            return RedirectToAction(nameof(Symptoms), new { sessionId });
        }

        var flags = _catalog.Match(FeatureSet(session));
        if (flags.Count > 0 && !session.RedFlagAcknowledged)
            return RedirectToAction(nameof(Safety), new { sessionId });

        if (string.IsNullOrWhiteSpace(session.AssessmentGender))
        {
            TempData["Error"] = "Please choose Male or Female.";
            return RedirectToAction(nameof(Gender), new { sessionId });
        }

        try
        {
            var result = await _submission.SubmitAndGetRecommendationsAsync(
                sessionId,
                session.AssessmentAge,
                session.Conditions,
                session.AssessmentGender,
                ct);
            if (result == null)
            {
                TempData["Error"] = "The assessment could not be submitted. Please review your answers.";
                return RedirectToAction(nameof(Review), new { sessionId });
            }

            await _activityLog.LogUserAsync(session.UserId, "AssessmentSubmitted", sessionId, "Guided assessment submitted", ct);
            return RedirectToAction("Index", "Results", new { sessionId });
        }
        catch (MlServiceUnavailableException)
        {
            TempData["Error"] = "The analysis service is currently unavailable. Please try again.";
            return RedirectToAction(nameof(Review), new { sessionId });
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Review), new { sessionId });
        }
        catch (ArgumentException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Review), new { sessionId });
        }
    }

    private async Task<List<SymptomOptionVm>> ActiveSymptomsAsync(string? gender, CancellationToken ct)
    {
        var rows = await _db.Symptoms.AsNoTracking()
            .Where(s => s.IsActive && s.MlFeatureName != null)
            .OrderBy(s => s.DisplayOrder)
            .Select(s => new { s.Id, s.Name, Feature = s.MlFeatureName! })
            .ToListAsync(ct);
        return rows
            .Where(s => BodyMapCatalog.IsVisibleForGender(s.Feature, gender))
            .Select(s =>
            {
                var region = BodyMapCatalog.PrimaryRegion(s.Feature);
                return new SymptomOptionVm
                {
                    Id = s.Id,
                    Name = s.Name,
                    Feature = s.Feature,
                    Region = region,
                    RegionLabel = BodyMapCatalog.RegionLabel(region)
                };
            }).ToList();
    }

    private AssessmentChromeModel Chrome(UserSession session, bool includeSafety = false)
    {
        var queue = AssessmentFlow.ReadQueue(session.FollowUpQueueJson);
        var safety = includeSafety || (session.WizardStep is AssessmentSteps.Safety or AssessmentSteps.Review
            && _catalog.Match(FeatureSet(session)).Count > 0);
        var (current, total) = AssessmentFlow.Progress(session.WizardStep, session.FollowUpIndex, queue.Count, safety);
        return new AssessmentChromeModel
        {
            SessionId = session.Id,
            StepNumber = current,
            TotalSteps = total,
            ShowBack = !IsWelcome(session.WizardStep)
        };
    }

    private StartAssessmentViewModel WelcomeVm(int? sessionId)
    {
        var firstName = ViewData["UserFirstName"] as string;
        var (current, total) = AssessmentFlow.Progress(AssessmentSteps.Welcome, 0, 0, false);
        return new StartAssessmentViewModel
        {
            SessionId = sessionId,
            FirstName = firstName,
            Chrome = new AssessmentChromeModel
            {
                SessionId = sessionId ?? 0,
                StepNumber = current,
                TotalSteps = total,
                ShowBack = false
            }
        };
    }

    private IActionResult ToStep(UserSession session) => session.WizardStep switch
    {
        AssessmentSteps.Age => RedirectToAction(nameof(Age), new { sessionId = session.Id }),
        AssessmentSteps.Gender => RedirectToAction(nameof(Gender), new { sessionId = session.Id }),
        AssessmentSteps.Conditions => RedirectToAction(nameof(Conditions), new { sessionId = session.Id }),
        AssessmentSteps.Symptoms => RedirectToAction(nameof(Symptoms), new { sessionId = session.Id }),
        AssessmentSteps.FollowUp => RedirectToAction(nameof(FollowUp), new { sessionId = session.Id }),
        AssessmentSteps.Days => RedirectToAction(nameof(Days), new { sessionId = session.Id }),
        AssessmentSteps.Intensity => RedirectToAction(nameof(Intensity), new { sessionId = session.Id }),
        AssessmentSteps.Frequency => RedirectToAction(nameof(Frequency), new { sessionId = session.Id }),
        AssessmentSteps.Safety => RedirectToAction(nameof(Safety), new { sessionId = session.Id }),
        AssessmentSteps.Review => RedirectToAction(nameof(Review), new { sessionId = session.Id }),
        _ => RedirectToAction(nameof(Index), new { sessionId = session.Id })
    };

    private List<ChatLineVm> BuildTranscript(UserSession session, string currentStep)
    {
        var lines = new List<ChatLineVm>();
        if (currentStep == AssessmentSteps.Age)
            lines.Add(Bot(AssessmentCopy.Welcome(ViewData["UserFirstName"] as string), false));

        if (session.AssessmentAge.HasValue && currentStep is not AssessmentSteps.Age)
        {
            lines.Add(Bot(AssessmentCopy.Age, false));
            lines.Add(UserLine($"{session.AssessmentAge}", false));
        }

        if (!string.IsNullOrWhiteSpace(session.AssessmentGender) && currentStep is AssessmentSteps.Conditions or AssessmentSteps.Symptoms)
        {
            lines.Add(Bot(AssessmentCopy.Gender, false));
            lines.Add(UserLine(session.AssessmentGender!, false));
        }

        if (currentStep == AssessmentSteps.Symptoms)
        {
            lines.Add(Bot(AssessmentCopy.Conditions, false));
            var keys = ConditionSet(session.Conditions)
                .Where(key => !key.Equals("none", StringComparison.OrdinalIgnoreCase))
                .ToList();
            lines.Add(UserLine(keys.Count == 0 ? "None" : string.Join(", ", keys.Select(AssessmentFlow.ConditionLabel)), false));
        }

        lines.Add(Bot(
            currentStep switch
            {
                AssessmentSteps.Age => AssessmentCopy.Age,
                AssessmentSteps.Gender => AssessmentCopy.Gender,
                AssessmentSteps.Conditions => AssessmentCopy.Conditions,
                _ => AssessmentCopy.Symptoms
            },
            true));

        return lines;
    }

    private List<ChatLineVm> BuildFollowUpTranscript(UserSession session, List<FollowUpAnswer> queue, int currentIndex)
    {
        var lines = new List<ChatLineVm>();
        var reply = TempData["LastReply"] as string;
        if (!string.IsNullOrWhiteSpace(reply))
            lines.Add(UserLine(reply!, true));

        for (var i = 0; i < currentIndex; i++)
        {
            if (string.IsNullOrEmpty(queue[i].Answer)) continue;
            lines.Add(Bot(queue[i].QuestionEn, false));
            lines.Add(UserLine(queue[i].Answer!, false));
        }

        lines.Add(Bot(queue[currentIndex].QuestionEn, true));
        return lines;
    }

    private List<ChatLineVm> EchoTranscript(string prompt)
    {
        var lines = new List<ChatLineVm>();
        var reply = TempData["LastReply"] as string;
        if (!string.IsNullOrWhiteSpace(reply))
            lines.Add(UserLine(reply!, true));
        lines.Add(Bot(prompt, true));
        return lines;
    }

    private static ChatLineVm Bot(string body, bool fresh) => new() { IsAssistant = true, Body = body, IsFresh = fresh };
    private static ChatLineVm UserLine(string body, bool fresh) => new() { IsAssistant = false, Body = body, IsFresh = fresh };

    private void RememberReply(string value) => TempData["LastReply"] = value;

    private static bool IsWelcome(string? step) =>
        string.IsNullOrWhiteSpace(step) ||
        step.Equals(AssessmentSteps.Welcome, StringComparison.OrdinalIgnoreCase) ||
        step.Equals("Start", StringComparison.OrdinalIgnoreCase);

    private static HashSet<string> ConditionSet(string? conditions)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parts = Split(conditions).ToList();
        if (parts.Any(part => part.Equals("none", StringComparison.OrdinalIgnoreCase)))
        {
            set.Add("none");
            return set;
        }

        foreach (var key in MlInputMapper.MapConditions(parts))
            set.Add(key);
        return set;
    }

    private static HashSet<string> FeatureSet(UserSession session) =>
        session.SessionSymptoms
            .Select(s => s.Symptom?.MlFeatureName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToHashSet(StringComparer.Ordinal)!;

    private static string TriggerName(UserSession session, string feature) =>
        session.SessionSymptoms.FirstOrDefault(s => s.Symptom?.MlFeatureName == feature)?.Symptom.Name
        ?? AssessmentCatalog.ToDisplayName(feature);

    private void RemoveFollowUp(UserSession session, string feature)
    {
        var row = session.SessionSymptoms.FirstOrDefault(s =>
            s.Source == SessionSymptomSource.FollowUp && s.Symptom?.MlFeatureName == feature);
        if (row == null) return;
        session.SessionSymptoms.Remove(row);
        _db.SessionSymptoms.Remove(row);
    }

    private static List<string> NormalizeConditions(string[]? conditions)
    {
        var keys = new List<string>();
        foreach (var raw in conditions ?? Array.Empty<string>())
        {
            var key = raw.Trim().ToLowerInvariant();
            if (key is "none") continue;
            if ((key is "diabetes" or "hypertension" or "asthma") && !keys.Contains(key))
                keys.Add(key);
        }

        return keys;
    }

    private static IEnumerable<string> Split(string? value) =>
        (value ?? "").Split(',', ';').Select(part => part.Trim()).Where(part => part.Length > 0);

    private async Task<(UserSession? Session, IActionResult? Error)> RequireDraftAsync(int sessionId, CancellationToken ct)
    {
        var owned = await OwnAsync(sessionId, ct);
        if (owned.Error != null) return owned;
        if (owned.Session!.IsSubmitted) return (null, RedirectToAction("Index", "Results", new { sessionId }));
        return owned;
    }

    private async Task<(UserSession? Session, IActionResult? Error)> OwnAsync(int sessionId, CancellationToken ct)
    {
        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return (null, RedirectToAction("Login", "Account"));
        var session = await _db.UserSessions
            .Include(s => s.User)
            .Include(s => s.SessionSymptoms).ThenInclude(item => item.Symptom)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session == null) return (null, NotFound());
        if (session.UserId != userId.Value) return (null, Forbid());
        return (session, null);
    }

    private void SetPage()
    {
        ViewData["PatientNav"] = "symptoms";
        ViewData["Title"] = "Symptom assessment";
        var full = HttpContext.Session.GetCurrentUserName();
        ViewData["UserFullName"] = full;
        if (string.IsNullOrWhiteSpace(full))
        {
            ViewData["UserFirstName"] = null;
            return;
        }

        var parts = full.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        ViewData["UserFirstName"] = parts.Length > 0 ? parts[0] : full;
    }
}
