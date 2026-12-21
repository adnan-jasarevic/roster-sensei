using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;


namespace RosterSensei.Application.Services;

public class TeamService : ITeamService
{
    private const int MaxOwnedTeams = 3;

    private readonly ITeamRepository _teamRepository;
    private readonly IIdentityService _identityService;
    private readonly TimeProvider _time;

    public TeamService(ITeamRepository teamRepository, IIdentityService identityService, TimeProvider time)
    {
        _teamRepository = teamRepository;
        _identityService = identityService;
        _time = time;
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;
    private DateTime InviteCutoff => TeamInvite.ExpiryCutoff(UtcNow);

    private const string CannotManageInvites = "Only the team Owner, Captain, Officers or Coaches can manage invites.";

    public async Task<Result<TeamDto>> CreateTeamAsync(string userId, CreateTeamDto dto)
    {
        var newTeam = new Team
        {
            Name = dto.Name,
            CreatedAt = DateTime.UtcNow,
            OwnerId = userId,
            EventTypes = EventTypeCatalog.CreateDefaults()
        };

        // The creator owns the team and is its Captain.
        newTeam.Members.Add(new TeamMember
        {
            UserId = userId,
            Role = TeamRole.Captain,
            JoinedAt = DateTime.UtcNow
        });

        var outcome = await _teamRepository.AddOwnedTeamAsync(newTeam, MaxOwnedTeams);
        if (outcome == WriteOutcome.Rejected)
            return Result<TeamDto>.Failure($"You cannot own more than {MaxOwnedTeams} teams.");
        if (outcome == WriteOutcome.Conflict)
            return Result<TeamDto>.Failure("Another team was created for you at the same time. Refresh and try again.");

        var teamDto = new TeamDto
        {
            Id = newTeam.Id,
            Name = newTeam.Name,
            CreatedAt = newTeam.CreatedAt,
            CurrentUserRole = TeamRole.Captain.ToString(),
            IsOwner = true
        };

        return Result<TeamDto>.SuccessResult(teamDto);
    }

    public async Task<List<TeamDto>> GetUserTeamsAsync(string userId, CancellationToken cancellationToken = default)
    {
        var teams = await _teamRepository.GetTeamsByUserIdAsync(userId, cancellationToken);

        return teams.Select(t => new TeamDto
        {
            Id = t.Id,
            Name = t.Name,
            CreatedAt = t.CreatedAt,
            CurrentUserRole = t.Members.First(m => m.UserId == userId).Role.ToString(),
            IsOwner = t.OwnerId == userId
        }).ToList();
    }

    private const string InviteForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can invite new players.";

    // Enough for a whole roster at once; stops a loop from filling the table.
    public const int MaxActiveInvites = 20;

    public async Task<Result<CreatedInviteDto>> CreateInviteAsync(int teamId, string userId)
    {
        var sender = await _teamRepository.GetTeamMemberAsync(teamId, userId);
        if (sender == null || !sender.CanManageTeam)
            return Result<CreatedInviteDto>.Forbidden(InviteForbiddenMessage);

        var cutoff = InviteCutoff;
        await _teamRepository.ExpireStaleInvitesAsync(teamId, cutoff);
        if (await _teamRepository.CountActiveInvitesAsync(teamId, cutoff) >= MaxActiveInvites)
            return Result<CreatedInviteDto>.Failure($"This team already has {MaxActiveInvites} unused invite links. Cancel some before making more.");

        var token = InviteToken.New();
        var invite = new TeamInvite
        {
            TeamId = teamId,
            TokenHash = InviteToken.Hash(token),
            SenderUserId = userId,
            Status = InviteStatus.Pending,
            CreatedAt = UtcNow
        };

        // Written while holding the sender's member row, so a sender who loses their role at the same moment
        // can't still make a link.
        var write = await _teamRepository.WriteAsManagerAsync(teamId, userId, async () =>
        {
            await _teamRepository.CreateInviteAsync(invite);
            return true;
        });
        if (!write.Done)
            return ManagerWriteResults.Failure<CreatedInviteDto>(write.Outcome, InviteForbiddenMessage);

        return Result<CreatedInviteDto>.SuccessResult(new CreatedInviteDto
        {
            InviteId = invite.Id,
            Token = token,
            CreatedAt = invite.CreatedAt,
            ExpiresAt = invite.ExpiresAt
        });
    }

    public async Task<Result<string>> RemoveMemberAsync(int teamId, string ownerId, string memberIdToRemove)
    {
        var team = await _teamRepository.GetByIdAsync(teamId);
        if (team == null) return Result<string>.NotFound("The team doesn't exist.");

        var requesterMembership = team.Members.FirstOrDefault(m => m.UserId == ownerId);
        if (requesterMembership == null) return Result<string>.Forbidden("You are not in this team.");

        // Members can remove themselves; only the Owner can remove someone else.
        if (team.OwnerId != ownerId && ownerId != memberIdToRemove)
            return Result<string>.Forbidden("Only the Team Owner can remove other players.");

        var memberToRemove = team.Members.FirstOrDefault(m => m.UserId == memberIdToRemove);
        if (memberToRemove == null) return Result<string>.NotFound("The User is not in the team.");

        if (team.OwnerId == memberIdToRemove)
            return Result<string>.Failure("The Owner cannot be removed. Transfer ownership to an Officer or a Coach or delete the team first.");

        // The checks above give clear messages; the delete repeats them so a concurrent ownership change can't slip through.
        if (!await _teamRepository.RemoveMemberAsync(teamId, memberIdToRemove, ownerId))
            return Result<string>.Failure("The team changed while removing this player. Refresh and try again.");

        return Result<string>.SuccessResult("The User has been successfully removed from the team.");
    }

    public async Task<Result<string>> LeaveTeamAsync(int teamId, string userId)
    {
        var member = await _teamRepository.GetTeamMemberAsync(teamId, userId);
        if (member == null)
            return Result<string>.NotFound("You are not a member of this team.");

        // A team always has an Owner, so the Owner hands the team on (or deletes it) before leaving.
        if (member.IsOwner)
            return Result<string>.Failure("You own this team. Transfer ownership to an Officer or a Coach or delete the team before leaving.");

        if (!await _teamRepository.RemoveMemberAsync(teamId, userId, userId))
            return Result<string>.Failure("You became the Owner of this team in the meantime. Refresh and try again.");

        return Result<string>.SuccessResult($"You left {member.Team.Name}.");
    }

    public async Task<Result<string>> DeleteTeamAsync(int teamId, string userId)
    {
        var team = await _teamRepository.GetByIdAsync(teamId);
        if (team == null)
            return Result<string>.NotFound("The team doesn't exist.");

        if (!team.Members.Any(m => m.UserId == userId))
            return Result<string>.Forbidden("You are not a member of this team.");

        if (team.OwnerId != userId)
            return Result<string>.Forbidden("Only the team Owner can delete the team.");

        if (!await _teamRepository.DeleteTeamAsync(teamId, userId))
            return Result<string>.Failure("Ownership changed while deleting the team. Refresh and try again.");

        return Result<string>.SuccessResult($"{team.Name} has been deleted.");
    }


    public async Task<Result<TeamDashboardDto>> GetTeamDashboardAsync(int teamId, string userId, CancellationToken cancellationToken = default)
    {
        var isMember = await _teamRepository.IsUserInTeamAsync(teamId, userId, cancellationToken);
        if (!isMember)
            return Result<TeamDashboardDto>.Forbidden("You do not have access to this team's dashboard.");

        var totalMembers = await _teamRepository.GetTeamMemberCountAsync(teamId, cancellationToken);

        var allMatches = await _teamRepository.GetTeamMatchesAsync(teamId, cancellationToken);

        var dashboard = new TeamDashboardDto
        {
            TotalMembers = totalMembers,
            TotalMatches = allMatches.Count(m => m.Status == MatchStatus.Finished),
            HasMatchesOrEvents = allMatches.Count > 0 || await _teamRepository.HasEventsAsync(teamId, cancellationToken)
        };

        var finishedMatches = allMatches.Where(m => m.Status == MatchStatus.Finished).ToList();
        var wins = finishedMatches.Count(m => m.Outcome == MatchOutcome.Win);

        if (finishedMatches.Any())
        {
            dashboard.WinRatePercentage = (int)Math.Round((double)wins / finishedMatches.Count * 100);
        }
        else
        {
            dashboard.WinRatePercentage = 0;
        }

        var upcoming = allMatches
            .Where(m => m.Status == MatchStatus.Scheduled && m.ScheduledDate > DateTime.UtcNow)
            .OrderBy(m => m.ScheduledDate)
            .ToList();

        // The tile counts every upcoming match; the list only shows the next five.
        dashboard.UpcomingMatchesCount = upcoming.Count;
        dashboard.UpcomingMatches = upcoming.Take(5).Select(m => new MatchResponseDto
        {
            Id = m.Id,
            OpponentName = m.OpponentName,
            ScheduledDate = m.ScheduledDate,
            Status = m.Status.ToString()
        }).ToList();

        // Most recently played first, like the statistics page, falling back to the scheduled date.
        var recent = finishedMatches
            .OrderByDescending(m => m.PlayedDate ?? m.ScheduledDate)
            .Take(5)
            .ToList();

        dashboard.RecentMatches = recent.Select(m => new MatchResponseDto
        {
            Id = m.Id,
            OpponentName = m.OpponentName,
            ScheduledDate = m.ScheduledDate,
            PlayedDate = m.PlayedDate,
            Status = m.Status.ToString(),
            FinalScore = m.FinalScore,
            MatchOutcome = m.Outcome?.ToString()
        }).ToList();

        return Result<TeamDashboardDto>.SuccessResult(dashboard);
    }

    public async Task<Result<List<TeamMemberDto>>> GetTeamMembersAsync(int teamId, string userId, CancellationToken cancellationToken = default)
    {
        var requester = await _teamRepository.GetTeamMemberAsync(teamId, userId, cancellationToken);
        if (requester == null)
            return Result<List<TeamMemberDto>>.Forbidden("You are not a member of this team.");

        var ownerId = requester.Team.OwnerId;
        var membersData = await _teamRepository.GetTeamMembersWithUserDetailsAsync(teamId, cancellationToken);

        var dtoList = membersData.Select(data => new TeamMemberDto
        {
            Id = data.Member.UserId,
            Username = data.Username ?? "Unknown",
            Role = data.Member.Role.ToString(),
            IsOwner = data.Member.UserId == ownerId,
            JoinedAt = data.Member.JoinedAt,
            SteamId = data.SteamId,
            SteamProfileUrl = data.SteamId == null ? null : SteamId.ProfileUrl(data.SteamId),
            SteamVerified = data.SteamId != null && data.SteamVerified,
            // Stored Steam name and avatar, kept fresh by the weekly background refresh: a roster never waits on Steam.
            SteamPersonaName = data.SteamId == null ? null : data.SteamPersonaName,
            SteamAvatarUrl = data.SteamId == null ? null : data.SteamAvatarUrl
        }).ToList();

        return Result<List<TeamMemberDto>>.SuccessResult(dtoList);
    }

    public async Task<Result<string>> ChangeMemberRoleAsync(int teamId, string currentUserId, string targetMemberId, string newRoleStr)
    {
        var requester = await _teamRepository.GetTeamMemberAsync(teamId, currentUserId);
        if (requester == null || !requester.IsOwner)
            return Result<string>.Forbidden("Only the team owner can change roles.");

        // The Owner can change their own role too, for example to hand the Captain role to someone else.
        var targetMember = await _teamRepository.GetTeamMemberAsync(teamId, targetMemberId);
        if (targetMember == null)
            return Result<string>.NotFound("Member not found in the team.");

        if (string.Equals(newRoleStr, "Owner", StringComparison.OrdinalIgnoreCase))
            return Result<string>.Failure("Owner is not a role. Use transfer ownership instead.");

        if (!Enum.TryParse<TeamRole>(newRoleStr, ignoreCase: true, out var newRole) || !Enum.IsDefined(newRole))
            return Result<string>.Failure("Invalid role provided.");

        if (newRole == TeamRole.Captain && targetMember.Role != TeamRole.Captain)
        {
            var members = await _teamRepository.GetTeamMembersWithUserDetailsAsync(teamId);
            var captain = members.FirstOrDefault(m => m.Member.Role == TeamRole.Captain);
            if (captain.Member != null)
                return Result<string>.Failure($"This team already has a Captain ({captain.Username}). Change their role first.");
        }

        var outcome = await _teamRepository.ChangeMemberRoleAsync(teamId, currentUserId, targetMemberId, newRole);
        if (outcome == WriteOutcome.Rejected)
            return Result<string>.Failure("This team already has a Captain. Change their role first.");
        if (outcome == WriteOutcome.Conflict)
            return Result<string>.Failure("The team changed while updating this role. Refresh and try again.");

        return Result<string>.SuccessResult("Role updated successfully.");
    }

    public async Task<Result<string>> TransferOwnershipAsync(int teamId, string currentOwnerId, string newOwnerId)
    {
        var currentOwner = await _teamRepository.GetTeamMemberAsync(teamId, currentOwnerId);
        if (currentOwner == null || !currentOwner.IsOwner)
            return Result<string>.Forbidden("Only the team owner can transfer ownership.");

        if (currentOwnerId == newOwnerId)
            return Result<string>.Failure("You already own this team.");

        var newOwner = await _teamRepository.GetTeamMemberAsync(teamId, newOwnerId);
        if (newOwner == null)
            return Result<string>.NotFound("Member not found in the team.");

        if (!newOwner.Role.CanReceiveOwnership())
            return Result<string>.Failure("Ownership can only be transferred to an Officer or a Coach. Make them an Officer or a Coach first.");

        // Only ownership moves: both keep their roles.
        var outcome = await _teamRepository.TransferOwnershipAsync(teamId, currentOwnerId, newOwnerId, MaxOwnedTeams);
        if (outcome == WriteOutcome.Rejected)
            return Result<string>.Failure($"This member already owns {MaxOwnedTeams} teams and cannot take ownership of another.");
        if (outcome == WriteOutcome.Conflict)
            return Result<string>.Failure("The roles changed while transferring ownership. Refresh and try again.");

        return Result<string>.SuccessResult("Ownership transferred successfully.");
    }

    private const string InviteNotValid = "This invite link isn't valid anymore. Ask the team for a new one.";

    public async Task<Result<InvitePreviewDto>> GetInviteAsync(string token, string userId, CancellationToken cancellationToken = default)
    {
        var invite = await FindUsableInviteAsync(token, cancellationToken);
        if (invite == null)
            return Result<InvitePreviewDto>.NotFound(InviteNotValid);

        var sender = await _identityService.GetUsernamesByIdsAsync([invite.SenderUserId]);
        return Result<InvitePreviewDto>.SuccessResult(new InvitePreviewDto
        {
            TeamId = invite.TeamId,
            TeamName = invite.Team.Name,
            SenderUsername = sender.GetValueOrDefault(invite.SenderUserId) ?? "A team manager",
            ExpiresAt = invite.ExpiresAt,
            AlreadyMember = await _teamRepository.IsUserInTeamAsync(invite.TeamId, userId)
        });
    }

    public async Task<Result<JoinedTeamDto>> AcceptInviteAsync(string token, string userId)
    {
        var invite = await FindUsableInviteAsync(token);
        if (invite == null)
            return Result<JoinedTeamDto>.NotFound(InviteNotValid);

        // Someone already on the team doesn't use the link up, so it still works for the player it was meant for.
        if (await _teamRepository.IsUserInTeamAsync(invite.TeamId, userId))
            return Result<JoinedTeamDto>.Failure("You're already on this team.");

        var newMember = new TeamMember
        {
            TeamId = invite.TeamId,
            UserId = userId,
            Role = TeamRole.Player,
            JoinedAt = UtcNow
        };

        // One conditional update decides who gets the link when two people open it at once, and the cutoff
        // check in it means the link can't expire between the check above and this write.
        if (!await _teamRepository.CompletePendingInviteAsync(invite.Id, InviteStatus.Accepted, newMember, sentAfter: InviteCutoff))
        {
            return await _teamRepository.IsUserInTeamAsync(invite.TeamId, userId)
                ? Result<JoinedTeamDto>.Failure("You're already on this team.")
                : Result<JoinedTeamDto>.NotFound(InviteNotValid);
        }

        return Result<JoinedTeamDto>.SuccessResult(new JoinedTeamDto { TeamId = invite.TeamId, TeamName = invite.Team.Name });
    }

    // The pending, unexpired invite for this token, or null. Anything that isn't a well-formed token is
    // refused without a database lookup.
    private async Task<TeamInvite?> FindUsableInviteAsync(string token, CancellationToken cancellationToken = default)
    {
        if (!InviteToken.IsWellFormed(token))
            return null;

        var invite = await _teamRepository.GetInviteByTokenHashAsync(InviteToken.Hash(token), cancellationToken);
        if (invite == null || invite.Status != InviteStatus.Pending || invite.CreatedAt <= InviteCutoff)
            return null;
        return invite;
    }

    public async Task<Result<List<TeamPendingInviteDto>>> GetTeamInvitesAsync(int teamId, string userId, CancellationToken cancellationToken = default)
    {
        var requester = await _teamRepository.GetTeamMemberAsync(teamId, userId, cancellationToken);
        if (requester == null || !requester.CanManageTeam)
            return Result<List<TeamPendingInviteDto>>.Forbidden(CannotManageInvites);

        var invites = await _teamRepository.GetTeamPendingInvitesAsync(teamId, InviteCutoff, cancellationToken);
        var names = await _identityService.GetUsernamesByIdsAsync(invites.Select(i => i.SenderUserId));

        var dtos = invites.Select(invite => new TeamPendingInviteDto
        {
            InviteId = invite.Id,
            SenderUsername = names.GetValueOrDefault(invite.SenderUserId) ?? "Unknown",
            CreatedAt = invite.CreatedAt,
            ExpiresAt = invite.ExpiresAt
        }).ToList();

        return Result<List<TeamPendingInviteDto>>.SuccessResult(dtos);
    }

    public async Task<Result<string>> CancelInviteAsync(int teamId, string userId, int inviteId)
    {
        var requester = await _teamRepository.GetTeamMemberAsync(teamId, userId);
        if (requester == null || !requester.CanManageTeam)
            return Result<string>.Forbidden(CannotManageInvites);

        var write = await _teamRepository.WriteAsManagerAsync(teamId, userId, () => _teamRepository.CancelPendingInviteAsync(teamId, inviteId));
        if (!write.Done)
            return ManagerWriteResults.Failure<string>(write.Outcome, CannotManageInvites);
        if (!write.Value)
            return Result<string>.NotFound("This invite link was already used or canceled.");

        return Result<string>.SuccessResult("Invite link canceled.");
    }


}