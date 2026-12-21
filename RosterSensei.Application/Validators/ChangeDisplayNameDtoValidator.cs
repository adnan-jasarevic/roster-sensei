using FluentValidation;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Validators;

public class ChangeDisplayNameDtoValidator : AbstractValidator<ChangeDisplayNameDto>
{
    public ChangeDisplayNameDtoValidator()
    {
        RuleFor(d => d.DisplayName).ValidDisplayName();
    }
}

public static class DisplayNameRules
{
    // The rules for a name someone picks: when changing it, or when signing up with a password.
    public static IRuleBuilderOptions<T, string> ValidDisplayName<T>(this IRuleBuilder<T, string> rule) => rule
        .Must(name => DisplayName.Length(DisplayName.Clean(name)) >= DisplayName.MinLength)
        .WithMessage($"The name must be at least {DisplayName.MinLength} characters long.")
        .Must(name => DisplayName.Length(DisplayName.Clean(name)) <= DisplayName.MaxLength)
        .WithMessage($"The name cannot be longer than {DisplayName.MaxLength} characters.")
        .Must(name => !DisplayName.HasStackedMarks(name))
        .WithMessage("The name has too many accent marks on one letter.")
        // Leading or trailing spaces are fine (they get trimmed); invisible or control characters aren't.
        .Must(name => DisplayName.HasStackedMarks(name)
            || DisplayName.Clean(name) == string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
        .WithMessage("The name has characters that can't be used.")
        .Must(name => !DisplayName.IsReserved(name))
        .WithMessage("That name can't be used. Try another one.");
}
