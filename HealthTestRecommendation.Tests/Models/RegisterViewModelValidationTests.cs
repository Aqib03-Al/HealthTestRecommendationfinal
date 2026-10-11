using HealthTestRecommendation.Tests.Helpers;
using HealthTestRecommendation.Web.Models.Account;

namespace HealthTestRecommendation.Tests.Models;

public class RegisterViewModelValidationTests
{
    private static RegisterViewModel ValidModel() => new()
    {
        Name = "Ali Khan",
        Email = "ali.khan@example.com",
        Password = "Secret1",
        ConfirmPassword = "Secret1",
        Age = 25,
        Gender = "Male"
    };

    [Fact]
    public void Valid_registration_inputs_pass_validation()
    {
        var (isValid, results) = ValidationHelper.Validate(ValidModel());

        Assert.True(isValid);
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_is_required(string? name)
    {
        var model = ValidModel();
        model.Name = name!;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(RegisterViewModel.Name)));
    }

    [Theory]
    [InlineData("Ab")] // too short
    [InlineData("ABCDEFGHIJKLMNOPQRSTU")] // 21 chars
    public void Name_must_be_between_3_and_20_characters(string name)
    {
        var model = ValidModel();
        model.Name = name;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(RegisterViewModel.Name)));
    }

    [Theory]
    [InlineData("Ali")]
    [InlineData("Ali Khan")]
    [InlineData("MuhammadAliHassan")] // 17 letters
    public void Valid_letter_names_pass(string name)
    {
        var model = ValidModel();
        model.Name = name;

        var (isValid, _) = ValidationHelper.Validate(model);

        Assert.True(isValid);
    }

    [Theory]
    [InlineData("Ali123")]
    [InlineData("Ali@Khan")]
    [InlineData("John_Doe")]
    [InlineData("Name!")]
    [InlineData("A1B")]
    public void Name_rejects_numbers_and_special_characters(string name)
    {
        var model = ValidModel();
        model.Name = name;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(RegisterViewModel.Name)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("user@")]
    [InlineData("@domain.com")]
    public void Email_must_be_valid(string? email)
    {
        var model = ValidModel();
        model.Email = email!;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(RegisterViewModel.Email)));
    }

    [Theory]
    [InlineData("a@b.co")]
    [InlineData("patient@healthtest.local")]
    [InlineData("user.name+tag@example.com")]
    public void Valid_emails_pass(string email)
    {
        var model = ValidModel();
        model.Email = email;

        var (isValid, _) = ValidationHelper.Validate(model);

        Assert.True(isValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    public void Password_must_be_at_least_6_characters(string? password)
    {
        var model = ValidModel();
        model.Password = password!;
        model.ConfirmPassword = password!;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(RegisterViewModel.Password)));
    }

    [Fact]
    public void Password_of_6_characters_is_accepted()
    {
        var model = ValidModel();
        model.Password = "abcdef";
        model.ConfirmPassword = "abcdef";

        var (isValid, _) = ValidationHelper.Validate(model);

        Assert.True(isValid);
    }

    [Fact]
    public void ConfirmPassword_must_match_Password()
    {
        var model = ValidModel();
        model.Password = "Secret1";
        model.ConfirmPassword = "Different1";

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(RegisterViewModel.ConfirmPassword)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100)]
    [InlineData(120)]
    public void Age_must_be_greater_than_0_and_less_than_100(int age)
    {
        var model = ValidModel();
        model.Age = age;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(RegisterViewModel.Age)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(18)]
    [InlineData(99)]
    public void Age_from_1_to_99_passes(int age)
    {
        var model = ValidModel();
        model.Age = age;

        var (isValid, _) = ValidationHelper.Validate(model);

        Assert.True(isValid);
    }

    [Fact]
    public void Age_null_is_not_allowed()
    {
        var model = ValidModel();
        model.Age = null;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.True(ValidationHelper.HasErrorFor(results, nameof(RegisterViewModel.Age)));
    }

    [Fact]
    public void Age_out_of_range_shows_expected_message()
    {
        var model = ValidModel();
        model.Age = 100;

        var (isValid, results) = ValidationHelper.Validate(model);

        Assert.False(isValid);
        Assert.Contains(results, r =>
            r.MemberNames.Contains(nameof(RegisterViewModel.Age)) &&
            r.ErrorMessage != null &&
            r.ErrorMessage.Contains("greater than 0 and less than 100", StringComparison.OrdinalIgnoreCase));
    }
}
