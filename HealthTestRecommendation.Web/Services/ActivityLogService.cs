using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Infrastructure.Data;

namespace HealthTestRecommendation.Web.Services;

public class ActivityLogService
{
    private readonly AppDbContext _db;

    public ActivityLogService(AppDbContext db)
    {
        _db = db;
    }

    public async Task LogUserAsync(int? userId, string actionType, int? sessionId = null, string? details = null, CancellationToken ct = default)
    {
        _db.SystemActivities.Add(new SystemActivity
        {
            UserId = userId,
            ActionType = actionType,
            SessionId = sessionId,
            Details = details,
            Timestamp = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task LogAdminAsync(int adminUserId, string action, string entityType, string? entityId = null, string? details = null, CancellationToken ct = default)
    {
        _db.AdminLogs.Add(new AdminLog
        {
            AdminUserId = adminUserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details,
            Timestamp = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync(ct);
    }
}
