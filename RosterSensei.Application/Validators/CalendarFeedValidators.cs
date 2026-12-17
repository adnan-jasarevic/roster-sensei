using FluentValidation;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Validators;

public class SaveCalendarFeedDtoValidator : AbstractValidator<SaveCalendarFeedDto>
{
    public SaveCalendarFeedDtoValidator()
    {
        RuleFor(f => f.Name)
            .NotEmpty().WithMessage("Give the calendar a name, such as Pracc.")
            .MaximumLength(50).WithMessage("The name cannot exceed 50 characters.");

        RuleFor(f => f.Url)
            .MaximumLength(CalendarLinks.MaxLength).WithMessage("That link is too long.");

        RuleFor(f => f.EventTypeId)
            .GreaterThan(0).WithMessage("Pick an event type.");

        RuleFor(f => f.TimeZone)
            .NotEmpty().MaximumLength(64).WithMessage("The time zone isn't valid.");
    }
}

public class ImportCalendarLinkDtoValidator : AbstractValidator<ImportCalendarLinkDto>
{
    public ImportCalendarLinkDtoValidator()
    {
        RuleFor(f => f.Url)
            .NotEmpty().WithMessage("Paste the calendar's link.")
            .MaximumLength(CalendarLinks.MaxLength).WithMessage("That link is too long.");

        RuleFor(f => f.TimeZone)
            .NotEmpty().MaximumLength(64).WithMessage("The time zone isn't valid.");
    }
}
