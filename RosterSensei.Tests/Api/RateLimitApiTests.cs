using RosterSensei.Application.DTOs;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace RosterSensei.Tests.Api;

// Rate limits are off in the other API tests; here they're on with small limits.
public class RateLimitApiTests : IDisposable
{
    private readonly ApiFactory _api = new(new Dictionary<string, string>
    {
        ["RateLimiting:Enabled"] = "true",
        ["RateLimiting:SignIn:PermitLimit"] = "3",
        ["RateLimiting:Invites:PermitLimit"] = "2",
        ["RateLimiting:Global:PermitLimit"] = "50",
    });

    public void Dispose() => _api.Dispose();

    // A start that validation refuses; the limit counts it all the same.
    private Task<HttpResponseMessage> StartSignInAsync() =>
        _api.CreateHttpsClient().PostAsJsonAsync("/api/Auth/steam", new StartSteamSignInDto { ReturnUrl = "" });

    [Fact]
    public async Task Too_many_sign_ins_from_one_address_get_429_with_retry_after()
    {
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await StartSignInAsync()).StatusCode);

        var response = await StartSignInAsync();

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.InRange(response.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(600));
    }

    [Fact]
    public async Task Starting_and_finishing_a_sign_in_share_one_count()
    {
        for (var i = 0; i < 3; i++)
            await StartSignInAsync();

        var complete = await _api.CreateHttpsClient().PostAsJsonAsync("/api/Auth/steam/complete", new CompleteSteamSignInDto
        {
            Parameters = new Dictionary<string, string> { ["openid.mode"] = "id_res" }
        });

        Assert.Equal(HttpStatusCode.TooManyRequests, complete.StatusCode);
    }

    [Fact]
    public async Task A_rejected_request_gets_the_same_problem_details_as_other_errors()
    {
        for (var i = 0; i < 3; i++)
            await StartSignInAsync();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/steam") { Content = JsonContent.Create(new StartSteamSignInDto { ReturnUrl = "" }) };
        request.Headers.Add("X-Correlation-ID", "rate-limit-check");
        var response = await _api.CreateHttpsClient().SendAsync(request);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(429, root.GetProperty("status").GetInt32());
        Assert.Equal("Too many requests.", root.GetProperty("title").GetString());
        Assert.StartsWith("Too many attempts. Try again in", root.GetProperty("detail").GetString());
        Assert.Equal("/api/Auth/steam", root.GetProperty("instance").GetString());
        Assert.Equal("rate-limit-check", root.GetProperty("correlationId").GetString());
    }

    // Parallel requests all go through one limiter, so a burst can't slip past the limit.
    [Fact]
    public async Task A_burst_of_parallel_sign_ins_lets_through_only_the_limit()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => StartSignInAsync()));

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        Assert.Equal(27, responses.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task Invite_links_are_limited_per_user()
    {
        using var api = new ApiFactory(new Dictionary<string, string>
        {
            ["RateLimiting:Enabled"] = "true",
            ["RateLimiting:Invites:PermitLimit"] = "2",
            ["RateLimiting:Global:PermitLimit"] = "100",
        });
        var alice = await api.SignedInClientAsync("alice");
        var bob = await api.SignedInClientAsync("bob");

        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/api/Teams/join/" + new string('A', 43))).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await alice.GetAsync("/api/Teams/join/" + new string('A', 43))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync("/api/Teams/join/" + new string('A', 43))).StatusCode);
    }

    [Fact]
    public async Task Health_checks_are_never_limited()
    {
        var client = _api.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => client.GetAsync("/health")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }

    [Fact]
    public async Task Everything_else_has_a_ceiling_per_address()
    {
        var client = _api.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => client.GetAsync("/api/Teams/my-teams")));

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.TooManyRequests);
    }
}
