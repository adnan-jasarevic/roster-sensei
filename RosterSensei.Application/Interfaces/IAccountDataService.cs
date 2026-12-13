using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

// "Download my data" and "Delete my account".
public interface IAccountDataService
{
    Task<Result<AccountDataExportDto>> ExportAsync(string userId, CancellationToken cancellationToken = default);

    // Fails while the user owns a team: ownership goes to someone else or the team is deleted first.
    // Match stats stay with the team and show as "Deleted player".
    Task<Result<string>> DeleteAccountAsync(string userId);
}

// Whether a signed-in user's account still exists. Access tokens stay valid for a few minutes after they're
// issued, so requests check this to stop a deleted account straight away.
public interface IActiveUsers
{
    Task<bool> IsActiveAsync(string userId, CancellationToken cancellationToken = default);
    void Forget(string userId);
}
