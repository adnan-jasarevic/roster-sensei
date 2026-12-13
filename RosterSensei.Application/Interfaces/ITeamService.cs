using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Application.Interfaces;

public interface ITeamService
{
    Task<Result<TeamDto>> CreateTeamAsync(string userId, CreateTeamDto dto);
    Task<List<TeamDto>> GetUserTeamsAsync(string userId, CancellationToken cancellationToken = default);

    // Invite links: a manager makes one and sends it however they like; whoever opens it first can join.
    Task<Result<CreatedInviteDto>> CreateInviteAsync(int teamId, string userId);
    Task<Result<InvitePreviewDto>> GetInviteAsync(string token, string userId, CancellationToken cancellationToken = default);
    Task<Result<JoinedTeamDto>> AcceptInviteAsync(string token, string userId);

    Task<Result<string>> RemoveMemberAsync(int teamId, string ownerId, string memberIdToRemove);
    Task<Result<string>> LeaveTeamAsync(int teamId, string userId);
    Task<Result<string>> DeleteTeamAsync(int teamId, string userId);
    Task<Result<TeamDashboardDto>> GetTeamDashboardAsync(int teamId, string userId, CancellationToken cancellationToken = default);
    Task<Result<List<TeamMemberDto>>> GetTeamMembersAsync(int teamId, string userId, CancellationToken cancellationToken = default);

    Task<Result<string>> ChangeMemberRoleAsync(int teamId, string currentUserId, string targetMemberId, string newRoleStr);
    Task<Result<string>> TransferOwnershipAsync(int teamId, string currentOwnerId, string newOwnerId);
    Task<Result<List<TeamPendingInviteDto>>> GetTeamInvitesAsync(int teamId, string userId, CancellationToken cancellationToken = default);
    Task<Result<string>> CancelInviteAsync(int teamId, string userId, int inviteId);
}
