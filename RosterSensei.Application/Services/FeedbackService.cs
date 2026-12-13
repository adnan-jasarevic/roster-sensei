using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Services;

public class FeedbackService : IFeedbackService
{
    // The inbox shows this many; older ones are still in the table.
    public const int MaxListed = 200;

    private readonly IFeedbackRepository _feedback;
    private readonly IUserRepository _users;
    private readonly FeedbackSettings _settings;
    private readonly TimeProvider _time;

    public FeedbackService(IFeedbackRepository feedback, IUserRepository users, FeedbackSettings settings, TimeProvider time)
    {
        _feedback = feedback;
        _users = users;
        _settings = settings;
        _time = time;
    }

    public async Task<Result<string>> SendAsync(string userId, SendFeedbackDto dto)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var page = string.IsNullOrWhiteSpace(dto.Page) ? null : dto.Page.Trim();
        var feedback = new Feedback
        {
            UserId = userId,
            Message = dto.Message.Trim(),
            Page = page,
            CreatedAt = now
        };

        if (!await _feedback.AddWithinLimitAsync(feedback, now.AddDays(-1), FeedbackLimits.MaxPerDay))
            return Result<string>.Failure("You've sent a lot of feedback today. Please try again tomorrow.");

        return Result<string>.SuccessResult("Thanks for the feedback!");
    }

    public async Task<bool> IsAdminAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (_settings.AdminSteamId is null)
            return false;

        // Only a verified link counts: a pasted Steam ID proves nothing.
        var steam = (await _users.GetAccountAsync(userId, cancellationToken))?.Steam;
        return steam is { Verified: true } && steam.SteamId == _settings.AdminSteamId;
    }

    public Task<List<FeedbackDto>> GetLatestAsync(CancellationToken cancellationToken = default) =>
        _feedback.GetLatestAsync(MaxListed, cancellationToken);

    public async Task<Result<string>> DeleteAsync(int feedbackId) =>
        await _feedback.DeleteAsync(feedbackId)
            ? Result<string>.SuccessResult("Feedback deleted.")
            : Result<string>.NotFound("That feedback doesn't exist.");
}
