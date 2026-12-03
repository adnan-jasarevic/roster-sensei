using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using System.Data;

namespace RosterSensei.Application.Interfaces;

public interface ITeamRepository
{
    Task<Team?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<List<Team>> GetTeamsByUserIdAsync(string userId, CancellationToken cancellationToken = default);

    // Saves a new team owned by team.OwnerId unless they already own maxOwnedTeams.
    // The count and the insert run in one serializable transaction, so two requests at once can't both get past the limit.
    // Rejected: the limit is reached. Conflict: a concurrent request for the same user won.
    Task<WriteOutcome> AddOwnedTeamAsync(Team team, int maxOwnedTeams);

    Task<bool> IsUserInTeamAsync(int teamId, string userId, CancellationToken cancellationToken = default);
    Task<int> GetTeamMemberCountAsync(int teamId, CancellationToken cancellationToken = default);
    Task<List<Match>> GetTeamMatchesAsync(int teamId, CancellationToken cancellationToken = default);
    Task<List<(TeamMember Member, string Email, string Username, string? SteamId, bool SteamVerified, string? SteamPersonaName, string? SteamAvatarUrl)>> GetTeamMembersWithUserDetailsAsync(int teamId, CancellationToken cancellationToken = default);
    Task<TeamMember?> GetTeamMemberAsync(int teamId, string userId, CancellationToken cancellationToken = default);

    // Runs a write for a manager (the Owner, or a Captain, Officer or Coach) in one transaction that first
    // checks and locks userId's membership, so a demotion or removal can't land between the check and the write.
    // Rejected: userId isn't a manager of the team (any more), and write didn't run.
    // Conflict: the transaction lost a race (for example a deadlock or serialization failure) and nothing was saved.
    Task<ManagerWrite<T>> WriteAsManagerAsync<T>(int teamId, string userId, Func<Task<T>> write, IsolationLevel? isolationLevel = null);

    // Sets a member's role, only while ownerId still owns the team.
    // Rejected: the team already has a Captain. Conflict: ownership changed or the member left meanwhile.
    Task<WriteOutcome> ChangeMemberRoleAsync(int teamId, string ownerId, string memberId, TeamRole newRole);

    // Makes an Officer or a Coach the Owner, unless they already own maxOwnedTeams.
    // Rejected: the limit is reached. Conflict: either member changed meanwhile.
    Task<WriteOutcome> TransferOwnershipAsync(int teamId, string currentOwnerId, string newOwnerId, int maxOwnedTeams);

    // Removes a member who doesn't own the team, when requesterId is the team's Owner or the member themselves.
    // Checked in the delete itself, so a concurrent ownership change can't slip through. Returns false if nothing was removed.
    Task<bool> RemoveMemberAsync(int teamId, string memberId, string requesterId);

    // Deletes the team with its matches, events, members and invites in one transaction.
    // Returns false if ownerId no longer owns the team.
    Task<bool> DeleteTeamAsync(int teamId, string ownerId);

    // Marks the user's pending invites to this team that were sent at or before the cutoff as Expired.
    Task ExpireStaleInvitesAsync(int teamId, string targetUserId, DateTime cutoff);

    Task<TeamInvite?> GetPendingInviteAsync(int teamId, string targetUserId);

    // Returns false when the user already has a pending invite to this team.
    Task<bool> CreateInviteAsync(TeamInvite invite);

    // Pending invites sent after the cutoff.
    Task<List<TeamInvite>> GetUserPendingInvitesAsync(string userId, DateTime cutoff);
    Task<List<TeamInvite>> GetTeamPendingInvitesAsync(int teamId, DateTime cutoff, CancellationToken cancellationToken = default);

    Task<TeamInvite?> GetInviteByIdAsync(int inviteId);

    // With sentAfter, the invite must also have been sent after that moment, so it can't expire between check and write.
    Task<bool> CompletePendingInviteAsync(int inviteId, InviteStatus newStatus, TeamMember? newMember = null, DateTime? sentAfter = null);

    // Cancels a pending invite of this team. Returns false if there is no such pending invite.
    Task<bool> CancelPendingInviteAsync(int teamId, int inviteId);
}
