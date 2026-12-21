using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Data.Common;

namespace RosterSensei.Infrastructure.Repositories;

public class TeamRepository : ITeamRepository
{
    private readonly AppDbContext _context;

    public TeamRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Team?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await _context.Teams
            .Include(t => t.Members)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
    }

    public async Task<List<Team>> GetTeamsByUserIdAsync(string userId, CancellationToken cancellationToken = default)
    {
        return await _context.Teams
            .Include(t => t.Members)
            .Where(t => t.Members.Any(m => m.UserId == userId))
            .ToListAsync(cancellationToken);
    }

    public Task<WriteOutcome> AddOwnedTeamAsync(Team team, int maxOwnedTeams) =>
        _context.RunWithRetriesAsync(() => AddOwnedTeamOnceAsync(team, maxOwnedTeams));

    private async Task<WriteOutcome> AddOwnedTeamOnceAsync(Team team, int maxOwnedTeams)
    {
        // Serializable: when two creates for the same user overlap, the database fails one of them
        // (a serialization failure) instead of letting both pass the check.
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            if (await _context.Teams.CountAsync(t => t.OwnerId == team.OwnerId) >= maxOwnedTeams)
                return WriteOutcome.Rejected;

            // Read inside the same transaction, so a team can't be created for an account that is being
            // deleted at the same moment (one of the two fails instead).
            if (!await _context.Users.AnyAsync(u => u.Id == team.OwnerId && u.DeletedAt == null))
                return WriteOutcome.Conflict;

            _context.Teams.Add(team);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return WriteOutcome.Done;
        }
        catch (Exception ex) when ((ex is DbUpdateException or DbException) && !ex.IsConnectionFailure())
        {
            _context.ChangeTracker.Clear();
            return WriteOutcome.Conflict;
        }
    }

    public async Task<bool> IsUserInTeamAsync(int teamId, string userId, CancellationToken cancellationToken = default)
    {
        return await _context.TeamMembers
            .AnyAsync(tm => tm.TeamId == teamId && tm.UserId == userId, cancellationToken);
    }

    public async Task<int> GetTeamMemberCountAsync(int teamId, CancellationToken cancellationToken = default)
    {
        return await _context.TeamMembers
            .CountAsync(tm => tm.TeamId == teamId, cancellationToken);
    }

    public async Task<List<Match>> GetTeamMatchesAsync(int teamId, CancellationToken cancellationToken = default)
    {
        return await _context.Matches
            .Where(m => m.TeamId == teamId)
            .OrderBy(m => m.ScheduledDate)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasEventsAsync(int teamId, CancellationToken cancellationToken = default)
    {
        return await _context.TeamEvents.AnyAsync(e => e.TeamId == teamId, cancellationToken);
    }

    public async Task<List<(TeamMember Member, string Username, string? SteamId, bool SteamVerified, string? SteamPersonaName, string? SteamAvatarUrl)>> GetTeamMembersWithUserDetailsAsync(int teamId, CancellationToken cancellationToken = default)
    {
        var query = from tm in _context.TeamMembers
                    join user in _context.Users on tm.UserId equals user.Id
                    where tm.TeamId == teamId
                    select new
                    {
                        Member = tm,
                        Username = user.UserName,
                        user.SteamId,
                        user.SteamVerified,
                        user.SteamPersonaName,
                        user.SteamAvatarUrl
                    };

        var result = await query.ToListAsync(cancellationToken);

        return result
            .Select(x => (x.Member, x.Username ?? string.Empty, (string?)x.SteamId, x.SteamVerified, (string?)x.SteamPersonaName, (string?)x.SteamAvatarUrl))
            .ToList();
    }

    public async Task<TeamMember?> GetTeamMemberAsync(int teamId, string userId, CancellationToken cancellationToken = default)
    {
        return await _context.TeamMembers
            .Include(tm => tm.Team)
            .FirstOrDefaultAsync(tm => tm.TeamId == teamId && tm.UserId == userId, cancellationToken);
    }

    public Task<ManagerWrite<T>> WriteAsManagerAsync<T>(int teamId, string userId, Func<Task<T>> write, IsolationLevel? isolationLevel = null) =>
        _context.RunWithRetriesAsync(() => WriteAsManagerOnceAsync(teamId, userId, write, isolationLevel));

    private async Task<ManagerWrite<T>> WriteAsManagerOnceAsync<T>(int teamId, string userId, Func<Task<T>> write, IsolationLevel? isolationLevel)
    {
        await using var transaction = isolationLevel is { } level
            ? await _context.Database.BeginTransactionAsync(level)
            : await _context.Database.BeginTransactionAsync();
        try
        {
            // Writing the requester's own member row (to its own value) takes its row lock until commit,
            // and only matches while they are still a manager. A role change or removal of that member
            // then waits for this write, or wins first and this write doesn't run.
            // Same rule as TeamMember.CanManageTeam, written out so the database can run it.
            var locked = await _context.TeamMembers
                .Where(tm => tm.TeamId == teamId
                    && tm.UserId == userId
                    && (tm.Role == TeamRole.Captain
                        || tm.Role == TeamRole.Officer
                        || tm.Role == TeamRole.Coach
                        || tm.Team.OwnerId == userId))
                .ExecuteUpdateAsync(s => s.SetProperty(tm => tm.Role, tm => tm.Role));
            if (locked == 0)
                return new ManagerWrite<T>(WriteOutcome.Rejected, default);
        }
        catch (DbException ex) when (!ex.IsConnectionFailure())
        {
            // Lost a race for the member row (deadlock or serialization failure).
            return new ManagerWrite<T>(WriteOutcome.Conflict, default);
        }

        var value = await write();

        try
        {
            await transaction.CommitAsync();
            return new ManagerWrite<T>(WriteOutcome.Done, value);
        }
        catch (Exception ex) when ((ex is DbException or InvalidOperationException) && !ex.IsConnectionFailure())
        {
            // The database refused the commit (a deadlock or serialization failure inside the write), so nothing was saved.
            _context.ChangeTracker.Clear();
            return new ManagerWrite<T>(WriteOutcome.Conflict, default);
        }
    }

    public async Task<WriteOutcome> ChangeMemberRoleAsync(int teamId, string ownerId, string memberId, TeamRole newRole)
    {
        try
        {
            // One conditional update that writes only the Role column, and only while the requester
            // still owns the team, so an Owner who just handed the team on can't change roles any more.
            var updated = await _context.TeamMembers
                .Where(tm => tm.TeamId == teamId && tm.UserId == memberId && tm.Team.OwnerId == ownerId)
                .ExecuteUpdateAsync(s => s.SetProperty(tm => tm.Role, newRole));

            return updated == 1 ? WriteOutcome.Done : WriteOutcome.Conflict;
        }
        catch (DbException ex) when (!ex.IsConnectionFailure())
        {
            // The one-Captain-per-team index rejected a second Captain made at the same time.
            return WriteOutcome.Rejected;
        }
    }

    public Task<WriteOutcome> TransferOwnershipAsync(int teamId, string currentOwnerId, string newOwnerId, int maxOwnedTeams) =>
        _context.RunWithRetriesAsync(() => TransferOwnershipOnceAsync(teamId, currentOwnerId, newOwnerId, maxOwnedTeams));

    private async Task<WriteOutcome> TransferOwnershipOnceAsync(int teamId, string currentOwnerId, string newOwnerId, int maxOwnedTeams)
    {
        // Serializable for the same reason as AddOwnedTeamAsync: two teams handed to the same member at once
        // can't both pass the limit.
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            if (await _context.Teams.CountAsync(t => t.OwnerId == newOwnerId) >= maxOwnedTeams)
                return WriteOutcome.Rejected;

            // Only applies while the requester still owns the team and the new Owner still has a role that can own it.
            var updated = await _context.Teams
                .Where(t => t.Id == teamId
                    && t.OwnerId == currentOwnerId
                    && t.Members.Any(m => m.UserId == newOwnerId && (m.Role == TeamRole.Officer || m.Role == TeamRole.Coach)))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.OwnerId, newOwnerId));

            if (updated != 1)
                return WriteOutcome.Conflict;

            await transaction.CommitAsync();
            return WriteOutcome.Done;
        }
        catch (DbException ex) when (!ex.IsConnectionFailure())
        {
            // Lost a race with a concurrent transfer or create for the same user (serialization failure).
            return WriteOutcome.Conflict;
        }
    }

    public async Task<bool> RemoveMemberAsync(int teamId, string memberId, string requesterId)
    {
        // Conditional delete: the member must not own the team (a team always keeps its Owner), and the
        // requester must own it at this moment, unless members are removing themselves.
        var deleted = await _context.TeamMembers
            .Where(tm => tm.TeamId == teamId
                && tm.UserId == memberId
                && tm.Team.OwnerId != memberId
                && (memberId == requesterId || tm.Team.OwnerId == requesterId))
            .ExecuteDeleteAsync();

        return deleted == 1;
    }

    public Task<bool> DeleteTeamAsync(int teamId, string ownerId) =>
        _context.RunWithRetriesAsync(() => DeleteTeamOnceAsync(teamId, ownerId));

    private async Task<bool> DeleteTeamOnceAsync(int teamId, string ownerId)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        // Only goes ahead while ownerId still owns the team.
        if (!await _context.Teams.AnyAsync(t => t.Id == teamId && t.OwnerId == ownerId))
        {
            await transaction.RollbackAsync();
            return false;
        }

        // Matches only set TeamId to null when their team goes, so delete them explicitly.
        // Their maps, participations and stats cascade with them.
        await _context.Matches.Where(m => m.TeamId == teamId).ExecuteDeleteAsync();

        // Events go before the team so they're gone before their event types cascade away.
        await _context.TeamEvents.Where(e => e.TeamId == teamId).ExecuteDeleteAsync();
        // Linked calendars too, before their event types.
        await _context.TeamCalendarFeeds.Where(f => f.TeamId == teamId).ExecuteDeleteAsync();

        // Event types, off days, members and invites cascade from the team.
        var deleted = await _context.Teams
            .Where(t => t.Id == teamId && t.OwnerId == ownerId)
            .ExecuteDeleteAsync();

        if (deleted != 1)
        {
            await transaction.RollbackAsync();
            return false;
        }

        await transaction.CommitAsync();
        return true;
    }

    public async Task<int> CountActiveInvitesAsync(int teamId, DateTime cutoff)
    {
        return await _context.TeamInvites
            .CountAsync(i => i.TeamId == teamId && i.Status == InviteStatus.Pending && i.CreatedAt > cutoff);
    }

    public async Task ExpireStaleInvitesAsync(int teamId, DateTime cutoff)
    {
        await _context.TeamInvites
            .Where(i => i.TeamId == teamId && i.Status == InviteStatus.Pending && i.CreatedAt <= cutoff)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(i => i.Status, InviteStatus.Expired)
                .SetProperty(i => i.RespondedAt, DateTime.UtcNow));
    }

    public async Task CreateInviteAsync(TeamInvite invite)
    {
        _context.TeamInvites.Add(invite);
        await _context.SaveChangesAsync();
    }

    public async Task<List<TeamInvite>> GetTeamPendingInvitesAsync(int teamId, DateTime cutoff, CancellationToken cancellationToken = default)
    {
        return await _context.TeamInvites
            .AsNoTracking()
            .Where(i => i.TeamId == teamId && i.Status == InviteStatus.Pending && i.CreatedAt > cutoff)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<TeamInvite?> GetInviteByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        return await _context.TeamInvites
            .AsNoTracking()
            .Include(i => i.Team)
            .FirstOrDefaultAsync(i => i.TokenHash == tokenHash, cancellationToken);
    }

    // Moves a Pending invite to newStatus and, if given, adds the new member (and records who used the link),
    // all in one transaction.
    // The status change only applies while the invite is still Pending, so when two requests race,
    // exactly one wins and the other gets false.
    public Task<bool> CompletePendingInviteAsync(int inviteId, InviteStatus newStatus, TeamMember? newMember = null, DateTime? sentAfter = null) =>
        _context.RunWithRetriesAsync(() => CompletePendingInviteOnceAsync(inviteId, newStatus, newMember, sentAfter));

    private async Task<bool> CompletePendingInviteOnceAsync(int inviteId, InviteStatus newStatus, TeamMember? newMember, DateTime? sentAfter)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        var pending = _context.TeamInvites.Where(i => i.Id == inviteId && i.Status == InviteStatus.Pending);
        if (sentAfter is { } cutoff)
            pending = pending.Where(i => i.CreatedAt > cutoff);

        var acceptedBy = newMember?.UserId;
        var updated = await pending
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(i => i.Status, newStatus)
                .SetProperty(i => i.AcceptedByUserId, acceptedBy)
                .SetProperty(i => i.RespondedAt, DateTime.UtcNow));

        if (updated == 0)
        {
            await transaction.RollbackAsync();
            return false;
        }

        if (newMember != null)
        {
            // Lock the joining user's row (a no-op update) so a "Delete my account" running at the same time
            // can't miss the new membership: whichever comes second waits, then either sees the account
            // deleted (0 rows here) or fails on the concurrent update itself.
            var active = await _context.Users
                .Where(u => u.Id == newMember.UserId && u.DeletedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.ConcurrencyStamp, u => u.ConcurrencyStamp));
            if (active == 0)
            {
                await transaction.RollbackAsync();
                return false;
            }

            _context.TeamMembers.Add(newMember);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (!ex.IsConnectionFailure())
            {
                // The (UserId, TeamId) key already exists, so the user joined some other way.
                _context.Entry(newMember).State = EntityState.Detached;
                await transaction.RollbackAsync();
                return false;
            }
        }

        await transaction.CommitAsync();
        return true;
    }

    // One conditional update, so a cancel racing an accept or another cancel can't both win.
    public async Task<bool> CancelPendingInviteAsync(int teamId, int inviteId)
    {
        var updated = await _context.TeamInvites
            .Where(i => i.Id == inviteId && i.TeamId == teamId && i.Status == InviteStatus.Pending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(i => i.Status, InviteStatus.Canceled)
                .SetProperty(i => i.RespondedAt, DateTime.UtcNow));
        return updated > 0;
    }
}
