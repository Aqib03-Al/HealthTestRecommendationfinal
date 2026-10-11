using HealthTestRecommendation.Tests.Helpers;
using HealthTestRecommendation.Web.Models.Account;

namespace HealthTestRecommendation.Tests.Models;

public class LoginViewModelValidationTests
{
    private static LoginViewModel ValidModel() => new()
    {
        Email = "patient@healthtest.local",
        Password = "Patient@123"
    };

    [Fact]
    public void Valid_login_inputs_pass_validation()
    {
        var (isValid, results) = ValidationHelper.Validate(ValidModel());

        Assert.True(isValid);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Email_is_required(string? email)
    {
        var model = ValidModel();
        model.Email = email!;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(LoginViewModel.Email)));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("user@")]
    [InlineData("plainaddress")]
    public void Email_must_be_valid_format(string email)
    {
        var model = ValidModel();
        model.Email = email;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(LoginViewModel.Email)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Password_is_required(string? password)
    {
        var model = ValidModel();
        model.Password = password!;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(LoginViewModel.Password)));
    }

    [Fact]
    public void Missing_email_and_password_produce_two_errors()
    {
        var model = new LoginViewModel { Email = "", Password = "" };

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(LoginViewModel.Email)));
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(LoginViewModel.Password)));
    }
}
