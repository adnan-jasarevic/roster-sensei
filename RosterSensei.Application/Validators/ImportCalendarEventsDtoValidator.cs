using RosterSensei.Application.DTOs;
using FluentValidation;

namespace RosterSensei.Application.Validators;

public class ImportCalendarEventsDtoValidator : AbstractValidator<ImportCalendarEventsDto>
{
    // Keeps one request small; the app sends a big calendar in batches of this size.
    public const int MaxEventsPerBatch = 500;

    public ImportCalendarEventsDtoValidator()
    {
        RuleFor(d => d.Events)
            .NotEmpty().WithMessage("There are no events to import.")
            .Must(e => e.Count <= MaxEventsPerBatch).WithMessage($"Send at most {MaxEventsPerBatch} events at a time.");

        RuleForEach(d => d.Events).SetValidator(new ImportedCalendarEventDtoValidator());
    }
}

public class ImportedCalendarEventDtoValidator : AbstractValidator<ImportedCalendarEventDto>
{
    public ImportedCalendarEventDtoValidator()
    {
        RuleFor(e => e.SourceId)
            .NotEmpty().WithMessage("Every imported event needs its id from the calendar file.")
            .MaximumLength(1000).WithMessage("An event id from the calendar file is too long.");

        // Same limits as an event added by hand (SaveTeamEventDtoValidator).
        RuleFor(e => e.Title)
            .MaximumLength(100).WithMessage("The event title cannot exceed 100 characters.");

        RuleFor(e => e.Description)
            .MaximumLength(1000).WithMessage("The description cannot exceed 1000 characters.");

        RuleFor(e => e.StartTime)
            .NotEqual(default(DateTime)).WithMessage("The start time is required.");

        RuleFor(e => e.EndTime)
            .GreaterThan(e => e.StartTime).WithMessage("The event must end after it starts.");

        RuleFor(e => e)
            .Must(e => e.EndTime - e.StartTime <= TimeSpan.FromDays(14))
            .When(e => e.EndTime > e.StartTime)
            .OverridePropertyName("EndTime")
            .WithMessage("An event cannot last longer than 14 days.");
    }
}
