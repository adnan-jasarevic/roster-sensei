using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;
using FluentValidation;

namespace RosterSensei.Application.Validators;

public class SendFeedbackDtoValidator : AbstractValidator<SendFeedbackDto>
{
    public SendFeedbackDtoValidator()
    {
        RuleFor(d => d.Message)
            .Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("Write a message first.")
            .MaximumLength(FeedbackLimits.MaxMessageLength)
            .WithMessage($"Keep it under {FeedbackLimits.MaxMessageLength} characters.");

        RuleFor(d => d.Page)
            .MaximumLength(FeedbackLimits.MaxPageLength);
    }
}
