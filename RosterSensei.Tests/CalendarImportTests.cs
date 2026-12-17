using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Validators;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

public class CalendarImportTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _officer;
    private readonly string _coach;
    private readonly string _player;
    private readonly int _teamId;

    // Whole seconds, so times read back unchanged on Postgres.
    private static readonly DateTime Base = new(2025, 3, 3, 18, 0, 0, DateTimeKind.Utc);

    public CalendarImportTests()
    {
        _owner = _db.AddUser("owner");
        _officer = _db.AddUser("officer");
        _coach = _db.AddUser("coach");
        _player = _db.AddUser("player");
        _teamId = _db.AddTeam(_owner, (_officer, TeamRole.Officer), (_coach, TeamRole.Coach), (_player, TeamRole.Player));
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Imported_events_are_saved_under_a_new_Imported_type()
    {
        var result = await _db.CalendarImportService().ImportAsync(_officer, _teamId, Batch(
            Event("abc@google.com", "Pracc vs Tokyo", Base),
            Event("def@google.com", "", Base.AddDays(1), "Bring the new smokes")));

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(2, result.Data!.Added);
        Assert.Equal(0, result.Data.AlreadyThere);
        Assert.Equal("Imported", result.Data.EventTypeName);
        Assert.Equal(_db.TypeId(_teamId, EventTypePreset.Imported), result.Data.EventTypeId);

        var events = await Events();
        Assert.Equal(["Pracc vs Tokyo", ""], events.Select(e => e.Title));
        Assert.All(events, e => Assert.Equal(result.Data.EventTypeId, e.EventTypeId));
        Assert.Equal("Bring the new smokes", events[1].Description);
        Assert.Equal(Base, events[0].StartTime);
        Assert.Equal(Base.AddHours(2), events[0].EndTime);
    }

    [Fact]
    public async Task Importing_the_same_file_again_adds_nothing_twice()
    {
        var batch = Batch(Event("a", "One", Base), Event("b", "Two", Base.AddDays(1)));
        await _db.CalendarImportService().ImportAsync(_owner, _teamId, batch);

        var again = await _db.CalendarImportService().ImportAsync(_owner, _teamId,
            Batch(Event("a", "One", Base), Event("b", "Two", Base.AddDays(1)), Event("c", "Three", Base.AddDays(2))));

        Assert.True(again.Success, again.ErrorMessage);
        Assert.Equal(1, again.Data!.Added);
        Assert.Equal(2, again.Data.AlreadyThere);
        Assert.Equal(["One", "Two", "Three"], (await Events()).Select(e => e.Title));
    }

    [Fact]
    public async Task The_same_event_twice_in_one_batch_is_saved_once()
    {
        var result = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base), Event("a", "One", Base)));

        Assert.Equal(1, result.Data!.Added);
        Assert.Single(await Events());
    }

    [Fact]
    public async Task Every_occurrence_of_a_repeating_event_is_its_own_event()
    {
        // The browser sends each occurrence with its own id: the UID plus that occurrence's start.
        var result = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(
            Event("weekly@google.com|2025-03-03T18:00:00Z", "Pracc", Base),
            Event("weekly@google.com|2025-03-10T18:00:00Z", "Pracc", Base.AddDays(7))));

        Assert.Equal(2, result.Data!.Added);
    }

    [Fact]
    public async Task Coaches_can_import_and_players_cannot()
    {
        Assert.True((await _db.CalendarImportService().ImportAsync(_coach, _teamId, Batch(Event("a", "One", Base)))).Success);

        var denied = await _db.CalendarImportService().ImportAsync(_player, _teamId, Batch(Event("b", "Two", Base)));
        Assert.Equal(ErrorType.Forbidden, denied.ErrorType);

        var outsider = _db.AddUser("outsider");
        Assert.Equal(ErrorType.Forbidden, (await _db.CalendarImportService().ImportAsync(outsider, _teamId, Batch(Event("c", "Three", Base)))).ErrorType);
        Assert.Single(await Events());
    }

    [Fact]
    public async Task A_manager_demoted_just_before_saving_imports_nothing()
    {
        // The first manager write makes the Imported type; the demotion lands right before it.
        _db.BeforeNextManagerWrite = () => _db.SetRole(_teamId, _officer, TeamRole.Player);

        var result = await _db.CalendarImportService().ImportAsync(_officer, _teamId, Batch(Event("a", "One", Base)));

        Assert.Equal(ErrorType.Forbidden, result.ErrorType);
        Assert.Empty(await Events());
    }

    [Fact]
    public async Task A_renamed_Imported_type_is_still_used()
    {
        await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base)));
        var typeId = _db.TypeId(_teamId, EventTypePreset.Imported);
        await _db.EventTypeService().UpdateAsync(_owner, _teamId, typeId, new SaveTeamEventTypeDto { Name = "Old Google calendar", Color = "#123456" });

        var result = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("b", "Two", Base)));

        Assert.Equal(typeId, result.Data!.EventTypeId);
        Assert.Equal("Old Google calendar", result.Data.EventTypeName);
    }

    [Fact]
    public async Task A_removed_Imported_type_comes_back_and_moved_events_are_not_copied_again()
    {
        await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base)));
        await _db.EventTypeService().DeleteAsync(_owner, _teamId, _db.TypeId(_teamId, EventTypePreset.Imported));

        var result = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base), Event("b", "Two", Base)));

        Assert.Equal(1, result.Data!.Added);
        Assert.Equal(1, result.Data.AlreadyThere);
        var events = await Events();
        Assert.Equal(_db.TypeId(_teamId, EventTypePreset.Other), events.Single(e => e.Title == "One").EventTypeId);
        Assert.Equal(_db.TypeId(_teamId, EventTypePreset.Imported), events.Single(e => e.Title == "Two").EventTypeId);
    }

    [Fact]
    public async Task A_custom_type_already_called_Imported_is_used()
    {
        var custom = await _db.EventTypeService().CreateCustomAsync(_owner, _teamId, new SaveTeamEventTypeDto { Name = "imported", Color = "#123456" });

        var result = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base)));

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(custom.Data!.Id, result.Data!.EventTypeId);
    }

    [Fact]
    public async Task A_team_with_no_room_for_another_type_gets_its_events_under_Other()
    {
        using (var context = _db.CreateContext())
        {
            var count = context.TeamEventTypes.Count(t => t.TeamId == _teamId);
            for (var i = count; i < TeamLimits.MaxEventTypes; i++)
                context.TeamEventTypes.Add(new TeamEventType { TeamId = _teamId, Name = $"Custom {i}", Color = "#123456" });
            context.SaveChanges();
        }

        var result = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base)));

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(_db.TypeId(_teamId, EventTypePreset.Other), result.Data!.EventTypeId);
        Assert.Equal("Other", result.Data.EventTypeName);
    }

    [Fact]
    public async Task A_batch_that_would_pass_the_event_limit_is_refused_whole()
    {
        using (var context = _db.CreateContext())
        {
            var typeId = _db.TypeId(_teamId, EventTypePreset.Pracc);
            context.TeamEvents.AddRange(Enumerable.Range(0, TeamLimits.MaxEvents - 1).Select(i => new TeamEvent
            {
                TeamId = _teamId, EventTypeId = typeId, CreatedByUserId = _owner,
                StartTime = Base.AddHours(i), EndTime = Base.AddHours(i + 1)
            }));
            context.SaveChanges();
        }

        var tooMany = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base), Event("b", "Two", Base)));
        Assert.False(tooMany.Success);
        Assert.Contains("room for 1 more", tooMany.ErrorMessage);

        // Events the team already has don't count against the room left.
        var fits = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base)));
        Assert.True(fits.Success, fits.ErrorMessage);
        var refits = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base)));
        Assert.True(refits.Success, refits.ErrorMessage);
        Assert.Equal(1, refits.Data!.AlreadyThere);
    }

    [Fact]
    public async Task Events_on_an_off_day_are_kept()
    {
        var day = DateOnly.FromDateTime(Base);
        var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        await _db.OffDayService().MarkAsync(_owner, _teamId, day, new SaveTeamOffDayDto { StartTime = start, EndTime = start.AddDays(1) });

        var result = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base)));

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Single(await Events());
    }

    [Fact]
    public async Task The_same_file_imported_at_the_same_moment_is_saved_once()
    {
        // Another manager imports the same events just before this import saves.
        _db.BeforeNextManagerWrite = () =>
        {
            _db.BeforeNextManagerWrite = () =>
                _db.CalendarImportService().ImportAsync(_officer, _teamId, Batch(Event("a", "One", Base))).GetAwaiter().GetResult();
        };

        var result = await _db.CalendarImportService().ImportAsync(_owner, _teamId, Batch(Event("a", "One", Base), Event("b", "Two", Base)));

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(["One", "Two"], (await Events()).Select(e => e.Title).Order());
    }

    [Fact]
    public async Task Imported_is_not_offered_as_a_premade_type_to_add()
    {
        var types = await _db.EventTypeService().GetAsync(_owner, _teamId);
        Assert.DoesNotContain(types.Data!.AvailablePresets, p => p.Preset == nameof(EventTypePreset.Imported));

        var added = await _db.EventTypeService().AddPresetAsync(_owner, _teamId, nameof(EventTypePreset.Imported));
        Assert.Equal(ErrorType.NotFound, added.ErrorType);
    }

    [Fact]
    public void The_validator_holds_imports_to_the_same_limits_as_events_added_by_hand()
    {
        var validator = new ImportCalendarEventsDtoValidator();

        Assert.True(validator.Validate(Batch(Event("a", "One", Base))).IsValid);
        Assert.False(validator.Validate(new ImportCalendarEventsDto()).IsValid);
        Assert.False(validator.Validate(Batch(Enumerable.Range(0, ImportCalendarEventsDtoValidator.MaxEventsPerBatch + 1)
            .Select(i => Event($"e{i}", "x", Base)).ToArray())).IsValid);
        Assert.False(validator.Validate(Batch(Event("", "No id", Base))).IsValid);
        Assert.False(validator.Validate(Batch(Event("a", new string('x', 101), Base))).IsValid);
        Assert.False(validator.Validate(Batch(Event("a", "Backwards", Base) with { EndTime = Base.AddHours(-1) })).IsValid);
        Assert.False(validator.Validate(Batch(Event("a", "Too long", Base) with { EndTime = Base.AddDays(15) })).IsValid);
    }

    [Fact]
    public void Import_keys_are_a_fixed_length_whatever_the_id()
    {
        Assert.Equal(64, Application.Services.CalendarImportService.ImportKeyFor(new string('x', 1000)).Length);
        Assert.NotEqual(
            Application.Services.CalendarImportService.ImportKeyFor("a|2025-03-03T18:00:00Z"),
            Application.Services.CalendarImportService.ImportKeyFor("a|2025-03-10T18:00:00Z"));
    }

    private static ImportCalendarEventsDto Batch(params EventRecord[] events) => new()
    {
        Events = events.Select(e => new ImportedCalendarEventDto
        {
            SourceId = e.SourceId, Title = e.Title, Description = e.Description, StartTime = e.StartTime, EndTime = e.EndTime
        }).ToList()
    };

    private static EventRecord Event(string sourceId, string title, DateTime start, string? description = null) =>
        new(sourceId, title, description, start, start.AddHours(2));

    private sealed record EventRecord(string SourceId, string Title, string? Description, DateTime StartTime, DateTime EndTime);

    private async Task<List<TeamEventDto>> Events() =>
        (await _db.EventService().GetEventsAsync(_owner, _teamId, Base.AddDays(-30), Base.AddDays(300))).Data!;
}
