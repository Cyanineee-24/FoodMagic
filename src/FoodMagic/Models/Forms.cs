using System.ComponentModel.DataAnnotations;
using FoodMagic.Services;

namespace FoodMagic.Models;

public static class PasswordRules
{
    public const int MinLength = 8;
    public const string TooShort = "Use at least 8 characters.";
}

public sealed class LoginForm
{
    [Required(ErrorMessage = "Enter your email.")]
    [EmailAddress(ErrorMessage = "Enter a valid email, like ana@example.com.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter your password.")]
    public string Password { get; set; } = "";
}

public sealed class RegisterForm
{
    [Required(ErrorMessage = "Enter your name.")]
    [StringLength(60, ErrorMessage = "Keep your name under 60 characters.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Enter your email.")]
    [EmailAddress(ErrorMessage = "Enter a valid email, like ana@example.com.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Choose a password.")]
    [MinLength(PasswordRules.MinLength, ErrorMessage = PasswordRules.TooShort)]
    public string Password { get; set; } = "";

    public HouseholdChoice Choice { get; set; } = HouseholdChoice.Create;

    [HouseholdNameWhenCreating]
    public string? HouseholdName { get; set; }

    [InviteCodeFormat]
    public string? InviteCode { get; set; }
}

public sealed class ForgotPasswordForm
{
    [Required(ErrorMessage = "Enter your email.")]
    [EmailAddress(ErrorMessage = "Enter a valid email, like ana@example.com.")]
    public string Email { get; set; } = "";
}

public sealed class ResetPasswordForm
{
    [Required(ErrorMessage = "Choose a new password.")]
    [MinLength(PasswordRules.MinLength, ErrorMessage = PasswordRules.TooShort)]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Type the new password again.")]
    [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
    public string ConfirmPassword { get; set; } = "";

    public string? Code { get; set; }
}

public sealed class JoinForm
{
    [InviteCodeFormat]
    public string? InviteCode { get; set; }
}

public sealed class CreateHouseholdForm
{
    [Required(ErrorMessage = "Name your household, e.g. Santos household.")]
    [StringLength(60, ErrorMessage = "Keep the household name under 60 characters.")]
    public string Name { get; set; } = "";
}

// Field-level rules, so their errors show together with the other fields' errors
// (whole-form IValidatableObject checks only run once every field is valid).

/// <summary>Household name is required only when the user chose to create a household.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class HouseholdNameWhenCreatingAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        if (context.ObjectInstance is RegisterForm { Choice: not HouseholdChoice.Create }) return ValidationResult.Success;
        var name = (value as string)?.Trim() ?? "";
        var members = context.MemberName is null ? null : new[] { context.MemberName };
        if (name.Length == 0) return new ValidationResult("Name your household, e.g. Santos household.", members);
        if (name.Length > 60) return new ValidationResult("Keep the household name under 60 characters.", members);
        return ValidationResult.Success;
    }
}

/// <summary>Invite code must look like FM-7K2Q9P. On the register form, only when joining.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class InviteCodeFormatAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        if (context.ObjectInstance is RegisterForm { Choice: not HouseholdChoice.Join }) return ValidationResult.Success;
        return Services.InviteCode.Normalize(value as string) is null
            ? new ValidationResult(Services.InviteCode.FormatError, context.MemberName is null ? null : [context.MemberName])
            : ValidationResult.Success;
    }
}
