using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Infrastructure;

public static class SessionAuthExtensions
{
    public static void SetCurrentUser(this ISession session, User user)
    {
        session.SetInt32("UserId", user.Id);
        session.SetString("UserName", user.Name);
        session.SetInt32("UserRole", (int)user.Role);
    }
    public static int? GetCurrentUserId(this ISession session) => session.GetInt32("UserId");
    public static string? GetCurrentUserName(this ISession session) => session.GetString("UserName");
    public static bool IsAdmin(this ISession session) => session.GetInt32("UserRole") == (int)UserRole.Admin;
    public static bool IsDoctor(this ISession session) => session.GetInt32("UserRole") == (int)UserRole.Doctor;
    public static bool IsPatient(this ISession session) => session.GetInt32("UserRole") == (int)UserRole.Patient;
    public static UserRole? GetUserRole(this ISession session)
    {
        var role = session.GetInt32("UserRole");
        return role.HasValue ? (UserRole)role.Value : null;
    }
    public static bool IsAuthenticated(this ISession session) => session.GetCurrentUserId().HasValue;
    public static void ClearUser(this ISession session) { session.Remove("UserId"); session.Remove("UserName"); session.Remove("UserRole"); }
}
