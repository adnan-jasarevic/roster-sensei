using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Interfaces;

public interface IFeedbackRepository
{
    // Saves the message unless the user already sent maxPerDay since `since`. False when they had. The count
    // and the insert run in one transaction with the user's row locked, so parallel sends can't both slip under it.
    Task<bool> AddWithinLimitAsync(Feedback feedback, DateTime since, int maxPerDay);

    // Newest first.
    Task<List<FeedbackDto>> GetLatestAsync(int max, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(int feedbackId);
}
