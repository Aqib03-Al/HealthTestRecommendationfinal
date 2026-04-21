using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Infrastructure.Repositories;

public class UserRepository : IUserRepository
{
    private readonly AppDbContext _db;
    public UserRepository(AppDbContext db) => _db = db;
    public Task<User?> GetByIdAsync(int id, CancellationToken ct = default) => _db.Users.FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) => _db.Users.FirstOrDefaultAsync(x => x.Email == email, ct);
    public async Task<User> AddAsync(User user, CancellationToken ct = default) { _db.Users.Add(user); await _db.SaveChangesAsync(ct); return user; }
    public async Task UpdateAsync(User user, CancellationToken ct = default) { _db.Users.Update(user); await _db.SaveChangesAsync(ct); }
}

public class SymptomRepository : ISymptomRepository
{
    private readonly AppDbContext _db;
    public SymptomRepository(AppDbContext db) => _db = db;
    public Task<List<Symptom>> GetAllAsync(CancellationToken ct = default) => _db.Symptoms.OrderBy(x => x.DisplayOrder).ToListAsync(ct);
    public Task<List<Symptom>> GetAllActiveAsync(CancellationToken ct = default) => _db.Symptoms.Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync(ct);
    public Task<Symptom?> GetByIdWithQuestionsAsync(int id, CancellationToken ct = default) => _db.Symptoms.Include(s => s.Questions).FirstOrDefaultAsync(s => s.Id == id, ct);
    public Task<Symptom?> GetByIdAsync(int id, CancellationToken ct = default) => _db.Symptoms.FirstOrDefaultAsync(s => s.Id == id, ct);
    public async Task<Symptom> AddAsync(Symptom symptom, CancellationToken ct = default) { _db.Symptoms.Add(symptom); await _db.SaveChangesAsync(ct); return symptom; }
    public async Task UpdateAsync(Symptom symptom, CancellationToken ct = default) { _db.Symptoms.Update(symptom); await _db.SaveChangesAsync(ct); }
}

public class QuestionRepository : IQuestionRepository
{
    private readonly AppDbContext _db;
    public QuestionRepository(AppDbContext db) => _db = db;
    public Task<List<Question>> GetBySymptomIdAsync(int symptomId, CancellationToken ct = default) => _db.Questions.Where(q => q.SymptomId == symptomId && q.IsActive).OrderBy(q => q.OrderIndex).ToListAsync(ct);
    public Task<Question?> GetByIdAsync(int id, CancellationToken ct = default) => _db.Questions.FirstOrDefaultAsync(q => q.Id == id, ct);
}

public class MedicalTestRepository : IMedicalTestRepository
{
    private readonly AppDbContext _db;
    public MedicalTestRepository(AppDbContext db) => _db = db;
    public Task<List<MedicalTest>> GetAllAsync(CancellationToken ct = default) => _db.MedicalTests.OrderBy(t => t.Name).ToListAsync(ct);
    public Task<List<MedicalTest>> GetAllActiveAsync(CancellationToken ct = default) => _db.MedicalTests.Where(t => t.IsActive).OrderBy(t => t.Name).ToListAsync(ct);
    public Task<MedicalTest?> GetByIdAsync(int id, CancellationToken ct = default) => _db.MedicalTests.FirstOrDefaultAsync(t => t.Id == id, ct);
    public async Task<MedicalTest> AddAsync(MedicalTest test, CancellationToken ct = default) { _db.MedicalTests.Add(test); await _db.SaveChangesAsync(ct); return test; }
    public async Task UpdateAsync(MedicalTest test, CancellationToken ct = default) { _db.MedicalTests.Update(test); await _db.SaveChangesAsync(ct); }
}

public class UserSessionRepository : IUserSessionRepository
{
    private readonly AppDbContext _db;
    public UserSessionRepository(AppDbContext db) => _db = db;
    public Task<UserSession?> GetByIdWithResponsesAndResultAsync(int id, CancellationToken ct = default) => _db.UserSessions
        .Include(s => s.User)
        .Include(s => s.UserResponses).ThenInclude(r => r.Question).ThenInclude(q => q.Symptom)
        .Include(s => s.SeverityResult)!.ThenInclude(sr => sr!.RecommendedTests).ThenInclude(rt => rt.MedicalTest)
        .FirstOrDefaultAsync(s => s.Id == id, ct);
    public Task<UserSession?> GetByIdAsync(int id, CancellationToken ct = default) => _db.UserSessions.FirstOrDefaultAsync(s => s.Id == id, ct);
    public async Task<UserSession> AddAsync(UserSession session, CancellationToken ct = default) { _db.UserSessions.Add(session); await _db.SaveChangesAsync(ct); return session; }
    public async Task UpdateAsync(UserSession session, CancellationToken ct = default) { _db.UserSessions.Update(session); await _db.SaveChangesAsync(ct); }
    public Task<List<UserSession>> GetByUserIdAsync(int userId, CancellationToken ct = default) => _db.UserSessions.Where(s => s.UserId == userId).OrderByDescending(s => s.StartedAt).ToListAsync(ct);
}

public class SeverityRuleRepository : ISeverityRuleRepository
{
    private readonly AppDbContext _db;
    public SeverityRuleRepository(AppDbContext db) => _db = db;
    public Task<List<SeverityRule>> GetAllActiveAsync(CancellationToken ct = default) => _db.SeverityRules.Where(r => r.IsActive).ToListAsync(ct);
}

public class SeverityResultRepository : ISeverityResultRepository
{
    private readonly AppDbContext _db;
    public SeverityResultRepository(AppDbContext db) => _db = db;
    public async Task<SeverityResult> AddAsync(SeverityResult result, CancellationToken ct = default) { _db.SeverityResults.Add(result); await _db.SaveChangesAsync(ct); return result; }
}

public class RecommendedTestRepository : IRecommendedTestRepository
{
    private readonly AppDbContext _db;
    public RecommendedTestRepository(AppDbContext db) => _db = db;
    public async Task AddRangeAsync(IEnumerable<RecommendedTest> recommendedTests, CancellationToken ct = default) { _db.RecommendedTests.AddRange(recommendedTests); await _db.SaveChangesAsync(ct); }
}
