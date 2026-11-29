using RosterSensei.Application.Interfaces;

namespace RosterSensei.Application.Common;

public static class ManagerWriteResults
{
    public const string ConflictMessage = "Someone else changed the team at the same moment. Try again.";

    // The error for a manager write that didn't go through: the requester lost their rights
    // just before saving, or the save lost a race.
    public static Result<T> Failure<T>(WriteOutcome outcome, string forbiddenMessage) =>
        outcome == WriteOutcome.Rejected
            ? Result<T>.Forbidden(forbiddenMessage)
            : Result<T>.Conflict(ConflictMessage);
}
