using System.Net;
using System.Net.Http.Json;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Tests.Api;

// The private calendar link through HTTP: managing it needs a sign-in, fetching the calendar doesn't.
public class CalendarSubscriptionApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task A_calendar_app_can_fetch_the_link_without_signing_in_until_it_is_turned_off()
    {
        var alice = await _api.SignedInClientAsync("alice");
        (await alice.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Alpha Team" })).EnsureSuccessStatusCode();
        Assert.Null((await alice.GetFromJsonAsync<CalendarSubscriptionDto>("/api/account/calendar-link"))!.Token);

        var created = await alice.PostAsync("/api/account/calendar-link", null);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var token = (await created.Content.ReadFromJsonAsync<CalendarSubscriptionDto>())!.Token!;
        Assert.Equal(token, (await alice.GetFromJsonAsync<CalendarSubscriptionDto>("/api/account/calendar-link"))!.Token);

        var calendarApp = _api.CreateHttpsClient();
        var calendar = await calendarApp.GetAsync($"/api/calendar/{token}.ics");
        Assert.Equal(HttpStatusCode.OK, calendar.StatusCode);
        Assert.Equal("text/calendar", calendar.Content.Headers.ContentType!.MediaType);
        Assert.Contains("X-WR-CALNAME:Alpha Team (Roster Sensei)", await calendar.Content.ReadAsStringAsync());
        Assert.True(calendar.Headers.CacheControl!.NoStore);

        Assert.Equal(HttpStatusCode.OK, (await alice.DeleteAsync("/api/account/calendar-link")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await calendarApp.GetAsync($"/api/calendar/{token}.ics")).StatusCode);
    }

    [Fact]
    public async Task Managing_the_link_needs_a_sign_in()
    {
        var anonymous = _api.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/account/calendar-link")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/account/calendar-link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/calendar/not-a-real-link.ics")).StatusCode);
    }
}
