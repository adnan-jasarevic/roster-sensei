using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// The weekly availability reminder, a manager's reminder, and the notifications they leave in the bell.
public class AvailabilityReminderTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _owner;
    private readonly string _player;
    private readonly string _filledIn;
    private readonly string _coach;
    private readonly int _teamId;

    // FakeTime starts on Thursday 19 November 2026, 12:00 UTC. The coming week runs Monday 23 to Sunday 29.
    private static readonly DateOnly ThisWeek = new(2026, 11, 16);
    private static readonly DateOnly NextWeek = new(2026, 11, 23);
    private static readonly DateTimeOffset FridayAfternoonUtc = new(2026, 11, 20, 13, 0, 0, TimeSpan.Zero);

    public AvailabilityReminderTests()
    {
        _owner = _db.AddUser("owner");
        _player = _db.AddUser("player");
        _filledIn = _db.AddUser("filledin");
        _coach = _db.AddUser("coach");
        _teamId = _db.AddTeam(_owner, (_player, TeamRole.Player), (_filledIn, TeamRole.Player), (_coach, TeamRole.Coach));
    }

    public void Dispose() => _db.Dispose();

    private static string Evenings() => new string('0', 38) + new string('1', 6) + new string('0', 4);

    private Task SaveWeek(string userId, string timeZone, bool free) =>
        _db.AvailabilityService().SaveWeeklyAsync(userId, new SaveWeeklyAvailabilityDto
        {
            TimeZone = timeZone,
            Weekly = Enumerable.Range(0, 7).Select(d => free && d == 1 ? Evenings() : AvailabilitySlots.EmptyDay).ToList()
        });

    private async Task<List<NotificationDto>> Bell(string userId) => await _db.NotificationService().GetMineAsync(userId);

    [Fact]
    public async Task Nobody_is_reminded_before_friday_noon()
    {
        _db.Time.Now = new DateTimeOffset(2026, 11, 20, 11, 59, 0, TimeSpan.Zero);

        Assert.Equal(0, await _db.ReminderService().SendWeeklyRemindersAsync());
        Assert.Empty(await Bell(_player));
    }

    [Fact]
    public async Task From_friday_noon_players_missing_the_coming_week_are_reminded_once()
    {
        await SaveWeek(_filledIn, "Etc/UTC", free: true);
        _db.Time.Now = FridayAfternoonUtc;

        // The Owner is the Captain, so a player too. The coach and whoever filled in are left out.
        Assert.Equal(2, await _db.ReminderService().SendWeeklyRemindersAsync());

        var reminder = Assert.Single(await Bell(_player));
        Assert.Equal("AvailabilityReminder", reminder.Type);
        Assert.Equal(_teamId, reminder.TeamId);
        Assert.Equal("Team of owner", reminder.TeamName);
        Assert.Equal("2026-11-23", reminder.Data["weekStart"]);
        Assert.Null(reminder.ReadAt);
        Assert.Single(await Bell(_owner));
        Assert.Empty(await Bell(_coach));
        Assert.Empty(await Bell(_filledIn));

        // Later passes, after a restart or on another instance, find it already sent.
        _db.Time.Advance(TimeSpan.FromHours(30));
        Assert.Equal(0, await _db.ReminderService().SendWeeklyRemindersAsync());
        Assert.Single(await Bell(_player));
    }

    [Fact]
    public async Task The_same_reminder_key_can_only_be_stored_once()
    {
        Notification Reminder() => new()
        {
            UserId = _player,
            TeamId = _teamId,
            Type = NotificationType.AvailabilityReminder,
            Key = AvailabilityReminders.WeeklyKey(_teamId, NextWeek)
        };

        Assert.True(await new NotificationRepository(_db.CreateContext()).AddOnceAsync(Reminder()));
        Assert.False(await new NotificationRepository(_db.CreateContext()).AddOnceAsync(Reminder()));
        Assert.Single(await Bell(_player));
    }

    [Fact]
    public async Task A_changed_day_in_the_coming_week_counts_as_filled_in_even_when_busy()
    {
        await _db.AvailabilityService().SaveOverrideAsync(_player, new DateOnly(2026, 11, 25), new SaveAvailabilityOverrideDto { TimeZone = "Etc/UTC", Slots = AvailabilitySlots.EmptyDay });
        // A changed day in another week doesn't.
        await _db.AvailabilityService().SaveOverrideAsync(_owner, new DateOnly(2026, 11, 30), new SaveAvailabilityOverrideDto { TimeZone = "Etc/UTC", Slots = Evenings() });
        _db.Time.Now = FridayAfternoonUtc;

        await _db.ReminderService().SendWeeklyRemindersAsync();

        Assert.Empty(await Bell(_player));
        Assert.Single(await Bell(_owner));
    }

    [Fact]
    public async Task Friday_noon_is_in_each_players_own_time_zone()
    {
        await SaveWeek(_player, "Pacific/Auckland", free: false);
        await SaveWeek(_owner, "America/Los_Angeles", free: false);
        await SaveWeek(_filledIn, "Etc/UTC", free: true);

        // 01:00 UTC on Friday is 14:00 in Auckland but still Thursday in Los Angeles.
        _db.Time.Now = new DateTimeOffset(2026, 11, 20, 1, 0, 0, TimeSpan.Zero);
        Assert.Equal(1, await _db.ReminderService().SendWeeklyRemindersAsync());
        Assert.Equal("2026-11-23", Assert.Single(await Bell(_player)).Data["weekStart"]);
        Assert.Empty(await Bell(_owner));

        // 20:00 UTC on Friday is noon in Los Angeles.
        _db.Time.Now = new DateTimeOffset(2026, 11, 20, 20, 0, 0, TimeSpan.Zero);
        Assert.Equal(1, await _db.ReminderService().SendWeeklyRemindersAsync());
        Assert.Single(await Bell(_owner));
    }

    [Fact]
    public async Task A_dismissed_reminder_is_not_sent_again()
    {
        _db.Time.Now = FridayAfternoonUtc;
        await _db.ReminderService().SendWeeklyRemindersAsync();
        var reminder = Assert.Single(await Bell(_player));

        Assert.True((await _db.NotificationService().DismissAsync(_player, reminder.Id)).Success);
        await _db.ReminderService().SendWeeklyRemindersAsync();

        Assert.Empty(await Bell(_player));
    }

    [Fact]
    public async Task Reading_and_dismissing_work_only_on_your_own_notifications()
    {
        _db.Time.Now = FridayAfternoonUtc;
        await _db.ReminderService().SendWeeklyRemindersAsync();
        var reminder = Assert.Single(await Bell(_player));
        var notifications = _db.NotificationService();

        Assert.Equal(1, (await notifications.GetUnreadCountAsync(_player)).Count);
        Assert.Equal(ErrorType.NotFound, (await notifications.MarkReadAsync(_owner, reminder.Id)).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await notifications.DismissAsync(_owner, reminder.Id)).ErrorType);

        Assert.True((await notifications.MarkReadAsync(_player, reminder.Id)).Success);
        // Twice is not an error.
        Assert.True((await notifications.MarkReadAsync(_player, reminder.Id)).Success);
        Assert.Equal(0, (await notifications.GetUnreadCountAsync(_player)).Count);
        Assert.NotNull(Assert.Single(await Bell(_player)).ReadAt);

        await notifications.MarkAllReadAsync(_owner);
        Assert.Equal(0, (await notifications.GetUnreadCountAsync(_owner)).Count);

        Assert.True((await notifications.DismissAsync(_player, reminder.Id)).Success);
        Assert.Equal(ErrorType.NotFound, (await notifications.DismissAsync(_player, reminder.Id)).ErrorType);
    }

    [Fact]
    public async Task Notifications_about_a_team_you_left_are_hidden()
    {
        _db.Time.Now = FridayAfternoonUtc;
        await _db.ReminderService().SendWeeklyRemindersAsync();

        Assert.True((await _db.TeamService().LeaveTeamAsync(_teamId, _player)).Success);

        Assert.Empty(await Bell(_player));
        Assert.Equal(0, (await _db.NotificationService().GetUnreadCountAsync(_player)).Count);
    }

    [Fact]
    public async Task Old_notifications_are_cleaned_up()
    {
        _db.Time.Now = FridayAfternoonUtc;
        await _db.ReminderService().SendWeeklyRemindersAsync();
        var read = Assert.Single(await Bell(_player));
        await _db.NotificationService().MarkReadAsync(_player, read.Id);

        _db.Time.Advance(TimeSpan.FromDays(31));
        Assert.Equal(1, await _db.NotificationService().DeleteOldAsync());
        Assert.Empty(await Bell(_player));
        // Unread ones stay longer.
        Assert.Single(await Bell(_owner));

        _db.Time.Advance(TimeSpan.FromDays(60));
        await _db.NotificationService().DeleteOldAsync();
        Assert.Empty(await Bell(_owner));
    }

    [Fact]
    public async Task Only_managers_can_remind_players()
    {
        var reminders = _db.ReminderService();

        Assert.Equal(ErrorType.Forbidden, (await reminders.RemindAsync(_player, _teamId, ThisWeek)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await reminders.GetStatusAsync(_player, _teamId, ThisWeek)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await reminders.GetStatusAsync(_db.AddUser("outsider"), _teamId, ThisWeek)).ErrorType);
        // Coaches manage the team, so they can.
        Assert.True((await reminders.RemindAsync(_coach, _teamId, ThisWeek)).Success);
    }

    [Fact]
    public async Task A_manager_reminds_the_players_missing_the_week_but_not_themselves()
    {
        await SaveWeek(_filledIn, "Etc/UTC", free: true);

        var status = await _db.ReminderService().GetStatusAsync(_owner, _teamId, NextWeek);
        Assert.Equal(["owner", "player"], status.Data!.Missing.Select(m => m.Username));
        Assert.Null(status.Data.LastSentAt);

        var sent = await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek);

        Assert.True(sent.Success, sent.ErrorMessage);
        Assert.Equal(1, sent.Data!.Reminded);
        Assert.Equal(_db.Time.Now.UtcDateTime, sent.Data.Status.LastSentAt);
        Assert.Equal("owner", sent.Data.Status.LastSentBy);
        Assert.Equal(_db.Time.Now.UtcDateTime.AddHours(12), sent.Data.Status.NextAllowedAt);

        var nudge = Assert.Single(await Bell(_player));
        Assert.Equal("AvailabilityNudge", nudge.Type);
        Assert.Equal("owner", nudge.Data["sentBy"]);
        Assert.Equal("2026-11-23", nudge.Data["weekStart"]);
        Assert.Empty(await Bell(_owner));
        Assert.Empty(await Bell(_coach));
    }

    [Fact]
    public async Task A_week_can_be_reminded_once_every_12_hours_and_a_second_one_replaces_the_first()
    {
        Assert.True((await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek)).Success);
        var first = Assert.Single(await Bell(_player));
        await _db.NotificationService().MarkReadAsync(_player, first.Id);

        _db.Time.Advance(TimeSpan.FromHours(11));
        var tooSoon = await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek);
        Assert.False(tooSoon.Success);
        Assert.Equal(ErrorType.Validation, tooSoon.ErrorType);
        // Another week isn't affected.
        Assert.True((await _db.ReminderService().RemindAsync(_owner, _teamId, ThisWeek)).Success);

        _db.Time.Advance(TimeSpan.FromHours(1));
        Assert.True((await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek)).Success);

        var bell = await Bell(_player);
        Assert.Equal(2, bell.Count);
        var renewed = Assert.Single(bell, n => n.Data["weekStart"] == "2026-11-23");
        Assert.Equal(first.Id, renewed.Id);
        Assert.Null(renewed.ReadAt);
        Assert.Equal(_db.Time.Now.UtcDateTime, renewed.CreatedAt);
    }

    [Fact]
    public async Task Nothing_is_sent_when_every_other_player_has_filled_in()
    {
        await SaveWeek(_player, "Etc/UTC", free: true);
        await SaveWeek(_filledIn, "Etc/UTC", free: true);

        var result = await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek);

        Assert.False(result.Success);
        // The limit isn't used up by a reminder that sent nothing.
        Assert.Null((await _db.ReminderService().GetStatusAsync(_owner, _teamId, NextWeek)).Data!.LastSentAt);
    }

    [Theory]
    [InlineData("2026-11-24")] // a Tuesday
    [InlineData("2026-11-02")] // a week that is over
    [InlineData("2028-01-03")] // too far ahead
    public async Task The_week_must_be_a_monday_that_is_not_over_or_too_far_ahead(string week)
    {
        var result = await _db.ReminderService().RemindAsync(_owner, _teamId, DateOnly.Parse(week));

        Assert.Equal(ErrorType.Validation, result.ErrorType);
    }

    [Fact]
    public async Task The_weekly_reminder_skips_players_a_manager_already_reminded_about_that_week()
    {
        await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek);
        _db.Time.Now = FridayAfternoonUtc;

        await _db.ReminderService().SendWeeklyRemindersAsync();

        Assert.Equal("AvailabilityNudge", Assert.Single(await Bell(_player)).Type);
        // The manager reminded others, not themselves, so they still get the weekly one.
        Assert.Equal("AvailabilityReminder", Assert.Single(await Bell(_owner)).Type);
    }

    [Fact]
    public async Task Deleting_the_team_takes_its_notifications_with_it()
    {
        _db.Time.Now = FridayAfternoonUtc;
        await _db.ReminderService().SendWeeklyRemindersAsync();
        await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek);

        Assert.True((await _db.TeamService().DeleteTeamAsync(_teamId, _owner)).Success);

        using var context = _db.CreateContext();
        Assert.Empty(context.Notifications);
        Assert.Empty(context.AvailabilityNudges);
    }

    [Fact]
    public async Task A_manager_who_is_the_only_one_missing_has_nobody_to_remind()
    {
        await SaveWeek(_player, "Etc/UTC", free: true);
        await SaveWeek(_filledIn, "Etc/UTC", free: true);

        var status = (await _db.ReminderService().GetStatusAsync(_owner, _teamId, NextWeek)).Data!;
        Assert.Equal((_owner, 0), (Assert.Single(status.Missing).UserId, status.OthersMissing));
        // Someone else can still remind them.
        Assert.Equal(1, (await _db.ReminderService().GetStatusAsync(_coach, _teamId, NextWeek)).Data!.OthersMissing);

        var result = await _db.ReminderService().RemindAsync(_owner, _teamId, NextWeek);
        Assert.Equal("You're the only player who hasn't filled in this week.", result.ErrorMessage);
    }
}
