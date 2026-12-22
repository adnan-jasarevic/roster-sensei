using FluentValidation;
using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Validators;

public class UpdateOpponentDtoValidator : AbstractValidator<UpdateOpponentDto>
{
    public UpdateOpponentDtoValidator()
    {
        RuleFor(o => o.Name)
            .NotEmpty().WithMessage("The opponent name is required.")
            .MaximumLength(OpponentLimits.MaxNameLength).WithMessage($"The opponent name cannot exceed {OpponentLimits.MaxNameLength} characters.")
            .Must(name => !OpponentName.IsPlaceholder(OpponentName.KeyOf(name)))
            .When(o => !string.IsNullOrWhiteSpace(o.Name), ApplyConditionTo.CurrentValidator)
            .WithMessage("Names like \"TBD\" are for matches whose opponent isn't known yet. Pick another one.");

        RuleFor(o => o.Notes)
            .MaximumLength(OpponentLimits.MaxNotesLength).WithMessage($"Scouting notes cannot exceed {OpponentLimits.MaxNotesLength} characters.");
    }
}
