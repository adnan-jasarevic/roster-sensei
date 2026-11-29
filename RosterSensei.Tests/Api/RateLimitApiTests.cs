using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RosterSensei.Application.DTOs;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Services;

namespace RosterSensei.Tests.Api;

// Login and register limits per address, the Steam sign-in limit per account, and the lockout after
// too many wrong passwords. Runs with the real limits instead of the raised ones ApiFactory uses.
public class RateLimitApiTests : IDisposable
{
    private const string AccountPage = "http://localhost:5173/account";

    private readonly ApiFactory _api = new(new Dictionary<string, string>
    {
        ["RateLimits:LoginPerMinute"] = "10",
        ["RateLimits:RegisterPerHour"] = "5",
        ["RateLimits:SteamSignInPerHour"] = "10",
        ["Cors:AllowedOrigins:0"] = "http://localhost:5173"
    });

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
    public async Task The_sixth_registration_in_an_hour_is_refused_with_429()
    {
        var client = _api.CreateClient();
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await RegisterAsync(client, $"user{i}")).StatusCode);

        var response = await RegisterAsync(client, "user5");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Contains("Too many attempts", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_eleventh_login_in_a_minute_is_refused_with_429()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "alice", ApiFactory.Password)).StatusCode);

        var response = await LoginAsync(client, "alice", ApiFactory.Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    // Parallel requests all go through one limiter, so a burst can't slip past the limit.
    [Fact]
    public async Task A_burst_of_parallel_logins_lets_through_only_the_limit()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");

        var responses = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => LoginAsync(client, "alice", ApiFactory.Password)));

        Assert.Equal(10, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(20, responses.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task Steam_sign_ins_are_limited_per_account()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var bob = await _api.SignedInClientAsync("bob");
        var start = new StartSteamSignInDto { ReturnUrl = AccountPage };

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.OK, (await alice.PostAsJsonAsync("/api/Account/steam/sign-in", start)).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await alice.PostAsJsonAsync("/api/Account/steam/sign-in", start)).StatusCode);
        // Same address, different account: bob still has his own allowance.
        Assert.Equal(HttpStatusCode.OK, (await bob.PostAsJsonAsync("/api/Account/steam/sign-in", start)).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_in_a_row_lock_the_account()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");

        for (var i = 0; i < AuthService.MaxFailedLogins - 1; i++)
            Assert.Contains("Invalid email or password", await (await LoginAsync(client, "alice", "Wr0ng!Password")).Content.ReadAsStringAsync());

        var fifth = await LoginAsync(client, "alice", "Wr0ng!Password");
        Assert.Equal(HttpStatusCode.Unauthorized, fifth.StatusCode);
        Assert.Contains("locked", await fifth.Content.ReadAsStringAsync());

        // Even the right password is refused until the lockout ends.
        var right = await LoginAsync(client, "alice", ApiFactory.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
        Assert.Contains("locked", await right.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_account_can_log_in_again_after_the_lockout_ends()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");
        for (var i = 0; i < AuthService.MaxFailedLogins; i++)
            await LoginAsync(client, "alice", "Wr0ng!Password");

        await EndLockoutAsync("alice");

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "alice", ApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task A_successful_login_resets_the_wrong_password_count()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");

        for (var i = 0; i < AuthService.MaxFailedLogins - 1; i++)
            await LoginAsync(client, "alice", "Wr0ng!Password");
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "alice", ApiFactory.Password)).StatusCode);
        for (var i = 0; i < AuthService.MaxFailedLogins - 1; i++)
            await LoginAsync(client, "alice", "Wr0ng!Password");

        // Eight wrong passwords in total, but never five in a row.
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "alice", ApiFactory.Password)).StatusCode);
    }

    // The count is updated in the database in one statement, so parallel guesses can't overwrite each
    // other's count and get more tries than the limit.
    [Fact]
    public async Task Parallel_wrong_passwords_are_all_counted()
    {
        var client = _api.CreateClient();
        await RegisterAsync(client, "alice");

        await Task.WhenAll(Enumerable.Range(0, AuthService.MaxFailedLogins).Select(_ => LoginAsync(client, "alice", "Wr0ng!Password")));

        var right = await LoginAsync(client, "alice", ApiFactory.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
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
