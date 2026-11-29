using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// A manager who is demoted or removed after the service checked their role, but before the save,
// gets 403 and nothing is saved: the role is checked again inside the write.
public class ManagerRoleRaceTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _officer;
    private readonly string _player;
    private readonly int _teamId;

    private static readonly DateOnly OffDay = new(2026, 12, 24);
    private static readonly DateOnly NextWeek = new(2026, 11, 23);

    public ManagerRoleRaceTests()
    {
        _owner = _db.AddUser("owner");
        _officer = _db.AddUser("officer");
        _player = _db.AddUser("player");
        // The Owner plays as a Player, so their rights come from ownership alone.
        _teamId = _db.AddTeam(_owner, TeamRole.Player, (_officer, TeamRole.Officer), (_player, TeamRole.Player));
    }

    public void Dispose() => _db.Dispose();

    private void DemoteOfficerBeforeSave() => _db.BeforeNextManagerWrite = () => _db.SetRole(_teamId, _officer, TeamRole.Player);
    private void RemoveOfficerBeforeSave() => _db.BeforeNextManagerWrite = () => _db.RemoveMember(_teamId, _officer);

    private static CreateMatchDto NewMatch() => new()
    {
        OpponentName = "Kyoto Kitsune",
        ScheduledDate = DateTime.UtcNow.AddDays(-1),
        Status = MatchStatus.Scheduled
    };

    private SaveTeamEventDto NewEvent() => new()
    {
        Title = "Pracc",
        StartTime = DateTime.UtcNow.AddDays(1),
        EndTime = DateTime.UtcNow.AddDays(1).AddHours(2),
        EventTypeId = _db.TypeId(_teamId, EventTypePreset.Other)
    };

    private static SaveTeamOffDayDto OffDayTimes() => new()
    {
        StartTime = OffDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        EndTime = OffDay.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
    };

    private static void AssertForbidden<T>(Result<T> result) =>
        Assert.Equal(ErrorType.Forbidden, result.ErrorType);

    [Fact]
    public async Task Demoted_before_saving_a_new_match_saves_nothing()
    {
        DemoteOfficerBeforeSave();
        var result = await _db.MatchService().AddMatchAsync(_officer, _teamId, NewMatch());

        AssertForbidden(result);
        Assert.Empty((await _db.MatchService().GetTeamMatchesAsync(_owner, _teamId)).Data!);
    }

    [Fact]
    public async Task Removed_before_saving_a_new_match_saves_nothing()
    {
        RemoveOfficerBeforeSave();
        var result = await _db.MatchService().AddMatchAsync(_officer, _teamId, NewMatch());

        AssertForbidden(result);
        Assert.Empty((await _db.MatchService().GetTeamMatchesAsync(_owner, _teamId)).Data!);
    }

    [Fact]
    public async Task Demoted_before_saving_a_match_edit_keeps_the_match_as_it_was()
    {
        var match = (await _db.MatchService().AddMatchAsync(_owner, _teamId, NewMatch())).Data!;

        DemoteOfficerBeforeSave();
        var result = await _db.MatchService().UpdateMatchAsync(_officer, _teamId, match.Id, new UpdateMatchDto
        {
            Version = match.Version,
            OpponentName = "Renamed",
            ScheduledDate = match.ScheduledDate,
            Status = MatchStatus.Scheduled
        });

        AssertForbidden(result);
        var stored = (await _db.MatchService().GetTeamMatchesAsync(_owner, _teamId)).Data!.Single();
        Assert.Equal("Kyoto Kitsune", stored.OpponentName);
        Assert.Equal(match.Version, stored.Version);
    }

    [Fact]
    public async Task Demoted_before_saving_a_lineup_keeps_the_old_lineup()
    {
        var match = (await _db.MatchService().AddMatchAsync(_owner, _teamId, NewMatch())).Data!;

        DemoteOfficerBeforeSave();
        var result = await _db.MatchService().SetLineupAsync(_officer, _teamId, match.Id, new SetMatchLineupDto
        {
            Players = [new LineupPlayerDto { UserId = _player }]
        });

        AssertForbidden(result);
        Assert.Empty((await _db.MatchService().GetTeamMatchesAsync(_owner, _teamId)).Data!.Single().Lineup);
    }

    [Fact]
    public async Task Demoted_before_saving_events_changes_nothing()
    {
        var events = _db.EventService();
        var existing = (await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent())).Data!;

        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.EventService().CreateEventAsync(_officer, _teamId, NewEvent()));

        _db.SetRole(_teamId, _officer, TeamRole.Officer);
        DemoteOfficerBeforeSave();
        var edit = NewEvent();
        edit.Title = "Renamed";
        edit.Version = existing.Version;
        AssertForbidden(await _db.EventService().UpdateEventAsync(_officer, _teamId, existing.Id, edit));

        _db.SetRole(_teamId, _officer, TeamRole.Officer);
        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.EventService().DeleteEventAsync(_officer, _teamId, existing.Id));

        var stored = (await events.GetEventsAsync(_owner, _teamId, DateTime.UtcNow, DateTime.UtcNow.AddDays(7))).Data!;
        Assert.Equal("Pracc", Assert.Single(stored).Title);
    }

    [Fact]
    public async Task Demoted_before_saving_event_types_changes_nothing()
    {
        var before = (await _db.EventTypeService().GetAsync(_owner, _teamId)).Data!.Types;
        var custom = before.First(t => !t.IsLocked);

        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.EventTypeService().CreateCustomAsync(_officer, _teamId, new SaveTeamEventTypeDto { Name = "Bootcamp", Color = "#123456" }));

        _db.SetRole(_teamId, _officer, TeamRole.Officer);
        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.EventTypeService().UpdateAsync(_officer, _teamId, custom.Id, new SaveTeamEventTypeDto { Name = "Renamed", Color = "#123456" }));

        _db.SetRole(_teamId, _officer, TeamRole.Officer);
        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.EventTypeService().DeleteAsync(_officer, _teamId, custom.Id));

        _db.SetRole(_teamId, _officer, TeamRole.Officer);
        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.EventTypeService().DeleteAllAsync(_officer, _teamId));

        var after = (await _db.EventTypeService().GetAsync(_owner, _teamId)).Data!.Types;
        Assert.Equal(before.Select(t => (t.Id, t.Name)), after.Select(t => (t.Id, t.Name)));
    }

    [Fact]
    public async Task Demoted_before_saving_off_days_changes_nothing()
    {
        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.OffDayService().MarkAsync(_officer, _teamId, OffDay, OffDayTimes()));

        Assert.True((await _db.OffDayService().MarkAsync(_owner, _teamId, OffDay, OffDayTimes())).Success);
        _db.SetRole(_teamId, _officer, TeamRole.Officer);
        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.OffDayService().UnmarkAsync(_officer, _teamId, OffDay));

        var days = (await _db.OffDayService().GetAsync(_owner, _teamId, OffDayTimes().StartTime.AddDays(-1), OffDayTimes().EndTime.AddDays(1))).Data!;
        Assert.Single(days);
    }

    [Fact]
    public async Task Demoted_before_sending_an_invite_sends_nothing()
    {
        var invitee = _db.AddUser("invitee");

        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.TeamService().InviteMemberAsync(_teamId, _officer, TestDatabase.EmailOf(invitee)));

        Assert.Empty(await _db.TeamService().GetMyPendingInvitesAsync(invitee));
    }

    [Fact]
    public async Task Demoted_before_sending_reminders_sends_nothing()
    {
        DemoteOfficerBeforeSave();
        AssertForbidden(await _db.ReminderService().RemindAsync(_officer, _teamId, NextWeek));

        // Nothing was claimed, so the Owner can still send this week's reminder straight away.
        Assert.True((await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek)).Success);
    }

    [Fact]
    public async Task Owner_playing_as_Player_still_passes_the_check_in_the_write()
    {
        var match = await _db.MatchService().AddMatchAsync(_owner, _teamId, NewMatch());

        Assert.True(match.Success, match.ErrorMessage);
    }

    [Fact]
    public async Task Promoted_before_saving_still_saves()
    {
        // Only losing rights matters; a change that keeps the requester a manager doesn't block the write.
        _db.BeforeNextManagerWrite = () => _db.SetRole(_teamId, _officer, TeamRole.Coach);
        var result = await _db.MatchService().AddMatchAsync(_officer, _teamId, NewMatch());

        Assert.True(result.Success, result.ErrorMessage);
    }
}
