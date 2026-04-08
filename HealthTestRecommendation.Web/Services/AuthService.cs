using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;

namespace HealthTestRecommendation.Web.Services;

public class AuthService
{
    private readonly IUserRepository _users;
    public AuthService(IUserRepository users) => _users = users;
    public string HashPassword(string p) => BCrypt.Net.BCrypt.HashPassword(p, workFactor: 10);
    public bool VerifyPassword(string p, string h) => BCrypt.Net.BCrypt.Verify(p, h);
    public async Task<User?> ValidateUserAsync(string email, string password)
    {
        var user = await _users.GetByEmailAsync(email);
        return user != null && VerifyPassword(password, user.PasswordHash) ? user : null;
    }
}
