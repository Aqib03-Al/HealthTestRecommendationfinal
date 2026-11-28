using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HealthTestRecommendation.Infrastructure.Data;

public static class DataSeeder
{
    public static async Task SeedAsync(AppDbContext db, IServiceProvider services, AssessmentCatalog catalog)
    {
        if (!await db.Users.AnyAsync(u => u.Email == "admin@healthtest.local"))
        {
            db.Users.Add(new User
            {
                Name = "Admin",
                Email = "admin@healthtest.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123", workFactor: 10),
                Role = UserRole.Admin
            });
            await db.SaveChangesAsync();
        }

        if (!await db.Users.AnyAsync(u => u.Email == "patient@healthtest.local"))
        {
            db.Users.Add(new User
            {
                Name = "Demo Patient",
                Email = "patient@healthtest.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Patient@123", workFactor: 10),
                Role = UserRole.Patient,
                Age = 42,
                Gender = "Male",
                PreExistingConditions = "diabetes"
            });
            await db.SaveChangesAsync();
        }

        if (!await db.Users.AnyAsync(u => u.Email == "doctor@healthtest.local"))
        {
            db.Users.Add(new User
            {
                Name = "Dr. Demo",
                Email = "doctor@healthtest.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Doctor@123", workFactor: 10),
                Role = UserRole.Doctor
            });
            await db.SaveChangesAsync();
        }

        if (!await db.Symptoms.AnyAsync())
        {
            var symptoms = new List<Symptom>
            {
                new() { Name = "Headache", Category = "General", DisplayOrder = 1 },
                new() { Name = "Fever", Category = "General", DisplayOrder = 2 },
                new() { Name = "Cough", Category = "Respiratory", DisplayOrder = 3 },
                new() { Name = "Fatigue", Category = "General", DisplayOrder = 4 },
                new() { Name = "Dizziness", Category = "General", DisplayOrder = 5 },
                new() { Name = "Chest Pain", Category = "Cardiac", DisplayOrder = 6 },
                new() { Name = "Shortness of Breath", Category = "Respiratory", DisplayOrder = 7 },
                new() { Name = "Nausea", Category = "Digestive", DisplayOrder = 8 },
                new() { Name = "Sore Throat", Category = "Respiratory", DisplayOrder = 9 },
                new() { Name = "Back Pain", Category = "Musculoskeletal", DisplayOrder = 10 }
            };
            db.Symptoms.AddRange(symptoms);
            await db.SaveChangesAsync();

            var by = symptoms.ToDictionary(s => s.Name, s => s.Id);
            db.Questions.AddRange(
                new Question { SymptomId = by["Headache"], QuestionText = "How many days have you had the headache?", QuestionType = "Duration", OrderIndex = 1 },
                new Question { SymptomId = by["Headache"], QuestionText = "Rate your pain level (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
                new Question { SymptomId = by["Headache"], QuestionText = "How often does it occur?", QuestionType = "Frequency", OrderIndex = 3 },
                new Question { SymptomId = by["Fever"], QuestionText = "How many days have you had fever?", QuestionType = "Duration", OrderIndex = 1 },
                new Question { SymptomId = by["Cough"], QuestionText = "How severe is the cough (1-10)?", QuestionType = "Intensity", OrderIndex = 1 },
                new Question { SymptomId = by["Fatigue"], QuestionText = "How long have you felt fatigued (days)?", QuestionType = "Duration", OrderIndex = 1 },
                new Question { SymptomId = by["Dizziness"], QuestionText = "How often do you feel dizzy?", QuestionType = "Frequency", OrderIndex = 1 },
                new Question { SymptomId = by["Chest Pain"], QuestionText = "How intense is the chest pain (1-10)?", QuestionType = "Intensity", OrderIndex = 1 },
                new Question { SymptomId = by["Shortness of Breath"], QuestionText = "How many days have you had breathing difficulty?", QuestionType = "Duration", OrderIndex = 1 },
                new Question { SymptomId = by["Nausea"], QuestionText = "How often do you feel nausea?", QuestionType = "Frequency", OrderIndex = 1 },
                new Question { SymptomId = by["Sore Throat"], QuestionText = "How many days has your throat been sore?", QuestionType = "Duration", OrderIndex = 1 },
                new Question { SymptomId = by["Back Pain"], QuestionText = "Rate your back pain level (1-10).", QuestionType = "Intensity", OrderIndex = 1 }
            );
            await db.SaveChangesAsync();
        }

        var requiredSymptoms = new List<Symptom>
        {
            new() { Name = "Headache", Category = "General", DisplayOrder = 1 },
            new() { Name = "Fever", Category = "General", DisplayOrder = 2 },
            new() { Name = "Cough", Category = "Respiratory", DisplayOrder = 3 },
            new() { Name = "Fatigue", Category = "General", DisplayOrder = 4 },
            new() { Name = "Dizziness", Category = "General", DisplayOrder = 5 },
            new() { Name = "Chest Pain", Category = "Cardiac", DisplayOrder = 6 },
            new() { Name = "Shortness of Breath", Category = "Respiratory", DisplayOrder = 7 },
            new() { Name = "Nausea", Category = "Digestive", DisplayOrder = 8 },
            new() { Name = "Sore Throat", Category = "Respiratory", DisplayOrder = 9 },
            new() { Name = "Back Pain", Category = "Musculoskeletal", DisplayOrder = 10 }
        };

        var linkedFeatures = (await db.Symptoms.AsNoTracking()
                .Where(s => s.MlFeatureName != null)
                .Select(s => s.MlFeatureName!)
                .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var symptom in requiredSymptoms)
        {
            var exists = await db.Symptoms.AnyAsync(s => s.Name == symptom.Name);
            if (exists) continue;
            if (MlFeatureNames.TryGetValue(symptom.Name, out var feature) && linkedFeatures.Contains(feature)) continue;
            db.Symptoms.Add(symptom);
        }
        await db.SaveChangesAsync();

        var byName = (await db.Symptoms.AsNoTracking().ToListAsync())
            .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        int LegacySymptomId(string name) => byName.TryGetValue(name, out var id) ? id : 0;
        var requiredQuestions = new List<Question>
        {
            new() { SymptomId = LegacySymptomId("Headache"), QuestionText = "How many days have you had the headache?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Headache"), QuestionText = "Rate your pain level (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Headache"), QuestionText = "How often does it occur?", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Fever"), QuestionText = "How many days have you had fever?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Fever"), QuestionText = "Rate your fever discomfort level (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Fever"), QuestionText = "How often are fever spikes happening? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Cough"), QuestionText = "How many days have you had cough?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Cough"), QuestionText = "How severe is the cough (1-10)?", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Cough"), QuestionText = "How often does coughing occur? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Fatigue"), QuestionText = "How long have you felt fatigued (days)?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Fatigue"), QuestionText = "Rate your fatigue intensity (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Fatigue"), QuestionText = "How often do you feel fatigued in a day? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Dizziness"), QuestionText = "How many days have you had dizziness?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Dizziness"), QuestionText = "Rate your dizziness severity (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Dizziness"), QuestionText = "How often do you feel dizzy?", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Chest Pain"), QuestionText = "How many days have you had chest pain?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Chest Pain"), QuestionText = "How intense is the chest pain (1-10)?", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Chest Pain"), QuestionText = "How often does chest pain occur? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Shortness of Breath"), QuestionText = "How many days have you had breathing difficulty?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Shortness of Breath"), QuestionText = "Rate your breathing difficulty (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Shortness of Breath"), QuestionText = "How often do breathing episodes occur? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Nausea"), QuestionText = "How many days have you felt nausea?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Nausea"), QuestionText = "Rate your nausea severity (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Nausea"), QuestionText = "How often do you feel nausea?", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Sore Throat"), QuestionText = "How many days has your throat been sore?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Sore Throat"), QuestionText = "Rate your sore throat discomfort (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Sore Throat"), QuestionText = "How often does throat pain happen? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = LegacySymptomId("Back Pain"), QuestionText = "How many days have you had back pain?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = LegacySymptomId("Back Pain"), QuestionText = "Rate your back pain level (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = LegacySymptomId("Back Pain"), QuestionText = "How often does back pain occur? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 }
        };

        foreach (var question in requiredQuestions.Where(q => q.SymptomId > 0))
        {
            var exists = await db.Questions.AnyAsync(q =>
                q.SymptomId == question.SymptomId &&
                q.QuestionText == question.QuestionText &&
                q.QuestionType == question.QuestionType);
            if (exists) continue;
            db.Questions.Add(question);
        }
        await db.SaveChangesAsync();

        if (!await db.MedicalTests.AnyAsync())
        {
            db.MedicalTests.AddRange(
                new MedicalTest { Name = "Blood Test", Description = "General blood panel", Category = "Lab" },
                new MedicalTest { Name = "Urine Test", Description = "Urine analysis", Category = "Lab" },
                new MedicalTest { Name = "X-Ray", Description = "Radiographic imaging", Category = "Imaging" },
                new MedicalTest { Name = "Chest X-Ray", Description = "Chest radiographic imaging", Category = "Imaging" },
                new MedicalTest { Name = "CT Scan", Description = "Computed tomography", Category = "Imaging" },
                new MedicalTest { Name = "ECG", Description = "Electrocardiogram", Category = "Cardiac" }
            );
            await db.SaveChangesAsync();
        }

        var requiredTests = new List<MedicalTest>
        {
            new() { Name = "Blood Test", Description = "General blood panel", Category = "Lab" },
            new() { Name = "Urine Test", Description = "Urine analysis", Category = "Lab" },
            new() { Name = "Chest X-Ray", Description = "Chest radiographic imaging", Category = "Imaging" },
            new() { Name = "CT Scan", Description = "Computed tomography", Category = "Imaging" },
            new() { Name = "ECG", Description = "Electrocardiogram", Category = "Cardiac" },
            new() { Name = "Lipid Profile", Description = "Cholesterol and triglyceride panel", Category = "Lab" },
            new() { Name = "Liver Function Test", Description = "Evaluates liver enzymes and function", Category = "Lab" },
            new() { Name = "Kidney Function Test", Description = "Measures renal performance markers", Category = "Lab" },
            new() { Name = "Thyroid Panel", Description = "Checks thyroid hormone levels", Category = "Lab" },
            new() { Name = "CRP Test", Description = "Inflammation marker blood test", Category = "Lab" }
        };

        foreach (var required in requiredTests)
        {
            var exists = await db.MedicalTests.AnyAsync(t => t.Name == required.Name);
            if (exists) continue;
            db.MedicalTests.Add(required);
        }
        await db.SaveChangesAsync();

        await ApplyMlFeatureNamesAsync(db);
        await UpsertMlSymptomsAsync(db, catalog.SymptomFeaturesOrdered, services);
        await UpsertMlTestsAsync(db, services);
    }

    private static readonly Dictionary<string, string> MlFeatureNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Headache"] = "headache",
        ["Fever"] = "high_fever",
        ["Cough"] = "cough",
        ["Fatigue"] = "fatigue",
        ["Dizziness"] = "dizziness",
        ["Chest Pain"] = "chest_pain",
        ["Shortness of Breath"] = "breathlessness",
        ["Nausea"] = "nausea",
        ["Sore Throat"] = "throat_irritation",
        ["Back Pain"] = "back_pain"
    };

    private static async Task ApplyMlFeatureNamesAsync(AppDbContext db)
    {
        var symptoms = await db.Symptoms.ToListAsync();
        var changed = false;
        foreach (var symptom in symptoms)
        {
            if (!MlFeatureNames.TryGetValue(symptom.Name, out var feature)) continue;
            if (string.Equals(symptom.MlFeatureName, feature, StringComparison.Ordinal)) continue;
            symptom.MlFeatureName = feature;
            changed = true;
        }

        if (changed) await db.SaveChangesAsync();
    }

    public static async Task UpsertMlSymptomsAsync(AppDbContext db, IReadOnlyList<string> featureNames, IServiceProvider? services = null)
    {
        var features = featureNames
            .Select(name => name.Trim())
            .Where(name => name.Length > 0 && !AssessmentCatalog.IsContextFeature(name))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var existing = await db.Symptoms.ToListAsync();
        var byFeature = existing
            .Where(s => !string.IsNullOrWhiteSpace(s.MlFeatureName))
            .GroupBy(s => s.MlFeatureName!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Id).ToList(), StringComparer.Ordinal);

        var ordered = features
            .Select(feature => (Feature: feature, Name: AssessmentCatalog.ToDisplayName(feature)))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var keepIds = new HashSet<int>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var (feature, name) = ordered[i];
            if (byFeature.TryGetValue(feature, out var rows))
            {
                var primary = rows[0];
                primary.Name = name;
                primary.MlFeatureName = feature;
                primary.Category = "Symptom";
                primary.IsActive = true;
                primary.DisplayOrder = i + 1;
                keepIds.Add(primary.Id);
            }
            else
            {
                db.Symptoms.Add(new Symptom
                {
                    Name = name,
                    MlFeatureName = feature,
                    Category = "Symptom",
                    IsActive = true,
                    DisplayOrder = i + 1
                });
            }
        }

        var deactivated = 0;
        foreach (var symptom in existing)
        {
            if (keepIds.Contains(symptom.Id)) continue;
            if (symptom.IsActive) deactivated++;
            symptom.IsActive = false;
        }

        await db.SaveChangesAsync();

        var logger = services?.GetService<ILoggerFactory>()?.CreateLogger("DataSeeder");
        logger?.LogInformation(
            "ML symptom catalogue: {Active} active, {Deactivated} without an ML mapping set inactive.",
            ordered.Count,
            deactivated);
    }

    private static async Task UpsertMlTestsAsync(AppDbContext db, IServiceProvider services)
    {
        var env = services.GetService<IWebHostEnvironment>();
        var path = env == null
            ? Path.Combine(AppContext.BaseDirectory, "SeedData", "ml_tests.csv")
            : Path.Combine(env.ContentRootPath, "SeedData", "ml_tests.csv");
        if (!File.Exists(path))
            throw new FileNotFoundException($"ML test catalogue not found at {path}");

        var existingNames = (await db.MedicalTests.Select(t => t.Name).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var line in File.ReadAllLines(path).Skip(1))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            var comma = trimmed.IndexOf(',');
            if (comma <= 0) continue;
            var name = trimmed[..comma].Trim();
            var description = trimmed[(comma + 1)..].Trim();
            if (existingNames.Contains(name)) continue;
            db.MedicalTests.Add(new MedicalTest
            {
                Name = name,
                Description = description,
                IsActive = true
            });
            existingNames.Add(name);
        }

        await db.SaveChangesAsync();
    }
}
