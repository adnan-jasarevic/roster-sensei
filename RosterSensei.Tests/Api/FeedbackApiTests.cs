using RosterSensei.Application.DTOs;
using RosterSensei.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RosterSensei.Infrastructure.Persistence;
using System.Net;
using System.Net.Http.Json;

namespace RosterSensei.Tests.Api;

// The feedback form: anyone signed in can send, only the admin's verified Steam account can read.
public class FeedbackApiTests : IDisposable
{
    private const string AdminSteamId = "76561198000000001";

    private readonly ApiFactory _api = new(new Dictionary<string, string> { ["Feedback:AdminSteamId"] = AdminSteamId });

    public void Dispose() => _api.Dispose();

    private static async Task LinkSteamAsync(ApiFactory api, string name, string steamId, bool verified)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Users.Where(u => u.UserName == name).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.SteamId, steamId)
            .SetProperty(u => u.SteamVerified, verified));
    }

    private async Task<HttpClient> SignedInAdminAsync()
    {
        var admin = await _api.SignedInClientAsync("admin");
        await LinkSteamAsync(_api, "admin", AdminSteamId, verified: true);
        return admin;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string message, string? page = "/calendar") =>
        client.PostAsJsonAsync("/api/feedback", new SendFeedbackDto { Message = message, Page = page });

    [Fact]
    public async Task Sent_feedback_shows_in_the_admins_inbox_and_can_be_deleted()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var admin = await SignedInAdminAsync();

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(alice, "  The calendar is great  ")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.GetAsync("/api/feedback/admin")).StatusCode);

        var item = Assert.Single((await admin.GetFromJsonAsync<List<FeedbackDto>>("/api/feedback/inbox"))!);
        Assert.Equal("The calendar is great", item.Message);
        Assert.Equal("/calendar", item.Page);
        Assert.Equal("alice", item.Username);

        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/feedback/{item.Id}")).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<List<FeedbackDto>>("/api/feedback/inbox"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/feedback/{item.Id}")).StatusCode);
    }

    [Fact]
    public async Task Everyone_but_the_admin_gets_404_on_the_inbox_and_delete()
    {
        var alice = await _api.SignedInClientAsync("alice");
        (await SendAsync(alice, "Hello")).EnsureSuccessStatusCode();

        // The admin's Steam ID pasted without signing in through Steam doesn't count.
        var bob = await _api.SignedInClientAsync("bob");
        await LinkSteamAsync(_api, "bob", AdminSteamId, verified: false);

        foreach (var client in new[] { alice, bob })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/feedback/admin")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/feedback/inbox")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/feedback/1")).StatusCode);
        }

        using var scope = _api.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Feedback.CountAsync());
    }

    [Fact]
    public async Task Nobody_can_read_feedback_when_no_admin_is_set()
    {
        using var api = new ApiFactory();
        var admin = await api.SignedInClientAsync("admin");
        await LinkSteamAsync(api, "admin", AdminSteamId, verified: true);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/feedback/inbox")).StatusCode);
    }

    [Fact]
    public async Task Empty_or_too_long_messages_are_rejected()
    {
        var alice = await _api.SignedInClientAsync("alice");

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(alice, "   ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(alice, new string('a', FeedbackLimits.MaxMessageLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(alice, "Hi", new string('/', FeedbackLimits.MaxPageLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(alice, new string('a', FeedbackLimits.MaxMessageLength), page: null)).StatusCode);
    }

    [Fact]
    public async Task A_user_can_send_only_so_many_a_day_even_all_at_once()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var bob = await _api.SignedInClientAsync("bob");

        var responses = await Task.WhenAll(Enumerable.Range(0, FeedbackLimits.MaxPerDay + 5).Select(i => SendAsync(alice, $"Idea {i}")));

        Assert.Equal(FeedbackLimits.MaxPerDay, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));

        // Someone else's allowance is their own.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(bob, "Hi")).StatusCode);
    }

    [Fact]
    public async Task Sending_needs_a_sign_in()
    {
        var anonymous = _api.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(anonymous, "Hi")).StatusCode);
    }

    [Fact]
    public async Task The_endpoint_rate_limit_answers_429()
    {
        using var api = new ApiFactory(new Dictionary<string, string>
        {
            ["RateLimiting:Enabled"] = "true",
            ["RateLimiting:Feedback:PermitLimit"] = "2"
        });
        var alice = await api.SignedInClientAsync("alice");

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(alice, "1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(alice, "2")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync(alice, "3")).StatusCode);
    }
}
