using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface IFeedbackService
{
    Task<Result<string>> SendAsync(string userId, SendFeedbackDto dto);

    // True for the user whose verified Steam account is Feedback:AdminSteamId.
    Task<bool> IsAdminAsync(string userId, CancellationToken cancellationToken = default);

    Task<List<FeedbackDto>> GetLatestAsync(CancellationToken cancellationToken = default);

    Task<Result<string>> DeleteAsync(int feedbackId);
}
