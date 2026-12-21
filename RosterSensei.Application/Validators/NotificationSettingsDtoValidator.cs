using FluentValidation;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Validators;

public class NotificationSettingsDtoValidator : AbstractValidator<NotificationSettingsDto>
{
    public NotificationSettingsDtoValidator()
    {
        RuleFor(s => s.AvailabilityReminders).NotNull().WithMessage("Say whether you want availability reminders.");
        RuleFor(s => s.NewSchedule).NotNull().WithMessage("Say whether you want to hear about new events and matches.");
        RuleFor(s => s.ScheduleChanges).NotNull().WithMessage("Say whether you want to hear about moved or cancelled events and matches.");
        RuleFor(s => s.Results).NotNull().WithMessage("Say whether you want to hear about results.");
        RuleFor(s => s.Lineups).NotNull().WithMessage("Say whether you want to hear when you're put in a lineup.");
    }
}
