using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RosterSensei.Api.RateLimiting;

namespace RosterSensei.Api.Controllers;

[Authorize]
[Route("api/[controller]")]
public class TeamsController : ApiControllerBase
{
    private readonly ITeamService _teamService;

    public TeamsController(ITeamService teamService)
    {
        _teamService = teamService;
    }

    [HttpPost]
    public async Task<IActionResult> CreateTeam([FromBody] CreateTeamDto dto)
        => ToActionResult(await _teamService.CreateTeamAsync(UserId, dto));

    [HttpGet("my-teams")]
    public async Task<IActionResult> GetMyTeams(CancellationToken cancellationToken)
        => Ok(await _teamService.GetUserTeamsAsync(UserId, cancellationToken));

    [HttpDelete("{teamId}/members/{memberId}")]
    public async Task<IActionResult> RemoveMember(int teamId, string memberId)
        => ToMessageResult(await _teamService.RemoveMemberAsync(teamId, UserId, memberId));

    [HttpPost("{teamId}/leave")]
    public async Task<IActionResult> LeaveTeam(int teamId)
        => ToMessageResult(await _teamService.LeaveTeamAsync(teamId, UserId));

    [HttpDelete("{teamId}")]
    public async Task<IActionResult> DeleteTeam(int teamId)
        => ToMessageResult(await _teamService.DeleteTeamAsync(teamId, UserId));

    [HttpGet("{teamId}/dashboard")]
    public async Task<IActionResult> GetTeamDashboard(int teamId, CancellationToken cancellationToken)
        => ToActionResult(await _teamService.GetTeamDashboardAsync(teamId, UserId, cancellationToken));

    [HttpGet("{teamId}/members")]
    public async Task<IActionResult> GetTeamMembers(int teamId, CancellationToken cancellationToken)
        => ToActionResult(await _teamService.GetTeamMembersAsync(teamId, UserId, cancellationToken));

    [HttpPut("{teamId}/members/{memberId}/role")]
    public async Task<IActionResult> ChangeMemberRole(int teamId, string memberId, [FromBody] ChangeRoleDto dto)
        => ToMessageResult(await _teamService.ChangeMemberRoleAsync(teamId, UserId, memberId, dto.NewRole));

    [HttpPut("{teamId}/transfer-ownership")]
    public async Task<IActionResult> TransferOwnership(int teamId, [FromBody] TransferOwnershipDto dto)
        => ToMessageResult(await _teamService.TransferOwnershipAsync(teamId, UserId, dto.NewOwnerId));

    // Makes a new invite link for the team.
    [HttpPost("{teamId}/invites")]
    [EnableRateLimiting(RateLimits.Invites)]
    public async Task<IActionResult> CreateInvite(int teamId)
        => ToActionResult(await _teamService.CreateInviteAsync(teamId, UserId));

    [HttpGet("{teamId}/invites")]
    public async Task<IActionResult> GetTeamInvites(int teamId, CancellationToken cancellationToken)
        => ToActionResult(await _teamService.GetTeamInvitesAsync(teamId, UserId, cancellationToken));

    [HttpDelete("{teamId}/invites/{inviteId}")]
    public async Task<IActionResult> CancelInvite(int teamId, int inviteId)
        => ToMessageResult(await _teamService.CancelInviteAsync(teamId, UserId, inviteId));

    // The team an invite link is for, shown before joining. Limited per user like making links, although a
    // token can't be guessed anyway.
    [HttpGet("join/{token}")]
    [EnableRateLimiting(RateLimits.Invites)]
    public async Task<IActionResult> GetInvite(string token, CancellationToken cancellationToken)
        => ToActionResult(await _teamService.GetInviteAsync(token, UserId, cancellationToken));

    [HttpPost("join/{token}")]
    [EnableRateLimiting(RateLimits.Invites)]
    public async Task<IActionResult> AcceptInvite(string token)
        => ToActionResult(await _teamService.AcceptInviteAsync(token, UserId));
}
