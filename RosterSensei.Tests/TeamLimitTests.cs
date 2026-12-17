using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

public class TeamLimitTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _officer;
    private readonly int _teamId;

    private static readonly DateTime Tomorrow = DateTime.UtcNow.Date.AddDays(1);

    public TeamLimitTests()
    {
        _owner = _db.AddUser("owner");
        _officer = _db.AddUser("officer");
        _teamId = _db.AddTeam(_owner, (_officer, TeamRole.Officer));
    }

    public void Dispose() => _db.Dispose();

    private void SeedMatches(int teamId, int count)
    {
        using var context = _db.CreateContext();
        context.Matches.AddRange(Enumerable.Range(0, count).Select(i => new Match
        {
            TeamId = teamId,
            OpponentName = $"Seed {i}",
            ScheduledDate = Tomorrow,
            Status = MatchStatus.Scheduled
        }));
        context.SaveChanges();
    }

    private void SeedEvents(int teamId, int count)
    {
        var typeId = _db.TypeId(teamId, EventTypePreset.Pracc);
        using var context = _db.CreateContext();
        context.TeamEvents.AddRange(Enumerable.Range(0, count).Select(i => new TeamEvent
        {
            TeamId = teamId,
            Title = $"Seed {i}",
            StartTime = Tomorrow.AddHours(i),
            EndTime = Tomorrow.AddHours(i + 1),
            EventTypeId = typeId,
            CreatedByUserId = _owner
        }));
        context.SaveChanges();
    }

    // Days from tomorrow on, one per seeded row.
    private void SeedOffDays(int teamId, int count)
    {
        using var context = _db.CreateContext();
        context.TeamOffDays.AddRange(Enumerable.Range(0, count).Select(i => new TeamOffDay
        {
            TeamId = teamId,
            Date = DateOnly.FromDateTime(Tomorrow.AddDays(i)),
            StartTime = Tomorrow.AddDays(i),
            EndTime = Tomorrow.AddDays(i + 1),
            CreatedByUserId = _owner
        }));
        context.SaveChanges();
    }

    private static CreateMatchDto NewMatch() => new()
    {
        OpponentName = "Osaka Oni",
        ScheduledDate = Tomorrow,
        Status = MatchStatus.Scheduled
    };

    private SaveTeamEventDto NewEvent() => new()
    {
        Title = "Pracc",
        StartTime = Tomorrow.AddHours(1),
        EndTime = Tomorrow.AddHours(2),
        EventTypeId = _db.TypeId(_teamId, EventTypePreset.Pracc)
    };

    private static SaveTeamOffDayDto OffDayTimes(DateOnly date)
    {
        var start = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        return new SaveTeamOffDayDto { StartTime = start, EndTime = start.AddDays(1) };
    }

    [Fact]
    public async Task A_team_at_the_match_limit_cannot_add_another()
    {
        SeedMatches(_teamId, TeamLimits.MaxMatches - 1);

        (await _db.MatchService().AddMatchAsync(_owner, _teamId, NewMatch())).AssertSuccess();
        var refused = await _db.MatchService().AddMatchAsync(_officer, _teamId, NewMatch());

        Assert.False(refused.Success);
        Assert.Equal(ErrorType.Validation, refused.ErrorType);
        Assert.Equal(TeamLimits.MatchesFull, refused.ErrorMessage);
        using var context = _db.CreateContext();
        Assert.Equal(TeamLimits.MaxMatches, context.Matches.Count(m => m.TeamId == _teamId));
    }

    [Fact]
    public async Task One_team_at_the_limit_does_not_stop_another_team()
    {
        SeedMatches(_teamId, TeamLimits.MaxMatches);
        var otherOwner = _db.AddUser("other");
        var otherTeam = _db.AddTeam(otherOwner);

        (await _db.MatchService().AddMatchAsync(otherOwner, otherTeam, NewMatch())).AssertSuccess();
    }

    [Fact]
    public async Task A_team_at_the_event_limit_can_add_again_after_deleting_one()
    {
        SeedEvents(_teamId, TeamLimits.MaxEvents);

        var refused = await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent());
        Assert.Equal(TeamLimits.EventsFull, refused.ErrorMessage);

        int oldest;
        using (var context = _db.CreateContext())
            oldest = context.TeamEvents.Where(e => e.TeamId == _teamId).Min(e => e.Id);
        (await _db.EventService().DeleteEventAsync(_owner, _teamId, oldest)).AssertSuccess();

        (await _db.EventService().CreateEventAsync(_owner, _teamId, NewEvent())).AssertSuccess();
    }

    [Fact]
    public async Task At_the_off_day_limit_a_new_day_is_refused_but_marking_a_marked_day_again_works()
    {
        SeedOffDays(_teamId, TeamLimits.MaxOffDays);
        var marked = DateOnly.FromDateTime(Tomorrow);
        var newDay = DateOnly.FromDateTime(Tomorrow.AddDays(TeamLimits.MaxOffDays));

        var refused = await _db.OffDayService().MarkAsync(_owner, _teamId, newDay, OffDayTimes(newDay));
        var again = await _db.OffDayService().MarkAsync(_owner, _teamId, marked, OffDayTimes(marked));

        Assert.Equal(TeamLimits.OffDaysFull, refused.ErrorMessage);
        Assert.True(again.Success, again.ErrorMessage);
    }

    // The count and the insert happen under the same member-row lock, so a burst from one person can't
    // squeeze past the limit.
    [Fact]
    public async Task A_burst_of_adds_from_one_person_stops_exactly_at_the_limit()
    {
        SeedMatches(_teamId, TeamLimits.MaxMatches - 3);

        var results = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => _db.MatchService().AddMatchAsync(_owner, _teamId, NewMatch())));

        Assert.Equal(3, results.Count(r => r.Success));
        Assert.All(results.Where(r => !r.Success), r => Assert.Equal(TeamLimits.MatchesFull, r.ErrorMessage));
        using var context = _db.CreateContext();
        Assert.Equal(TeamLimits.MaxMatches, context.Matches.Count(m => m.TeamId == _teamId));
    }
}
