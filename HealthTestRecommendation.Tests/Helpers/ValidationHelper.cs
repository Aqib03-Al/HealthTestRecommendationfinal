using System.ComponentModel.DataAnnotations;

namespace HealthTestRecommendation.Tests.Helpers;

public static class ValidationHelper
{
    public static (bool IsValid, List<ValidationResult> Results) Validate(object model)
    {
        var context = new ValidationContext(model);
        var results = new List<ValidationResult>();
        var isValid = Validator.TryValidateObject(model, context, results, validateAllProperties: true);
        return (isValid, results);
    }

    public static bool HasErrorFor(IEnumerable<ValidationResult> results, string memberName) =>
        results.Any(r => r.MemberNames.Contains(memberName));
}
