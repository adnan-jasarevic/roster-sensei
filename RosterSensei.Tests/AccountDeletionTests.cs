using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Services;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

public class AccountDeletionTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _officer;
    private readonly string _player;
    private readonly int _teamId;

    public AccountDeletionTests()
    {
        _owner = _db.AddUser("owner");
        _officer = _db.AddUser("officer");
        _player = _db.AddUser("player");
        _teamId = _db.AddTeam(_owner, (_officer, TeamRole.Officer), (_player, TeamRole.Player));
    }

    public void Dispose() => _db.Dispose();

    private static CreateMatchDto FinishedMatch(params string[] players) => new()
    {
        OpponentName = "Osaka Oni",
        ScheduledDate = DateTime.UtcNow.AddDays(-1),
        PlayedDate = DateTime.UtcNow.AddDays(-1),
        Status = MatchStatus.Finished,
        BestOf = 1,
        OurScore = 13,
        OpponentScore = 9,
        Lineup = players.Select(p => new LineupPlayerDto { UserId = p, Played = true, Rating = 1.10m }).ToList()
    };

    [Fact]
    public async Task An_Owner_cannot_delete_their_account_and_is_told_which_teams_to_hand_on()
    {
        var result = await _db.AccountDataService().DeleteAccountAsync(_owner);

        Assert.False(result.Success);
        Assert.Equal(ErrorType.Validation, result.ErrorType);
        Assert.Contains("Team of owner", result.ErrorMessage);
        Assert.Equal(TeamRole.Captain, _db.RoleOf(_teamId, _owner));
    }

    [Fact]
    public async Task A_former_Owner_can_delete_their_account_after_transferring_ownership()
    {
        var transfer = await _db.TeamService().TransferOwnershipAsync(_teamId, _owner, _officer);
        Assert.True(transfer.Success, transfer.ErrorMessage);

        var result = await _db.AccountDataService().DeleteAccountAsync(_owner);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Null(_db.RoleOf(_teamId, _owner));
        Assert.Equal(_officer, _db.OwnerOf(_teamId));
    }

    [Fact]
    public async Task Deleting_removes_personal_data_and_the_membership()
    {
        _db.SetSteamId(_player, "76561198000000001");
        using (var context = _db.CreateContext())
        {
            context.UserAvailabilities.Add(new UserAvailability { UserId = _player, TimeZone = "Europe/Sarajevo" });
            context.Notifications.Add(new Notification { UserId = _player, TeamId = _teamId, Type = NotificationType.AvailabilityReminder });
            context.MapRatings.Add(new MapRating { UserId = _player, TeamId = _teamId, MapName = "Mirage", Side = MapSide.T, Rating = 7 });
            context.RefreshTokens.Add(new RefreshToken { UserId = _player, TokenHash = new string('a', 64), FamilyId = Guid.NewGuid(), ExpiresAt = DateTime.UtcNow.AddDays(1) });
            context.SaveChanges();
        }

        var result = await _db.AccountDataService().DeleteAccountAsync(_player);

        Assert.True(result.Success, result.ErrorMessage);
        using var check = _db.CreateContext();
        var user = check.Users.Single(u => u.Id == _player);
        Assert.Equal(AccountDataService.DeletedUsername, user.UserName);
        Assert.Null(user.Email);
        Assert.Null(user.NormalizedEmail);
        Assert.Null(user.NormalizedUserName);
        Assert.Null(user.PasswordHash);
        Assert.Null(user.SteamId);
        Assert.NotNull(user.DeletedAt);
        Assert.Null(_db.RoleOf(_teamId, _player));
        Assert.False(check.UserAvailabilities.Any(a => a.UserId == _player));
        Assert.False(check.Notifications.Any(n => n.UserId == _player));
        Assert.False(check.MapRatings.Any(r => r.UserId == _player));
        Assert.False(check.RefreshTokens.Any(t => t.UserId == _player));
        Assert.Contains(_player, _db.ActiveUsers.Forgotten);
    }

    [Fact]
    public async Task Match_stats_stay_with_the_team_as_a_deleted_player()
    {
        var created = await _db.MatchService().AddMatchAsync(_owner, _teamId, FinishedMatch(_owner, _player));
        Assert.True(created.Success, created.ErrorMessage);

        var result = await _db.AccountDataService().DeleteAccountAsync(_player);
        Assert.True(result.Success, result.ErrorMessage);

        var matches = await _db.MatchService().GetTeamMatchesAsync(_owner, _teamId);
        var entry = matches.Data!.Single().Lineup.Single(p => p.UserId == _player);
        Assert.Equal("Deleted player", entry.Username);
        Assert.Equal(1.10m, entry.Rating);
    }

    [Fact]
    public async Task A_coach_entry_loses_its_name_and_Steam_account_but_stays_on_the_match()
    {
        var created = await _db.MatchService().AddMatchAsync(_owner, _teamId, FinishedMatch(_owner));
        using (var context = _db.CreateContext())
        {
            context.MatchCoaches.Add(new MatchCoach { MatchId = created.Data!.Id, UserId = _player, Name = "real name", SteamId = "76561198000000001" });
            context.SaveChanges();
        }

        await _db.AccountDataService().DeleteAccountAsync(_player);

        using var check = _db.CreateContext();
        var coach = check.MatchCoaches.Single();
        Assert.Equal(_player, coach.UserId);
        Assert.Null(coach.Name);
        Assert.Null(coach.SteamId);
    }

    [Fact]
    public async Task Pending_invites_to_the_deleted_account_are_removed()
    {
        var outsider = _db.AddUser("outsider");
        using (var context = _db.CreateContext())
        {
            context.TeamInvites.Add(new TeamInvite { TeamId = _teamId, TargetUserId = outsider, TargetUserEmail = TestDatabase.EmailOf("outsider"), SenderUserId = _owner });
            context.SaveChanges();
        }

        var result = await _db.AccountDataService().DeleteAccountAsync(outsider);

        Assert.True(result.Success, result.ErrorMessage);
        using var check = _db.CreateContext();
        Assert.False(check.TeamInvites.Any());
    }

    [Fact]
    public async Task A_deleted_account_cannot_be_deleted_again_or_create_a_team()
    {
        await _db.AccountDataService().DeleteAccountAsync(_player);

        var again = await _db.AccountDataService().DeleteAccountAsync(_player);
        var team = await _db.TeamService().CreateTeamAsync(_player, new CreateTeamDto { Name = "Ghosts" });

        Assert.Equal(ErrorType.NotFound, again.ErrorType);
        Assert.False(team.Success);
    }

    [Fact]
    public async Task Two_deleted_players_can_both_be_in_one_match()
    {
        var created = await _db.MatchService().AddMatchAsync(_owner, _teamId, FinishedMatch(_owner, _officer, _player));
        await _db.TeamService().TransferOwnershipAsync(_teamId, _owner, _officer);

        Assert.True((await _db.AccountDataService().DeleteAccountAsync(_owner)).Success);
        Assert.True((await _db.AccountDataService().DeleteAccountAsync(_player)).Success);

        var lineup = (await _db.MatchService().GetTeamMatchesAsync(_officer, _teamId)).Data!.Single().Lineup;
        Assert.Equal(2, lineup.Count(p => p.Username == "Deleted player"));
    }

    [Fact]
    public async Task The_export_holds_the_users_own_data()
    {
        await _db.MatchService().AddMatchAsync(_owner, _teamId, FinishedMatch(_owner, _player));
        using (var context = _db.CreateContext())
        {
            context.MapRatings.Add(new MapRating { UserId = _player, TeamId = _teamId, MapName = "Mirage", Side = MapSide.CT, Rating = 8 });
            context.SaveChanges();
        }

        var result = await _db.AccountDataService().ExportAsync(_player);

        Assert.True(result.Success, result.ErrorMessage);
        var data = result.Data!;
        Assert.Equal(TestDatabase.EmailOf("player"), data.Account.Email);
        Assert.Equal("Team of owner", data.Teams.Single().TeamName);
        Assert.False(data.Teams.Single().IsOwner);
        Assert.Equal("Mirage", data.MapRatings.Single().MapName);
        Assert.Equal(1.10m, data.Matches.Single().Rating);
    }

    [Fact]
    public async Task A_deleted_account_has_nothing_to_export()
    {
        await _db.AccountDataService().DeleteAccountAsync(_player);

        var result = await _db.AccountDataService().ExportAsync(_player);

        Assert.Equal(ErrorType.NotFound, result.ErrorType);
    }

    private void AssertNothingBelongsToDeletedAccounts()
    {
        using var context = _db.CreateContext();
        var deleted = context.Users.Where(u => u.DeletedAt != null).Select(u => u.Id).ToList();
        Assert.False(context.Teams.Any(t => deleted.Contains(t.OwnerId)));
        Assert.False(context.TeamMembers.Any(m => deleted.Contains(m.UserId)));
    }

    [Fact]
    public async Task Deleting_while_ownership_is_handed_to_the_same_user_never_leaves_a_deleted_Owner()
    {
        for (var round = 0; round < 10; round++)
        {
            var heir = _db.AddUser($"heir{round}");
            var owner = _db.AddUser($"boss{round}");
            var teamId = _db.AddTeam(owner, (heir, TeamRole.Officer));

            var transfer = _db.TeamService().TransferOwnershipAsync(teamId, owner, heir);
            var delete = _db.AccountDataService().DeleteAccountAsync(heir);
            await Task.WhenAll(transfer, delete);

            Assert.False((await transfer).Success && (await delete).Success);
            AssertNothingBelongsToDeletedAccounts();
        }
    }

    [Fact]
    public async Task Deleting_while_accepting_an_invite_never_leaves_a_deleted_member()
    {
        for (var round = 0; round < 10; round++)
        {
            var invitee = _db.AddUser($"racer{round}");
            Assert.True((await _db.TeamService().InviteMemberAsync(_teamId, _owner, TestDatabase.EmailOf(invitee))).Success);
            var inviteId = Assert.Single(await _db.TeamService().GetMyPendingInvitesAsync(invitee)).InviteId;

            var accept = _db.TeamService().RespondToInviteAsync(inviteId, invitee, isAccepted: true);
            var delete = _db.AccountDataService().DeleteAccountAsync(invitee);
            await Task.WhenAll(accept, delete);

            AssertNothingBelongsToDeletedAccounts();
        }
    }

    [Fact]
    public async Task Deleting_while_creating_a_team_never_leaves_a_team_owned_by_a_deleted_account()
    {
        for (var round = 0; round < 10; round++)
        {
            var user = _db.AddUser($"founder{round}");

            var create = _db.TeamService().CreateTeamAsync(user, new CreateTeamDto { Name = $"New team {round}" });
            var delete = _db.AccountDataService().DeleteAccountAsync(user);
            await Task.WhenAll(create, delete);

            AssertNothingBelongsToDeletedAccounts();
        }
    }
}
