using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace RosterSensei.Tests.Api;

// The notification and availability reminder endpoints through HTTP: routing, permissions and the limit.
public class NotificationApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private async Task<(HttpClient Alice, HttpClient Bob, int TeamId)> TeamOfTwoAsync()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var bob = await _api.SignedInClientAsync("bob");

        var created = await alice.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Alpha Team" });
        created.EnsureSuccessStatusCode();
        var teamId = (await created.Content.ReadFromJsonAsync<TeamDto>())!.Id;

        await ApiFactory.JoinTeamAsync(alice, bob, teamId);

        return (alice, bob, teamId);
    }

    // The Monday of the current UTC week, which every time zone counts as not over yet.
    private static string ThisWeek()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd");
    }

    private static async Task<int> UnreadAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<UnreadNotificationCountDto>("/api/notifications/unread-count"))!.Count;

    [Fact]
    public async Task A_managers_reminder_reaches_the_player_who_can_read_and_dismiss_it()
    {
        var (alice, bob, teamId) = await TeamOfTwoAsync();
        var week = ThisWeek();

        var send = await alice.PostAsJsonAsync($"/api/teams/{teamId}/availability/reminders", new { weekStart = week });
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);
        var sent = await send.Content.ReadFromJsonAsync<AvailabilityRemindersSentDto>();
        Assert.Equal(1, sent!.Reminded);
        Assert.Equal("alice", sent.Status.LastSentBy);
        Assert.NotNull(sent.Status.NextAllowedAt);

        var notification = Assert.Single((await bob.GetFromJsonAsync<List<NotificationDto>>("/api/notifications"))!);
        Assert.Equal("AvailabilityNudge", notification.Type);
        Assert.Equal("Alpha Team", notification.TeamName);
        Assert.Equal(week, notification.Data["weekStart"]);
        Assert.Equal("alice", notification.Data["sentBy"]);
        Assert.Equal(1, await UnreadAsync(bob));
        Assert.Empty((await alice.GetFromJsonAsync<List<NotificationDto>>("/api/notifications"))!);

        Assert.Equal(HttpStatusCode.OK, (await bob.PostAsync($"/api/notifications/{notification.Id}/read", null)).StatusCode);
        Assert.Equal(0, await UnreadAsync(bob));

        // Someone else's notification is a 404.
        Assert.Equal(HttpStatusCode.NotFound, (await alice.DeleteAsync($"/api/notifications/{notification.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bob.DeleteAsync($"/api/notifications/{notification.Id}")).StatusCode);
        Assert.Empty((await bob.GetFromJsonAsync<List<NotificationDto>>("/api/notifications"))!);
    }

    [Fact]
    public async Task A_second_reminder_too_soon_is_a_400_and_players_cant_send_one()
    {
        var (alice, bob, teamId) = await TeamOfTwoAsync();
        var week = ThisWeek();

        (await alice.PostAsJsonAsync($"/api/teams/{teamId}/availability/reminders", new { weekStart = week })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync($"/api/teams/{teamId}/availability/reminders", new { weekStart = week })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.PostAsJsonAsync($"/api/teams/{teamId}/availability/reminders", new { weekStart = week })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.GetAsync($"/api/teams/{teamId}/availability/reminders?weekStart={week}")).StatusCode);

        var status = await alice.GetFromJsonAsync<AvailabilityReminderStatusDto>($"/api/teams/{teamId}/availability/reminders?weekStart={week}");
        Assert.Equal(["alice", "bob"], status!.Missing.Select(m => m.Username));
        Assert.Equal("alice", status.LastSentBy);
        Assert.NotNull(status.NextAllowedAt);
    }

    [Fact]
    public async Task Mark_all_read_clears_the_unread_count()
    {
        var (alice, bob, teamId) = await TeamOfTwoAsync();
        (await alice.PostAsJsonAsync($"/api/teams/{teamId}/availability/reminders", new { weekStart = ThisWeek() })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.OK, (await bob.PostAsync("/api/notifications/read-all", null)).StatusCode);

        Assert.Equal(0, await UnreadAsync(bob));
    }

    [Fact]
    public async Task The_weekly_reminder_pass_is_registered_with_the_api()
    {
        using var scope = _api.Services.CreateScope();

        // Runs by hand here; the background job is switched off in tests.
        await scope.ServiceProvider.GetRequiredService<IAvailabilityReminderService>().SendWeeklyRemindersAsync();
        await scope.ServiceProvider.GetRequiredService<INotificationService>().DeleteOldAsync();
    }

    [Theory]
    [InlineData("/api/notifications")]
    [InlineData("/api/notifications/unread-count")]
    public async Task Notifications_need_a_signed_in_user(string path)
    {
        var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Notification_settings_can_be_read_and_saved_but_not_half_sent()
    {
        var alice = await _api.SignedInClientAsync("alice");

        var defaults = await alice.GetFromJsonAsync<NotificationSettingsDto>("/api/notifications/settings");
        Assert.True(defaults is { AvailabilityReminders: true, NewSchedule: true, ScheduleChanges: true, Results: true, Lineups: true });

        var saved = await alice.PutAsJsonAsync("/api/notifications/settings",
            new { availabilityReminders = false, newSchedule = true, scheduleChanges = true, results = false, lineups = true });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var read = await alice.GetFromJsonAsync<NotificationSettingsDto>("/api/notifications/settings");
        Assert.False(read!.AvailabilityReminders);
        Assert.False(read.Results);
        Assert.True(read.Lineups);

        var partial = await alice.PutAsJsonAsync("/api/notifications/settings", new { results = true });
        Assert.Equal(HttpStatusCode.BadRequest, partial.StatusCode);
        Assert.False((await alice.GetFromJsonAsync<NotificationSettingsDto>("/api/notifications/settings"))!.Results);
    }

    [Fact]
    public async Task A_new_event_reaches_the_other_member_through_the_api()
    {
        var (alice, bob, teamId) = await TeamOfTwoAsync();
        var typeId = (await alice.GetFromJsonAsync<TeamEventTypesDto>($"/api/teams/{teamId}/event-types"))!.Types.First().Id;
        var start = DateTime.UtcNow.Date.AddDays(3).AddHours(18);

        var created = await alice.PostAsJsonAsync($"/api/teams/{teamId}/events",
            new SaveTeamEventDto { Title = "Practice", StartTime = start, EndTime = start.AddHours(2), EventTypeId = typeId });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);

        var notification = Assert.Single((await bob.GetFromJsonAsync<List<NotificationDto>>("/api/notifications"))!);
        Assert.Equal("EventScheduled", notification.Type);
        Assert.Equal("alice", notification.Data["by"]);
        Assert.Empty((await alice.GetFromJsonAsync<List<NotificationDto>>("/api/notifications"))!);
    }
}
