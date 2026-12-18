namespace RosterSensei.Application.Interfaces;

public interface IAdminStatsRepository
{
    // Accounts that weren't deleted, and how many of them have no sign-up date.
    Task<(int Total, int WithoutDate)> CountAccountsAsync(CancellationToken cancellationToken = default);

    // When each account since then was made, deleted ones included.
    Task<List<DateTime>> GetSignUpsAsync(DateTime since, CancellationToken cancellationToken = default);

    Task<int> CountTeamsAsync(CancellationToken cancellationToken = default);

    // Teams where, since then, someone added an event, a match or a demo, or a member changed their
    // availability. What a linked calendar adds on its own doesn't count: it keeps going after everyone left.
    Task<int> CountActiveTeamsAsync(DateTime since, CancellationToken cancellationToken = default);

    // All imported demos, or only those imported since then.
    Task<int> CountDemosAsync(DateTime? since = null, CancellationToken cancellationToken = default);
}
