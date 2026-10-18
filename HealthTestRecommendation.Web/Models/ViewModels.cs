using System.ComponentModel.DataAnnotations;
using HealthTestRecommendation.Core.Entities;
using Microsoft.AspNetCore.Http;

namespace HealthTestRecommendation.Web.Models.Account
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Email is required."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [Display(Name = "Email or username")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;
    }

    public class RegisterViewModel
    {
        [Required(ErrorMessage = "Name is required.")]
        [StringLength(20, MinimumLength = 3, ErrorMessage = "Name must be between 3 and 20 characters.")]
        [RegularExpression(@"^[A-Za-z]+(?: [A-Za-z]+)*$",
            ErrorMessage = "Name may only contain letters and spaces (no numbers or special characters).")]
        [Display(Name = "Full name")]
        public string Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email is required."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required.")]
        [StringLength(100, MinimumLength = 6, ErrorMessage = "Password must be at least 6 characters.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please confirm your password.")]
        [DataType(DataType.Password)]
        [Compare(nameof(Password), ErrorMessage = "Password and confirm password do not match.")]
        [Display(Name = "Confirm password")]
        public string ConfirmPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Age is required.")]
        [Range(1, 99, ErrorMessage = "Age must be greater than 0 and less than 100.")]
        public int? Age { get; set; }

        [StringLength(50)] public string? Gender { get; set; }
        [StringLength(2000)] public string? PreExistingConditions { get; set; }
    }

    public class ProfileUpdateViewModel
    {
        [Required, StringLength(200)]
        public string Name { get; set; } = string.Empty;

        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Range(1, 120)]
        public int? Age { get; set; }

        [StringLength(50)]
        public string? Gender { get; set; }

        [StringLength(2000)]
        public string? PreExistingConditions { get; set; }

        [DataType(DataType.Password)]
        public string? CurrentPassword { get; set; }

        [StringLength(100, MinimumLength = 6), DataType(DataType.Password)]
        public string? NewPassword { get; set; }

        [DataType(DataType.Password), Compare(nameof(NewPassword))]
        public string? ConfirmNewPassword { get; set; }

        public IFormFile? ProfileImage { get; set; }
        public string? CurrentImageUrl { get; set; }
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
        public string? Gender { get; set; }
        public string? PreExistingConditions { get; set; }
    }
}
