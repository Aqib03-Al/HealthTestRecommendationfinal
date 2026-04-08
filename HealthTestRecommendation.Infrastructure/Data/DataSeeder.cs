using HealthTestRecommendation.Core.Entities;
using Microsoft.EntityFrameworkCore;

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

        if (!await db.Symptoms.AnyAsync())
        {
            var symptoms = new List<Symptom>
            {
                new() { Name = "Headache", Category = "General", DisplayOrder = 1 },
                new() { Name = "Fever", Category = "General", DisplayOrder = 2 },
                new() { Name = "Cough", Category = "Respiratory", DisplayOrder = 3 },
                new() { Name = "Fatigue", Category = "General", DisplayOrder = 4 },
                new() { Name = "Dizziness", Category = "General", DisplayOrder = 5 }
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
                new Question { SymptomId = by["Dizziness"], QuestionText = "How often do you feel dizzy?", QuestionType = "Frequency", OrderIndex = 1 }
            );
            await db.SaveChangesAsync();
        }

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
    }
}
