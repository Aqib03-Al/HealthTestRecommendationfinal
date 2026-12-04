using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Tests.Services;

public class AssessmentCatalogTests
{
    private static AssessmentCatalog RealCatalog() => AssessmentCatalog.Load();

    [Fact]
    public void Real_files_skip_no_rows_and_keep_205_symptoms()
    {
        var catalog = RealCatalog();

        Assert.Equal(205, catalog.SymptomFeatures.Count);
        Assert.Equal(0, catalog.SkippedFollowUpRows);
        Assert.Equal(0, catalog.SkippedRedFlagRows);
        Assert.Equal(149, catalog.FollowUps.Count);
        Assert.Equal(12, catalog.RedFlags.Count);
        Assert.DoesNotContain("age", catalog.SymptomFeatures);
        Assert.Contains("flank_pain", catalog.SymptomFeatures);
        Assert.Contains("pain_radiating_to_groin", catalog.SymptomFeatures);
        Assert.Contains("face_drooping", catalog.SymptomFeatures);
        Assert.Contains("itching_worse_at_night", catalog.SymptomFeatures);
        Assert.Contains("rash_between_fingers", catalog.SymptomFeatures);
        Assert.Contains("weak_urine_stream", catalog.SymptomFeatures);
        Assert.Contains("abnormal_menstruation", catalog.SymptomFeatures);
        Assert.Contains("toothache", catalog.SymptomFeatures);
        Assert.Contains(catalog.FollowUps, q => q.Gender == "Female" && q.AddsFeature == "excessive_hair_growth");
        Assert.Contains(catalog.RedFlags, f => f.Id == "RF10");
    }

    [Fact]
    public void Follow_up_queue_respects_patient_gender()
    {
        var catalog = RealCatalog();
        var male = catalog.BuildQueue(new[] { "burning_micturition", "abnormal_menstruation" }, "Male");
        Assert.Contains(male, q => q.AddsFeature == "testicular_pain");
        Assert.DoesNotContain(male, q => q.AddsFeature == "abnormal_vaginal_discharge");
        Assert.DoesNotContain(male, q => q.AddsFeature == "excessive_hair_growth");

        var female = catalog.BuildQueue(new[] { "abnormal_menstruation" }, "Female");
        Assert.Contains(female, q => q.AddsFeature == "excessive_hair_growth");
        Assert.Contains(female, q => q.AddsFeature == "heavy_menstrual_bleeding");
        Assert.DoesNotContain(female, q => q.AddsFeature == "testicular_pain");

        var femaleBurn = catalog.BuildQueue(new[] { "burning_micturition" }, "Female");
        Assert.Contains(femaleBurn, q => q.AddsFeature == "abnormal_vaginal_discharge");
        Assert.DoesNotContain(femaleBurn, q => q.AddsFeature == "testicular_pain");
    }

    [Fact]
    public void Gender_only_symptoms_are_hidden_from_the_other_sex()
    {
        Assert.True(BodyMapCatalog.IsVisibleForGender("weak_urine_stream", "Male"));
        Assert.False(BodyMapCatalog.IsVisibleForGender("weak_urine_stream", "Female"));
        Assert.True(BodyMapCatalog.IsVisibleForGender("abnormal_menstruation", "Female"));
        Assert.False(BodyMapCatalog.IsVisibleForGender("abnormal_menstruation", "Male"));
        Assert.True(BodyMapCatalog.IsVisibleForGender("chest_pain", "Male"));
        Assert.True(BodyMapCatalog.IsVisibleForGender("chest_pain", "Female"));
    }

    [Fact]
    public void Invalid_feature_rows_are_skipped_and_logged()
    {
        var notes = new List<string>();
        var catalog = AssessmentCatalog.Create(
            new[] { "high_fever", "chills", "age" },
            new[]
            {
                new[] { "high_fever", "Chills?", "urdu", "chills", "1" },
                new[] { "not_a_symptom", "Bad trigger", "urdu", "chills", "1" },
                new[] { "high_fever", "Bad add", "urdu", "age", "2" }
            },
            new[]
            {
                new[] { "RFX", "high_fever;missing", "Stop", "urdu" },
                new[] { "RFY", "high_fever", "Ok", "urdu" }
            },
            notes.Add);

        Assert.Equal(2, catalog.SkippedFollowUpRows);
        Assert.Equal(1, catalog.SkippedRedFlagRows);
        Assert.Single(catalog.FollowUps);
        Assert.Equal("RFY", Assert.Single(catalog.RedFlags).Id);
        Assert.Contains(notes, note => note.Contains("not_a_symptom"));
        Assert.Contains(notes, note => note.Contains("age"));
        Assert.Contains(notes, note => note.Contains("missing"));
    }

    [Fact]
    public void Follow_up_queue_caps_at_eight_and_skips_selected_features()
    {
        var catalog = RealCatalog();
        var capped = catalog.BuildQueue(new[] { "cough", "high_fever" });
        Assert.Equal(8, capped.Count);
        Assert.Equal("phlegm", capped[0].AddsFeature);
        Assert.Equal("chills", capped[6].AddsFeature);

        var skipped = catalog.BuildQueue(new[] { "high_fever", "chills" });
        Assert.DoesNotContain(skipped, question => question.AddsFeature == "chills");
        Assert.Equal(5, skipped.Count);
    }

    [Fact]
    public void Body_map_maps_chest_back_and_filters_chip_lists()
    {
        Assert.Contains("chest_pain", BodyMapCatalog.FeaturesFor("chest"));
        Assert.Contains("chest_pain", BodyMapCatalog.FeaturesFor("chest", "heart"));
        Assert.Contains("back_pain", BodyMapCatalog.FeaturesFor("back"));
        Assert.Contains("flank_pain", BodyMapCatalog.FeaturesFor("urinary"));
        Assert.Contains("lower_right_abdominal_pain", BodyMapCatalog.FeaturesFor("stomach"));
        Assert.Contains("weak_urine_stream", BodyMapCatalog.FeaturesFor("urinary"));
        Assert.Contains("toothache", BodyMapCatalog.FeaturesFor("head"));
        Assert.Contains("fracture_after_minor_injury", BodyMapCatalog.FeaturesFor("back"));
        Assert.Equal("chest", BodyMapCatalog.PrimaryRegion("chest_pain"));
        Assert.Equal("Chest", BodyMapCatalog.RegionLabel("chest"));

        var wholeBodyChips = BodyMapCatalog.ChipFeaturesFor("general");
        Assert.DoesNotContain("family_history", wholeBodyChips);
        Assert.DoesNotContain("coma", wholeBodyChips);
        Assert.DoesNotContain("acute_liver_failure", wholeBodyChips);
        Assert.Equal("high_fever", wholeBodyChips[0]);
        Assert.True(wholeBodyChips.Count > BodyMapCatalog.MaxVisibleChips);
        Assert.Contains(BodyMapCatalog.HistoryFeatures, h => h.Feature == "family_history");
    }

    [Fact]
    public void Red_flags_match_only_when_every_feature_is_present()
    {
        var catalog = RealCatalog();
        var dengue = catalog.Match(new[] { "high_fever", "pain_behind_the_eyes", "bleeding_gums" });
        Assert.Contains(dengue, flag => flag.Id == "RF7");
        Assert.DoesNotContain(dengue, flag => flag.Id == "RF6");

        var chest = catalog.Match(new[] { "chest_pain", "breathlessness" });
        Assert.Equal("RF1", Assert.Single(chest).Id);

        var radiating = catalog.Match(new[] { "chest_pain", "pain_radiating_to_arm_or_jaw" });
        Assert.Equal("RF10", Assert.Single(radiating).Id);

        var pelvic = catalog.Match(new[] { "pelvic_pain", "high_fever" });
        Assert.Equal("RF11", Assert.Single(pelvic).Id);
    }

    [Fact]
    public void Undo_and_skip_follow_the_answer_queue()
    {
        var queue = new List<FollowUpAnswer>
        {
            new() { AddsFeature = "chills", Answer = "No" },
            new() { AddsFeature = "pain_behind_the_eyes" },
            new() { AddsFeature = "bleeding_gums" }
        };

        var present = new HashSet<string>(StringComparer.Ordinal) { "pain_behind_the_eyes" };
        Assert.Equal(2, AssessmentFlow.NextUnanswered(queue, 0, present));

        Assert.True(AssessmentFlow.TryUndoLastAnswer(queue, out var index, out var added));
        Assert.Equal(0, index);
        Assert.Null(added);
        Assert.Null(queue[0].Answer);
    }

    [Fact]
    public async Task Upsert_deactivates_unmapped_symptoms_and_keeps_the_row()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AppDbContext(options);
        var fever = new Symptom { Name = "Fever", MlFeatureName = "high_fever", IsActive = true, Category = "General" };
        var legacy = new Symptom { Name = "Old custom", IsActive = true };
        db.Symptoms.AddRange(fever, legacy);
        await db.SaveChangesAsync();
        db.Questions.Add(new Question
        {
            SymptomId = fever.Id,
            QuestionText = "How many days have you had fever?",
            QuestionType = "Duration",
            OrderIndex = 1
        });
        await db.SaveChangesAsync();

        await DataSeeder.UpsertMlSymptomsAsync(db, new[] { "cough", "high_fever", "age" });

        var all = await db.Symptoms.Include(s => s.Questions).ToListAsync();
        Assert.Equal(3, all.Count);
        Assert.Contains(all, s => s.MlFeatureName == "high_fever" && s.Name == "High fever" && s.IsActive && s.Category == "Symptom");
        Assert.Contains(all, s => s.MlFeatureName == "cough" && s.IsActive);
        var retired = Assert.Single(all, s => s.Name == "Old custom");
        Assert.False(retired.IsActive);
        Assert.Contains(all, s => s.MlFeatureName == "high_fever" && s.Questions.Count == 1);
        Assert.DoesNotContain(all, s => s.MlFeatureName == "age");
    }
}
