using RosterSensei.Application.Common;
using RosterSensei.Application.Services;
using RosterSensei.Domain.Enums;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// Invite links: a manager makes one and sends it; whoever opens it first while it's valid joins as a Player.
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

    private async Task<string> CreateLinkAsync(string? by = null)
    {
        var created = await _db.TeamService().CreateInviteAsync(_teamId, by ?? _owner);
        Assert.True(created.Success, created.ErrorMessage);
        Assert.True(InviteToken.IsWellFormed(created.Data!.Token));
        return created.Data.Token;
    }

    [Fact]
    public async Task A_link_shows_the_team_and_who_made_it()
    {
        var token = await CreateLinkAsync();

        var preview = await _db.TeamService().GetInviteAsync(token, _invitee);

        Assert.True(preview.Success, preview.ErrorMessage);
        Assert.Equal(_teamId, preview.Data!.TeamId);
        Assert.Equal("Team of owner", preview.Data.TeamName);
        Assert.Equal("owner", preview.Data.SenderUsername);
        Assert.False(preview.Data.AlreadyMember);
        Assert.Equal(_db.Time.GetUtcNow().UtcDateTime + TimeSpan.FromHours(72), preview.Data.ExpiresAt);
    }

    [Fact]
    public async Task Accepting_joins_the_team_as_a_Player_and_uses_the_link_up()
    {
        var token = await CreateLinkAsync();

        var result = await _db.TeamService().AcceptInviteAsync(token, _invitee);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(_teamId, result.Data!.TeamId);
        Assert.Equal(TeamRole.Player, _db.RoleOf(_teamId, _invitee));
        Assert.Empty((await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!);

        using var context = _db.CreateContext();
        var invite = context.TeamInvites.Single();
        Assert.Equal(InviteStatus.Accepted, invite.Status);
        Assert.Equal(_invitee, invite.AcceptedByUserId);
    }

    [Fact]
    public async Task A_link_works_for_one_person_only()
    {
        var token = await CreateLinkAsync();
        var other = _db.AddUser("other");
        await _db.TeamService().AcceptInviteAsync(token, _invitee);

        var second = await _db.TeamService().AcceptInviteAsync(token, other);

        Assert.Equal(ErrorType.NotFound, second.ErrorType);
        Assert.Null(_db.RoleOf(_teamId, other));
        Assert.Equal(ErrorType.NotFound, (await _db.TeamService().GetInviteAsync(token, other)).ErrorType);
    }

    [Fact]
    public async Task A_member_opening_the_link_does_not_use_it_up()
    {
        var token = await CreateLinkAsync();

        var preview = await _db.TeamService().GetInviteAsync(token, _owner);
        var result = await _db.TeamService().AcceptInviteAsync(token, _owner);

        Assert.True(preview.Data!.AlreadyMember);
        Assert.False(result.Success);
        Assert.True((await _db.TeamService().AcceptInviteAsync(token, _invitee)).Success);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("../../../../../../../../../../../etc/passwd")]
    public async Task An_unknown_or_malformed_token_is_not_found(string token)
    {
        Assert.Equal(ErrorType.NotFound, (await _db.TeamService().GetInviteAsync(token, _invitee)).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await _db.TeamService().AcceptInviteAsync(token, _invitee)).ErrorType);
    }

    [Fact]
    public async Task A_link_expires_after_72_hours()
    {
        var token = await CreateLinkAsync();
        _db.Time.Advance(TimeSpan.FromHours(72));

        Assert.Equal(ErrorType.NotFound, (await _db.TeamService().GetInviteAsync(token, _invitee)).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await _db.TeamService().AcceptInviteAsync(token, _invitee)).ErrorType);
        Assert.Null(_db.RoleOf(_teamId, _invitee));
        Assert.Empty((await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!);
    }

    [Fact]
    public async Task A_link_still_works_just_before_it_expires()
    {
        var token = await CreateLinkAsync();
        _db.Time.Advance(TimeSpan.FromHours(72) - TimeSpan.FromSeconds(1));

        Assert.True((await _db.TeamService().AcceptInviteAsync(token, _invitee)).Success);
    }

    [Theory]
    [InlineData(TeamRole.Captain)]
    [InlineData(TeamRole.Officer)]
    [InlineData(TeamRole.Coach)]
    public async Task Managers_can_make_links(TeamRole role)
    {
        var manager = _db.AddUser("manager");
        var teamId = _db.AddTeam(_owner, TeamRole.Player, (manager, role));

        Assert.True((await _db.TeamService().CreateInviteAsync(teamId, manager)).Success);
    }

    [Fact]
    public async Task Players_and_outsiders_cannot_make_or_see_links()
    {
        var player = _db.AddUser("player");
        var teamId = _db.AddTeam(_owner, (player, TeamRole.Player));

        Assert.Equal(ErrorType.Forbidden, (await _db.TeamService().CreateInviteAsync(teamId, player)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await _db.TeamService().CreateInviteAsync(teamId, _invitee)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await _db.TeamService().GetTeamInvitesAsync(teamId, player)).ErrorType);
    }

    [Fact]
    public async Task Managers_see_the_unused_links_but_never_the_tokens_again()
    {
        await CreateLinkAsync();
        _db.Time.Advance(TimeSpan.FromMinutes(1));
        await CreateLinkAsync();

        var invites = await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner);

        Assert.True(invites.Success, invites.ErrorMessage);
        Assert.Equal(2, invites.Data!.Count);
        Assert.True(invites.Data[0].CreatedAt > invites.Data[1].CreatedAt);
        Assert.All(invites.Data, i => Assert.Equal("owner", i.SenderUsername));

        using var context = _db.CreateContext();
        Assert.All(context.TeamInvites, i => Assert.Equal(64, i.TokenHash!.Length));
    }

    [Fact]
    public async Task A_team_can_have_only_so_many_unused_links()
    {
        for (var i = 0; i < TeamService.MaxActiveInvites; i++)
            await CreateLinkAsync();

        Assert.False((await _db.TeamService().CreateInviteAsync(_teamId, _owner)).Success);

        // Expired ones don't count.
        _db.Time.Advance(TimeSpan.FromHours(72));
        await CreateLinkAsync();
    }

    [Fact]
    public async Task A_canceled_link_cannot_be_used()
    {
        var token = await CreateLinkAsync();
        var inviteId = Assert.Single((await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!).InviteId;

        Assert.True((await _db.TeamService().CancelInviteAsync(_teamId, _owner, inviteId)).Success);

        Assert.Equal(ErrorType.NotFound, (await _db.TeamService().AcceptInviteAsync(token, _invitee)).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await _db.TeamService().CancelInviteAsync(_teamId, _owner, inviteId)).ErrorType);
    }

    [Fact]
    public async Task Another_teams_link_cannot_be_canceled()
    {
        await CreateLinkAsync();
        var inviteId = Assert.Single((await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!).InviteId;
        var otherOwner = _db.AddUser("other");
        var otherTeam = _db.AddTeam(otherOwner);

        var cancel = await _db.TeamService().CancelInviteAsync(otherTeam, otherOwner, inviteId);

        Assert.Equal(ErrorType.NotFound, cancel.ErrorType);
        Assert.Single((await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!);
    }

    [Fact]
    public async Task Two_people_opening_the_same_link_at_once_only_one_joins()
    {
        for (var round = 0; round < 10; round++)
        {
            var token = await CreateLinkAsync();
            var first = _db.AddUser($"first{round}");
            var second = _db.AddUser($"second{round}");

            var results = await Task.WhenAll(
                _db.TeamService().AcceptInviteAsync(token, first),
                _db.TeamService().AcceptInviteAsync(token, second));

            Assert.Single(results, r => r.Success);
            Assert.Equal(1, new[] { first, second }.Count(u => _db.RoleOf(_teamId, u) != null));
        }
    }

    [Fact]
    public async Task Cancel_and_accept_at_the_same_time_only_one_wins()
    {
        for (var round = 0; round < 10; round++)
        {
            var invitee = _db.AddUser($"racer{round}");
            var token = await CreateLinkAsync();
            var inviteId = (await _db.TeamService().GetTeamInvitesAsync(_teamId, _owner)).Data!.First().InviteId;

            var cancelTask = _db.TeamService().CancelInviteAsync(_teamId, _owner, inviteId);
            var acceptTask = _db.TeamService().AcceptInviteAsync(token, invitee);
            await Task.WhenAll(cancelTask, acceptTask);

            Assert.NotEqual((await cancelTask).Success, (await acceptTask).Success);
            Assert.Equal((await acceptTask).Success ? TeamRole.Player : null, _db.RoleOf(_teamId, invitee));
        }
    }
}
