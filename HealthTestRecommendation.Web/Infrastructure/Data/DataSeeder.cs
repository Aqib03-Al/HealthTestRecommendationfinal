using HealthTestRecommendation.Core.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HealthTestRecommendation.Infrastructure.Data;

public static class DataSeeder
{
    public static async Task SeedAsync(AppDbContext db, IServiceProvider _)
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

        foreach (var symptom in requiredSymptoms)
        {
            var exists = await db.Symptoms.AnyAsync(s => s.Name == symptom.Name);
            if (exists) continue;
            db.Symptoms.Add(symptom);
        }
        await db.SaveChangesAsync();

        var allSymptomsByName = await db.Symptoms.ToDictionaryAsync(s => s.Name, s => s.Id);
        var requiredQuestions = new List<Question>
        {
            new() { SymptomId = allSymptomsByName["Headache"], QuestionText = "How many days have you had the headache?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Headache"], QuestionText = "Rate your pain level (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Headache"], QuestionText = "How often does it occur?", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Fever"], QuestionText = "How many days have you had fever?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Fever"], QuestionText = "Rate your fever discomfort level (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Fever"], QuestionText = "How often are fever spikes happening? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Cough"], QuestionText = "How many days have you had cough?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Cough"], QuestionText = "How severe is the cough (1-10)?", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Cough"], QuestionText = "How often does coughing occur? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Fatigue"], QuestionText = "How long have you felt fatigued (days)?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Fatigue"], QuestionText = "Rate your fatigue intensity (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Fatigue"], QuestionText = "How often do you feel fatigued in a day? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Dizziness"], QuestionText = "How many days have you had dizziness?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Dizziness"], QuestionText = "Rate your dizziness severity (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Dizziness"], QuestionText = "How often do you feel dizzy?", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Chest Pain"], QuestionText = "How many days have you had chest pain?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Chest Pain"], QuestionText = "How intense is the chest pain (1-10)?", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Chest Pain"], QuestionText = "How often does chest pain occur? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Shortness of Breath"], QuestionText = "How many days have you had breathing difficulty?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Shortness of Breath"], QuestionText = "Rate your breathing difficulty (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Shortness of Breath"], QuestionText = "How often do breathing episodes occur? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Nausea"], QuestionText = "How many days have you felt nausea?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Nausea"], QuestionText = "Rate your nausea severity (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Nausea"], QuestionText = "How often do you feel nausea?", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Sore Throat"], QuestionText = "How many days has your throat been sore?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Sore Throat"], QuestionText = "Rate your sore throat discomfort (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Sore Throat"], QuestionText = "How often does throat pain happen? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 },
            new() { SymptomId = allSymptomsByName["Back Pain"], QuestionText = "How many days have you had back pain?", QuestionType = "Duration", OrderIndex = 1 },
            new() { SymptomId = allSymptomsByName["Back Pain"], QuestionText = "Rate your back pain level (1-10).", QuestionType = "Intensity", OrderIndex = 2 },
            new() { SymptomId = allSymptomsByName["Back Pain"], QuestionText = "How often does back pain occur? (Rarely/Sometimes/Often)", QuestionType = "Frequency", OrderIndex = 3 }
        };

        foreach (var question in requiredQuestions)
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
        await UpsertMlTestsAsync(db, _);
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
