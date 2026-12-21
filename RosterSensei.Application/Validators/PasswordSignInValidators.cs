using FluentValidation;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Validators;

// Whether the name or email is already taken is checked when the account is made.
public class RegisterDtoValidator : AbstractValidator<RegisterDto>
{
    public RegisterDtoValidator()
    {
        RuleFor(d => d.Username).ValidDisplayName();

        When(d => !string.IsNullOrWhiteSpace(d.Email), () =>
        {
            RuleFor(d => d.Email!.Trim())
                .EmailAddress().WithMessage("Enter a valid email address, or leave it empty.")
                .MaximumLength(256).WithMessage("The email cannot exceed 256 characters.")
                .Must(email => !SeedAccounts.IsSeedEmail(email)).WithMessage("This email domain is reserved.")
                .OverridePropertyName(nameof(RegisterDto.Email));
        });

        RuleFor(d => d.Password).NewPassword();
    }
}

public class LoginDtoValidator : AbstractValidator<LoginDto>
{
    public LoginDtoValidator()
    {
        RuleFor(d => d.Login)
            .NotEmpty().WithMessage("Enter your name or email.")
            .MaximumLength(256).WithMessage("The name or email cannot exceed 256 characters.");

        RuleFor(d => d.Password)
            .NotEmpty().WithMessage("Enter your password.")
            .MaximumLength(PasswordRules.MaxLength).WithMessage($"The password cannot be longer than {PasswordRules.MaxLength} characters.");
    }
}

public class ChangePasswordDtoValidator : AbstractValidator<ChangePasswordDto>
{
    public ChangePasswordDtoValidator()
    {
        RuleFor(d => d.CurrentPassword)
            .NotEmpty().WithMessage("Enter your current password.")
            .MaximumLength(PasswordRules.MaxLength).WithMessage($"The password cannot be longer than {PasswordRules.MaxLength} characters.");

        RuleFor(d => d.NewPassword).NewPassword();
    }
}

public static class PasswordValidation
{
    public static IRuleBuilderOptions<T, string> NewPassword<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Choose a password.")
        .MinimumLength(PasswordRules.MinLength).WithMessage($"The password must be at least {PasswordRules.MinLength} characters long.")
        .MaximumLength(PasswordRules.MaxLength).WithMessage($"The password cannot be longer than {PasswordRules.MaxLength} characters.");
}
