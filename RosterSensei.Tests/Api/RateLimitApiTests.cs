using RosterSensei.Application.DTOs;
using RosterSensei.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
        ["RateLimiting:Login:PermitLimit"] = "3",
        ["RateLimiting:Register:PermitLimit"] = "4",
        ["RateLimiting:Steam:PermitLimit"] = "2",
        ["RateLimiting:Global:PermitLimit"] = "50",
        ["Cors:AllowedOrigins:0"] = "http://localhost:5173",
    });

    public void Dispose() => _api.Dispose();

    private Task<HttpResponseMessage> LogInAsync() =>
        _api.CreateClient().PostAsJsonAsync("/api/Auth/login", new LoginDto { Email = "nobody@example.com", Password = "Wr0ng!Password" });

    [Fact]
    public async Task Too_many_logins_from_one_address_get_429_with_retry_after()
    {
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync()).StatusCode);

        var response = await LogInAsync();

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.InRange(response.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task A_rejected_request_gets_the_same_problem_details_as_other_errors()
    {
        for (var i = 0; i < 3; i++)
            await LogInAsync();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/login") { Content = JsonContent.Create(new LoginDto { Email = "x@example.com", Password = "x" }) };
        request.Headers.Add("X-Correlation-ID", "rate-limit-check");
        var response = await _api.CreateClient().SendAsync(request);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(429, root.GetProperty("status").GetInt32());
        Assert.Equal("Too many requests.", root.GetProperty("title").GetString());
        Assert.StartsWith("Too many attempts. Try again in", root.GetProperty("detail").GetString());
        Assert.Equal("/api/Auth/login", root.GetProperty("instance").GetString());
        Assert.Equal("rate-limit-check", root.GetProperty("correlationId").GetString());
    }

    // Parallel requests all go through one limiter, so a burst can't slip past the limit.
    [Fact]
    public async Task A_burst_of_parallel_logins_lets_through_only_the_limit()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => LogInAsync()));

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));
        Assert.Equal(27, responses.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task Registering_past_the_limit_gets_429()
    {
        var client = _api.CreateClient();
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
            {
                Email = ApiFactory.EmailOf($"user{i}"),
                Username = $"user{i}",
                Password = ApiFactory.Password
            })).StatusCode);
        }

        var response = await client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
        {
            Email = ApiFactory.EmailOf("user4"),
            Username = "user4",
            Password = ApiFactory.Password
        });

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Registering_is_limited_separately_from_logging_in()
    {
        for (var i = 0; i < 3; i++)
            await LogInAsync();

        var register = await _api.CreateClient().PostAsJsonAsync("/api/Auth/register", new RegisterDto
        {
            Email = ApiFactory.EmailOf("alice"),
            Username = "alice",
            Password = ApiFactory.Password
        });

        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
    }

    [Fact]
    public async Task Steam_sign_in_is_limited_per_user()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var bob = await _api.SignedInClientAsync("bob");
        var start = new StartSteamSignInDto { ReturnUrl = "http://localhost:5173/account" };

        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.OK, (await alice.PostAsJsonAsync("/api/Account/steam/sign-in", start)).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await alice.PostAsJsonAsync("/api/Account/steam/sign-in", start)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bob.PostAsJsonAsync("/api/Account/steam/sign-in", start)).StatusCode);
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

// The lockout after too many wrong passwords, with the default 5 tries and rate limits off.
public class LoginLockoutApiTests : IDisposable
{
    private const int MaxFailedLogins = 5;

    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private Task<HttpResponseMessage> RegisterAsync(HttpClient client, string name)
        => client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
        {
            Email = ApiFactory.EmailOf(name),
            Username = name,
            Password = ApiFactory.Password
        });

    private Task<HttpResponseMessage> LoginAsync(HttpClient client, string name, string password)
        => client.PostAsJsonAsync("/api/Auth/login", new LoginDto { Email = ApiFactory.EmailOf(name), Password = password });

    [Fact]
    public async Task Five_wrong_passwords_in_a_row_lock_the_account_for_15_minutes()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");

        for (var i = 0; i < MaxFailedLogins - 1; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, "alice", "Wr0ng!Password")).StatusCode);

        var fifth = await LoginAsync(client, "alice", "Wr0ng!Password");
        Assert.Equal(HttpStatusCode.TooManyRequests, fifth.StatusCode);
        Assert.Contains("locked", await fifth.Content.ReadAsStringAsync());

        // Even the right password is refused until the lockout ends.
        var right = await LoginAsync(client, "alice", ApiFactory.Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, right.StatusCode);
        Assert.InRange(right.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task The_account_can_log_in_again_after_the_lockout_ends()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");
        for (var i = 0; i < MaxFailedLogins; i++)
            await LoginAsync(client, "alice", "Wr0ng!Password");

        await EndLockoutAsync("alice");

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "alice", ApiFactory.Password)).StatusCode);
    }

    // The count is updated in the database in one statement, so parallel guesses can't overwrite each
    // other's count and get more tries than the limit.
    [Fact]
    public async Task Parallel_wrong_passwords_are_all_counted()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");

        await Task.WhenAll(Enumerable.Range(0, MaxFailedLogins).Select(_ => LoginAsync(client, "alice", "Wr0ng!Password")));

        var right = await LoginAsync(client, "alice", ApiFactory.Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, right.StatusCode);
        Assert.Contains("locked", await right.Content.ReadAsStringAsync());
    }

    private async Task EndLockoutAsync(string name)
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var email = ApiFactory.EmailOf(name).ToUpperInvariant();
        var user = await db.Users.SingleAsync(u => u.NormalizedEmail == email);
        user.LockoutEnd = DateTimeOffset.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
    }
}
