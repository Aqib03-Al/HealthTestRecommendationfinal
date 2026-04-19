using System.ComponentModel.DataAnnotations;
using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Models.Account
{
    public class LoginViewModel
    {
        [Required, EmailAddress, Display(Name = "Email or username")]
        public string Email { get; set; } = string.Empty;
        [Required, DataType(DataType.Password)] public string Password { get; set; } = string.Empty;
    }

    public class RegisterViewModel
    {
        [Required, StringLength(200)] public string Name { get; set; } = string.Empty;
        [Required, EmailAddress] public string Email { get; set; } = string.Empty;
        [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password)] public string Password { get; set; } = string.Empty;
        [DataType(DataType.Password), Compare(nameof(Password))] public string ConfirmPassword { get; set; } = string.Empty;
        [Range(1, 120)] public int? Age { get; set; }
        [StringLength(50)] public string? Gender { get; set; }
        [StringLength(2000)] public string? PreExistingConditions { get; set; }
    }
}

namespace HealthTestRecommendation.Web.Models.Symptom
{
    public class ChatLineVm
    {
        public bool IsAssistant { get; set; }
        public string Body { get; set; } = string.Empty;
    }

    public class FollowUpViewModel
    {
        public int SessionId { get; set; }
        public Question CurrentQuestion { get; set; } = null!;
        public string CurrentSymptomName { get; set; } = string.Empty;
        public List<ChatLineVm> Transcript { get; set; } = new();
        public int StepNumber { get; set; }
        public int TotalSteps { get; set; }
        public List<string>? ChoiceOptions { get; set; }
    }

    public class ReviewViewModel
    {
        public int SessionId { get; set; }
        public List<UserResponse> Responses { get; set; } = new();
        public int? Age { get; set; }
        public string? PreExistingConditions { get; set; }
    }
}
