using RosterSensei.Application.Common;
using RosterSensei.Domain.Enums;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

public class InviteTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _invitee;
    private readonly int _teamId;

    public InviteTests()
    {
        _owner = _db.AddUser("owner");
        _invitee = _db.AddUser("invitee");
        _teamId = _db.AddTeam(_owner);
    }

    public void Dispose() => _db.Dispose();

    private async Task<int> SendInviteAsync()
    {
        var sent = await _db.TeamService().InviteMemberAsync(_teamId, _owner, TestDatabase.EmailOf(_invitee));
        Assert.True(sent.Success, sent.ErrorMessage);

        var pending = await _db.TeamService().GetMyPendingInvitesAsync(_invitee);
        return Assert.Single(pending).InviteId;
    }

    [Fact]
    public async Task Invite_shows_up_for_the_invitee_with_team_and_sender()
    {
        await SendInviteAsync();

        var invite = Assert.Single(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));
        Assert.Equal(_teamId, invite.TeamId);
        Assert.Equal("Team of owner", invite.TeamName);
        Assert.Equal("owner", invite.SenderUsername);
    }

    [Fact]
    public async Task Accepting_joins_the_team_as_a_Player()
    {
        var inviteId = await SendInviteAsync();

        var result = await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted: true);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(TeamRole.Player, _db.RoleOf(_teamId, _invitee));
        Assert.Empty(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));
    }

    [Fact]
    public async Task Declining_does_not_join_the_team()
    {
        var inviteId = await SendInviteAsync();

        var result = await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted: false);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Null(_db.RoleOf(_teamId, _invitee));
        Assert.Empty(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));
    }

    [Fact]
    public async Task Declined_user_can_be_invited_again()
    {
        var inviteId = await SendInviteAsync();
        await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted: false);

        await SendInviteAsync();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task An_invite_can_only_be_answered_once(bool first, bool second)
    {
        var inviteId = await SendInviteAsync();
        Assert.True((await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, first)).Success);

        var again = await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, second);

        Assert.False(again.Success);
        Assert.Equal(ErrorType.Validation, again.ErrorType);
        Assert.Equal(first ? TeamRole.Player : null, _db.RoleOf(_teamId, _invitee));
    }

    [Fact]
    public async Task Only_the_invitee_can_answer()
    {
        var inviteId = await SendInviteAsync();
        var someoneElse = _db.AddUser("someone");

        var result = await _db.TeamService().RespondToInviteAsync(inviteId, someoneElse, isAccepted: true);

        Assert.Equal(ErrorType.Forbidden, result.ErrorType);
        Assert.Null(_db.RoleOf(_teamId, someoneElse));
    }

    [Fact]
    public async Task Answering_a_missing_invite_is_not_found()
    {
        var result = await _db.TeamService().RespondToInviteAsync(999, _invitee, isAccepted: true);

        Assert.Equal(ErrorType.NotFound, result.ErrorType);
    }

    [Fact]
    public async Task A_second_pending_invite_is_rejected()
    {
        await SendInviteAsync();

        var result = await _db.TeamService().InviteMemberAsync(_teamId, _owner, TestDatabase.EmailOf(_invitee));

        Assert.False(result.Success);
        Assert.Single(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));
    }

    [Fact]
    public async Task Existing_members_cannot_be_invited()
    {
        var inviteId = await SendInviteAsync();
        await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted: true);

        var result = await _db.TeamService().InviteMemberAsync(_teamId, _owner, TestDatabase.EmailOf(_invitee));

        Assert.False(result.Success);
        Assert.Equal(ErrorType.Validation, result.ErrorType);
    }

    [Fact]
    public async Task You_cannot_invite_yourself()
    {
        var result = await _db.TeamService().InviteMemberAsync(_teamId, _owner, TestDatabase.EmailOf(_owner));

        Assert.False(result.Success);
    }

    [Fact]
    public async Task Unregistered_email_is_not_found()
    {
        var result = await _db.TeamService().InviteMemberAsync(_teamId, _owner, "nobody@example.com");

        Assert.Equal(ErrorType.NotFound, result.ErrorType);
    }

    [Fact]
    public async Task Without_invite_rights_the_answer_is_the_same_for_registered_and_unknown_emails()
    {
        var outsider = _db.AddUser("outsider");

        var registered = await _db.TeamService().InviteMemberAsync(_teamId, outsider, TestDatabase.EmailOf(_invitee));
        var unknown = await _db.TeamService().InviteMemberAsync(_teamId, outsider, "nobody@example.com");
        var noTeam = await _db.TeamService().InviteMemberAsync(999, outsider, "nobody@example.com");

        Assert.Equal(ErrorType.Forbidden, registered.ErrorType);
        Assert.Equal(registered.ErrorType, unknown.ErrorType);
        Assert.Equal(registered.ErrorMessage, unknown.ErrorMessage);
        Assert.Equal(registered.ErrorMessage, noTeam.ErrorMessage);
    }

    [Fact]
    public async Task Invite_expires_after_72_hours()
    {
        await SendInviteAsync();
        var invite = Assert.Single(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));
        Assert.Equal(invite.CreatedAt.AddHours(72), invite.ExpiresAt);

        _db.Time.Advance(TimeSpan.FromHours(71));
        Assert.Single(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));

        _db.Time.Advance(TimeSpan.FromHours(1));
        Assert.Empty(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));
        Assert.Empty((await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Expired_invite_cannot_be_answered(bool isAccepted)
    {
        var inviteId = await SendInviteAsync();
        _db.Time.Advance(TimeSpan.FromHours(72));

        var result = await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted);
        var again = await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted);

        Assert.False(result.Success);
        Assert.Contains("expired", result.ErrorMessage);
        Assert.Contains("expired", again.ErrorMessage);
        Assert.Null(_db.RoleOf(_teamId, _invitee));
        Assert.Equal(InviteStatus.Expired, StatusOf(inviteId));
    }

    [Fact]
    public async Task Expired_invite_can_be_sent_again()
    {
        var oldInviteId = await SendInviteAsync();
        _db.Time.Advance(TimeSpan.FromHours(73));

        var newInviteId = await SendInviteAsync();

        Assert.NotEqual(oldInviteId, newInviteId);
        Assert.Equal(InviteStatus.Expired, StatusOf(oldInviteId));
        Assert.True((await _db.TeamService().RespondToInviteAsync(newInviteId, _invitee, isAccepted: true)).Success);
    }

    [Fact]
    public async Task Managers_see_the_teams_pending_invites()
    {
        var inviteId = await SendInviteAsync();

        var result = await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner);

        Assert.True(result.Success, result.ErrorMessage);
        var invite = Assert.Single(result.Data!);
        Assert.Equal(inviteId, invite.InviteId);
        Assert.Equal(TestDatabase.EmailOf(_invitee), invite.Email);
        Assert.Equal("invitee", invite.Username);
        Assert.Equal("owner", invite.SenderUsername);
    }

    [Fact]
    public async Task Answered_invites_leave_the_teams_list()
    {
        var inviteId = await SendInviteAsync();
        await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted: false);

        Assert.Empty((await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!);
    }

    [Fact]
    public async Task Canceled_invite_disappears_and_cannot_be_accepted()
    {
        var inviteId = await SendInviteAsync();

        var cancel = await _db.TeamService().CancelInviteAsync(_teamId, _owner, inviteId);

        Assert.True(cancel.Success, cancel.ErrorMessage);
        Assert.Empty(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));
        Assert.Empty((await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!);
        Assert.False((await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted: true)).Success);
        Assert.Null(_db.RoleOf(_teamId, _invitee));
    }

    [Fact]
    public async Task Canceled_user_can_be_invited_again()
    {
        var inviteId = await SendInviteAsync();
        await _db.TeamService().CancelInviteAsync(_teamId, _owner, inviteId);

        await SendInviteAsync();
    }

    [Fact]
    public async Task Answered_invite_cannot_be_canceled()
    {
        var inviteId = await SendInviteAsync();
        await _db.TeamService().RespondToInviteAsync(inviteId, _invitee, isAccepted: true);

        var cancel = await _db.TeamService().CancelInviteAsync(_teamId, _owner, inviteId);

        Assert.Equal(ErrorType.NotFound, cancel.ErrorType);
        Assert.Equal(TeamRole.Player, _db.RoleOf(_teamId, _invitee));
    }

    [Fact]
    public async Task Another_teams_invite_cannot_be_canceled()
    {
        var inviteId = await SendInviteAsync();
        var otherOwner = _db.AddUser("other");
        var otherTeam = _db.AddTeam(otherOwner);

        var cancel = await _db.TeamService().CancelInviteAsync(otherTeam, otherOwner, inviteId);

        Assert.Equal(ErrorType.NotFound, cancel.ErrorType);
        Assert.Single(await _db.TeamService().GetMyPendingInvitesAsync(_invitee));
    }

    [Fact]
    public async Task Cancel_and_accept_at_the_same_time_only_one_wins()
    {
        for (var round = 0; round < 10; round++)
        {
            var invitee = _db.AddUser($"racer{round}");
            Assert.True((await _db.TeamService().InviteMemberAsync(_teamId, _owner, TestDatabase.EmailOf(invitee))).Success);
            var inviteId = Assert.Single(await _db.TeamService().GetMyPendingInvitesAsync(invitee)).InviteId;

            var cancelTask = _db.TeamService().CancelInviteAsync(_teamId, _owner, inviteId);
            var acceptTask = _db.TeamService().RespondToInviteAsync(inviteId, invitee, isAccepted: true);
            await Task.WhenAll(cancelTask, acceptTask);
            var cancel = await cancelTask;
            var accept = await acceptTask;

            Assert.NotEqual(cancel.Success, accept.Success);
            Assert.Equal(accept.Success ? TeamRole.Player : null, _db.RoleOf(_teamId, invitee));
        }
    }

    private InviteStatus StatusOf(int inviteId)
    {
        using var context = _db.CreateContext();
        return context.TeamInvites.Single(i => i.Id == inviteId).Status;
    }
}
