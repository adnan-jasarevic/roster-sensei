using FluentValidation;
using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Validators;

public class SaveStratDtoValidator : AbstractValidator<SaveStratDto>
{
    public SaveStratDtoValidator()
    {
        RuleFor(s => s.MapName)
            .Must(map => MapPool.Find(map) != null).WithMessage("Pick a map from the map pool.");

        RuleFor(s => s.Side)
            .Must(side => side is "T" or "CT").WithMessage("The side must be T or CT.");

        RuleFor(s => s.RoundType)
            .Must(type => !string.IsNullOrWhiteSpace(type)).WithMessage("Pick a round type.")
            .MaximumLength(StratLimits.MaxRoundTypeLength).WithMessage($"The round type cannot exceed {StratLimits.MaxRoundTypeLength} characters.");

        RuleFor(s => s.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("The strat needs a name.")
            .MaximumLength(StratLimits.MaxNameLength).WithMessage($"The strat name cannot exceed {StratLimits.MaxNameLength} characters.");

        RuleFor(s => s.Positions)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Positions are missing.")
            .Must(p => p.Count <= StratLimits.Positions).WithMessage($"A strat has {StratLimits.Positions} positions.");

        RuleForEach(s => s.Positions)
            .MaximumLength(StratLimits.MaxPositionTextLength).WithMessage($"What a position does cannot exceed {StratLimits.MaxPositionTextLength} characters.");

        RuleFor(s => s.Description)
            .MaximumLength(StratLimits.MaxDescriptionLength).WithMessage($"The description cannot exceed {StratLimits.MaxDescriptionLength:N0} characters.");

        RuleFor(s => s.Link)
            .MaximumLength(StratLimits.MaxLinkLength).WithMessage($"The link cannot exceed {StratLimits.MaxLinkLength} characters.")
            .Must(BeWebLink).When(s => !string.IsNullOrWhiteSpace(s.Link), ApplyConditionTo.CurrentValidator)
            .WithMessage("The link must be a web address starting with http:// or https://.");

        RuleFor(s => s.Status)
            .Must(status => status is "NotReady" or "Ready").WithMessage("The status must be Not ready or Ready.");
    }

    public static bool BeWebLink(string? link) =>
        Uri.TryCreate(link?.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && !string.IsNullOrEmpty(uri.Host);
}

public class AddStratNoteDtoValidator : AbstractValidator<AddStratNoteDto>
{
    public AddStratNoteDtoValidator()
    {
        RuleFor(n => n.Text)
            .Must(text => !string.IsNullOrWhiteSpace(text)).WithMessage("Write something first.")
            .MaximumLength(StratLimits.MaxNoteLength).WithMessage($"A note cannot exceed {StratLimits.MaxNoteLength:N0} characters.");
    }
}

public class SaveStratPositionsDtoValidator : AbstractValidator<SaveStratPositionsDto>
{
    public SaveStratPositionsDtoValidator()
    {
        RuleFor(p => p.Sides)
            .Cascade(CascadeMode.Stop)
            .Must(sides => sides is { Count: > 0 }).WithMessage("Positions are missing.")
            .Must(sides => sides.Keys.All(side => side is "T" or "CT")).WithMessage("The side must be T or CT.")
            .Must(sides => sides.Values.All(side => side != null)).WithMessage("Positions are missing.");

        RuleForEach(p => p.Sides.Values)
            .SetValidator(new SaveStratSideDtoValidator())
            .OverridePropertyName(nameof(SaveStratPositionsDto.Sides))
            .When(p => p.Sides != null);
    }
}

public class SaveStratSideDtoValidator : AbstractValidator<SaveStratSideDto>
{
    public SaveStratSideDtoValidator()
    {
        RuleFor(p => p.Names)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Position names are missing.")
            .Must(names => names.Count == StratLimits.Positions).WithMessage($"Name all {StratLimits.Positions} positions.");

        RuleForEach(p => p.Names)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Every position needs a name.")
            .MaximumLength(StratLimits.MaxPositionNameLength).WithMessage($"A position name cannot exceed {StratLimits.MaxPositionNameLength} characters.");

        RuleFor(p => p.PlayerIds)
            .Cascade(CascadeMode.Stop)
            .Must(ids => ids!.Count == StratLimits.Positions).WithMessage($"Say who plays all {StratLimits.Positions} positions, or nobody.")
            .Must(ids => ids!.Where(id => !string.IsNullOrWhiteSpace(id)).GroupBy(id => id).All(g => g.Count() == 1)).WithMessage("A player can only have one position on each side.")
            .When(p => p.PlayerIds != null);
    }
}

public class AddStratRoundTypeDtoValidator : AbstractValidator<AddStratRoundTypeDto>
{
    public AddStratRoundTypeDtoValidator()
    {
        RuleFor(t => t.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("The round type needs a name.")
            .MaximumLength(StratLimits.MaxRoundTypeLength).WithMessage($"The round type name cannot exceed {StratLimits.MaxRoundTypeLength} characters.");
    }
}
