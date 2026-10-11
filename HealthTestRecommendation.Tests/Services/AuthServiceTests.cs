using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Services;
using Moq;

namespace HealthTestRecommendation.Tests.Services;

public class AuthServiceTests
{
    private readonly Mock<IUserRepository> _users = new();
    private AuthService CreateSut() => new(_users.Object);

    [Fact]
    public void HashPassword_produces_bcrypt_hash_different_from_plain_text()
    {
        var sut = CreateSut();
        var hash = sut.HashPassword("Patient@123");

        Assert.False(string.IsNullOrWhiteSpace(hash));
        Assert.NotEqual("Patient@123", hash);
        Assert.StartsWith("$2", hash); // BCrypt prefix
    }

    [Fact]
    public void VerifyPassword_returns_true_for_correct_password()
    {
        var sut = CreateSut();
        var hash = sut.HashPassword("Secret1");

        Assert.True(sut.VerifyPassword("Secret1", hash));
    }

    [Fact]
    public void VerifyPassword_returns_false_for_wrong_password()
    {
        var sut = CreateSut();
        var hash = sut.HashPassword("Secret1");

        Assert.False(sut.VerifyPassword("WrongPass", hash));
    }

    [Fact]
    public async Task ValidateUserAsync_returns_user_when_email_and_password_match()
    {
        var sut = CreateSut();
        var hash = sut.HashPassword("Patient@123");
        var user = new User
        {
            Id = 1,
            Email = "patient@healthtest.local",
            PasswordHash = hash,
            Role = UserRole.Patient
        };
        _users.Setup(r => r.GetByEmailAsync("patient@healthtest.local", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var result = await sut.ValidateUserAsync("patient@healthtest.local", "Patient@123");

        Assert.NotNull(result);
        Assert.Equal(1, result!.Id);
    }

    [Fact]
    public async Task ValidateUserAsync_returns_null_when_password_wrong()
    {
        var sut = CreateSut();
        var hash = sut.HashPassword("Patient@123");
        _users.Setup(r => r.GetByEmailAsync("patient@healthtest.local", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Email = "patient@healthtest.local", PasswordHash = hash });

        var result = await sut.ValidateUserAsync("patient@healthtest.local", "WrongPassword");

        Assert.Null(result);
    }

    [Fact]
    public async Task ValidateUserAsync_returns_null_when_email_unknown()
    {
        var sut = CreateSut();
        _users.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var result = await sut.ValidateUserAsync("missing@example.com", "whatever");

        Assert.Null(result);
    }
}
