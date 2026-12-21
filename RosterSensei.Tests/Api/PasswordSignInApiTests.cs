using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RosterSensei.Application.DTOs;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Tests.Api;

// Signing up and in with a password instead of Steam, the lockout after wrong passwords, changing the
// password, and linking Steam to such an account later.
public class PasswordSignInApiTests : IDisposable
{
    private const string WrongPassword = "not the right one";

    private readonly ApiFactory _api = new(new Dictionary<string, string>
    {
        ["Lockout:MaxFailedAttempts"] = "3",
        ["Lockout:Minutes"] = "15",
    });

    public void Dispose() => _api.Dispose();

    private Task<HttpResponseMessage> RegisterAsync(string username, string? email, string password = ApiFactory.Password) =>
        _api.CreateHttpsClient().PostAsJsonAsync("/api/Auth/register", new RegisterDto { Username = username, Email = email, Password = password });

    private Task<HttpResponseMessage> LogInAsync(string login, string password, HttpClient? client = null) =>
        (client ?? _api.CreateHttpsClient()).PostAsJsonAsync("/api/Auth/login", new LoginDto { Login = login, Password = password });

    private HttpClient WithToken(AuthResponseDto auth)
    {
        var client = _api.CreateHttpsClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return client;
    }

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = _api.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<string?> DetailOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("detail", out var detail) ? detail.GetString()
            : body.RootElement.TryGetProperty("message", out var message) ? message.GetString()
            : null;
    }

    // Starts linking Steam on this signed-in client and returns the reply Steam would send back for steamId.
    private static async Task<CompleteSteamSignInDto> LinkReplyAsync(HttpClient client, string steamId)
    {
        var start = await client.PostAsJsonAsync("/api/Auth/steam/link", new StartSteamSignInDto { ReturnUrl = ApiFactory.Origin + "/account" });
        start.EnsureSuccessStatusCode();
        return ApiFactory.SteamReply((await start.Content.ReadFromJsonAsync<SteamSignInStartedDto>())!, steamId);
    }

    [Fact]
    public async Task Signing_up_signs_in_straight_away_with_the_name_as_display_name()
    {
        var response = await RegisterAsync("  Alice  ", ApiFactory.EmailOf("alice"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rs_refresh="));
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        Assert.Equal("Alice", auth.Username);

        var account = await WithToken(auth).GetFromJsonAsync<AccountDto>("/api/Account");
        Assert.Equal("Alice", account!.DisplayName);
        Assert.Equal(ApiFactory.EmailOf("alice"), account.Email);
        Assert.True(account.HasPassword);
        Assert.Null(account.Steam.SteamId);
        Assert.False(account.Steam.Verified);
    }

    [Fact]
    public async Task The_password_is_stored_only_as_a_hash()
    {
        await RegisterAsync("alice", null);

        var hash = await WithDbAsync(db => db.Users.Select(u => u.PasswordHash).SingleAsync());

        Assert.NotNull(hash);
        Assert.DoesNotContain(ApiFactory.Password, hash);
    }

    [Theory]
    [InlineData("alice")]
    [InlineData("ALICE")]
    [InlineData(" alice ")]
    [InlineData("alice@example.com")]
    [InlineData("Alice@Example.com")]
    public async Task You_sign_in_with_your_name_or_email(string login)
    {
        await RegisterAsync("alice", ApiFactory.EmailOf("alice"));

        var response = await LogInAsync(login, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("alice", (await response.Content.ReadFromJsonAsync<AuthResponseDto>())!.Username);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rs_refresh=") && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_email_is_optional()
    {
        var response = await RegisterAsync("alice", "   ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
        Assert.Null(await WithDbAsync(db => db.Users.Select(u => u.Email).SingleAsync()));
    }

    [Fact]
    public async Task Two_accounts_without_an_email_are_fine()
    {
        Assert.Equal(HttpStatusCode.OK, (await RegisterAsync("alice", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RegisterAsync("bob", null)).StatusCode);
    }

    [Fact]
    public async Task A_wrong_password_or_unknown_name_is_a_401_that_says_neither_which()
    {
        await RegisterAsync("alice", null);

        var wrong = await LogInAsync("alice", WrongPassword);
        var unknown = await LogInAsync("nobody", ApiFactory.Password);

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(await DetailOf(wrong), await DetailOf(unknown));
    }

    [Fact]
    public async Task An_account_made_through_Steam_has_no_password_to_sign_in_with()
    {
        await _api.SignedInClientAsync("alice");

        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
        // And guessing doesn't lock anything.
        Assert.Equal(0, await WithDbAsync(db => db.Users.Select(u => u.AccessFailedCount).SingleAsync()));
    }

    [Fact]
    public async Task A_taken_name_is_a_409_whatever_the_case()
    {
        await _api.SignedInClientAsync("alice");

        var response = await RegisterAsync("ALICE", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("already uses this name", await DetailOf(response));
    }

    [Fact]
    public async Task A_taken_email_is_a_409_whatever_the_case()
    {
        await RegisterAsync("alice", ApiFactory.EmailOf("alice"));

        var response = await RegisterAsync("bob", "ALICE@example.com");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("already an account with this email", await DetailOf(response));
        Assert.Equal(1, await WithDbAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task Sign_ups_with_the_same_email_at_the_same_time_make_one_account()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => RegisterAsync($"bob{i}", ApiFactory.EmailOf("bob"))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await WithDbAsync(db => db.Users.CountAsync()));
    }

    [Theory]
    [InlineData("al", "alice@example.com", ApiFactory.Password)]
    [InlineData("Deleted player", null, ApiFactory.Password)]
    [InlineData("alice", "not an email", ApiFactory.Password)]
    [InlineData("alice", "seed-kaiser@rostersensei.test", ApiFactory.Password)]
    [InlineData("alice", null, "short")]
    [InlineData("alice", null, "")]
    public async Task Sign_ups_that_break_a_rule_are_a_400(string username, string? email, string password)
    {
        var response = await RegisterAsync(username, email, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await WithDbAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task A_long_password_without_digits_or_symbols_is_fine()
    {
        Assert.Equal(HttpStatusCode.OK, (await RegisterAsync("alice", null, "just some lowercase words")).StatusCode);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_lock_the_account_for_a_while()
    {
        await RegisterAsync("alice", null);
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("alice", WrongPassword)).StatusCode);

        var locking = await LogInAsync("alice", WrongPassword);
        var rightPassword = await LogInAsync("alice", ApiFactory.Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, locking.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rightPassword.StatusCode);
        Assert.InRange(rightPassword.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
        Assert.Contains("Too many wrong passwords", await DetailOf(rightPassword));
    }

    [Fact]
    public async Task The_lockout_counts_by_account_whether_you_use_the_name_or_the_email()
    {
        await RegisterAsync("alice", ApiFactory.EmailOf("alice"));

        await LogInAsync("alice", WrongPassword);
        await LogInAsync(ApiFactory.EmailOf("alice"), WrongPassword);
        var third = await LogInAsync("ALICE", WrongPassword);

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Fact]
    public async Task Parallel_wrong_passwords_all_count()
    {
        await RegisterAsync("alice", null);

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => LogInAsync("alice", WrongPassword)));

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.TooManyRequests);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task A_right_password_resets_the_count_of_wrong_ones()
    {
        await RegisterAsync("alice", null);
        for (var round = 0; round < 3; round++)
        {
            await LogInAsync("alice", WrongPassword);
            await LogInAsync("alice", WrongPassword);
            Assert.Equal(HttpStatusCode.OK, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
        }
    }

    [Fact]
    public async Task Changing_the_password_signs_out_everywhere_else_and_keeps_this_device_signed_in()
    {
        var alice = await _api.RegisteredClientAsync("alice");
        var otherDevice = _api.CreateHttpsClient();
        (await LogInAsync("alice", ApiFactory.Password, otherDevice)).EnsureSuccessStatusCode();

        var response = await alice.PostAsJsonAsync("/api/Auth/password", new ChangePasswordDto { CurrentPassword = ApiFactory.Password, NewPassword = "a brand new passphrase" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await WithToken(auth).GetAsync("/api/Account")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await alice.PostAsync("/api/Auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.PostAsync("/api/Auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LogInAsync("alice", "a brand new passphrase")).StatusCode);
    }

    [Fact]
    public async Task A_wrong_current_password_is_a_400_and_counts_towards_the_lockout()
    {
        var alice = await _api.RegisteredClientAsync("alice");
        var change = new ChangePasswordDto { CurrentPassword = WrongPassword, NewPassword = "a brand new passphrase" };

        var first = await alice.PostAsJsonAsync("/api/Auth/password", change);
        await alice.PostAsJsonAsync("/api/Auth/password", change);
        var third = await alice.PostAsJsonAsync("/api/Auth/password", change);

        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Contains("current password is wrong", await DetailOf(first));
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task A_new_password_must_follow_the_rules()
    {
        var alice = await _api.RegisteredClientAsync("alice");

        var response = await alice.PostAsJsonAsync("/api/Auth/password", new ChangePasswordDto { CurrentPassword = ApiFactory.Password, NewPassword = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_needs_a_signed_in_user()
    {
        var response = await _api.CreateHttpsClient().PostAsJsonAsync("/api/Auth/password", new ChangePasswordDto { CurrentPassword = ApiFactory.Password, NewPassword = "a brand new passphrase" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_Steam_account_can_be_linked_and_then_used_to_sign_in()
    {
        var alice = await _api.RegisteredClientAsync("alice");
        var steamId = ApiFactory.SteamIdOf("alice-steam");
        _api.SteamNames.Profiles[steamId] = new RosterSensei.Application.Interfaces.SteamProfile("aliceOnSteam", "https://avatars.steamstatic.com/a_full.jpg");

        var response = await alice.PostAsJsonAsync("/api/Auth/steam/link/complete", await LinkReplyAsync(alice, steamId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var account = (await response.Content.ReadFromJsonAsync<AccountDto>())!;
        Assert.Equal("alice", account.DisplayName);
        Assert.Equal(steamId, account.Steam.SteamId);
        Assert.True(account.Steam.Verified);
        Assert.Equal("aliceOnSteam", account.Steam.PersonaName);
        Assert.NotNull(account.Steam.AvatarUrl);

        var viaSteam = await ApiFactory.SignInThroughSteamAsync(_api.CreateHttpsClient(), steamId);
        Assert.Equal("alice", viaSteam.Username);
        Assert.Equal(1, await WithDbAsync(db => db.Users.CountAsync()));
        Assert.Equal(HttpStatusCode.OK, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task A_Steam_account_with_its_own_Roster_Sensei_account_cannot_be_linked()
    {
        await _api.SignedInClientAsync("bob");
        var alice = await _api.RegisteredClientAsync("alice");

        var response = await alice.PostAsJsonAsync("/api/Auth/steam/link/complete", await LinkReplyAsync(alice, ApiFactory.SteamIdOf("bob")));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("already has its own Roster Sensei account", await DetailOf(response));
        Assert.Null((await alice.GetFromJsonAsync<AccountDto>("/api/Account"))!.Steam.SteamId);
    }

    [Fact]
    public async Task A_second_Steam_account_cannot_replace_the_linked_one()
    {
        var alice = await _api.RegisteredClientAsync("alice");
        (await alice.PostAsJsonAsync("/api/Auth/steam/link/complete", await LinkReplyAsync(alice, ApiFactory.SteamIdOf("one")))).EnsureSuccessStatusCode();

        var response = await alice.PostAsJsonAsync("/api/Auth/steam/link/complete", await LinkReplyAsync(alice, ApiFactory.SteamIdOf("two")));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ApiFactory.SteamIdOf("one"), (await alice.GetFromJsonAsync<AccountDto>("/api/Account"))!.Steam.SteamId);
    }

    [Fact]
    public async Task A_reply_to_a_Steam_sign_in_cannot_be_used_to_link()
    {
        var alice = await _api.RegisteredClientAsync("alice");

        var signInReply = await ApiFactory.SteamReplyAsync(alice, ApiFactory.SteamIdOf("mallory"));
        var response = await alice.PostAsJsonAsync("/api/Auth/steam/link/complete", signInReply);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await alice.GetFromJsonAsync<AccountDto>("/api/Account"))!.Steam.SteamId);
    }

    [Fact]
    public async Task A_link_started_by_one_user_cannot_be_finished_by_another()
    {
        var alice = await _api.RegisteredClientAsync("alice");
        var bob = await _api.RegisteredClientAsync("bob");
        var reply = await LinkReplyAsync(alice, ApiFactory.SteamIdOf("alice-steam"));

        // Bob's request carries Alice's browser cookie too, as if he were on her device with his own token.
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/steam/link/complete") { Content = JsonContent.Create(reply) };
        request.Headers.Authorization = bob.DefaultRequestHeaders.Authorization;
        var response = await alice.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await bob.GetFromJsonAsync<AccountDto>("/api/Account"))!.Steam.SteamId);
    }

    [Fact]
    public async Task Linking_needs_a_signed_in_user()
    {
        var response = await _api.CreateHttpsClient().PostAsJsonAsync("/api/Auth/steam/link", new StartSteamSignInDto { ReturnUrl = ApiFactory.Origin + "/account" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Another_site_cannot_sign_in_with_a_password()
    {
        await RegisterAsync("alice", null);
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/login")
        {
            Content = JsonContent.Create(new LoginDto { Login = "alice", Password = ApiFactory.Password })
        };
        request.Headers.Add("Origin", "https://evil.example");

        var response = await _api.CreateHttpsClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task The_data_download_has_the_email_and_whether_there_is_a_password_but_never_the_password()
    {
        var alice = await _api.RegisteredClientAsync("alice");

        var body = await alice.GetStringAsync("/api/account/data");
        var export = JsonSerializer.Deserialize<AccountDataExportDto>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(ApiFactory.EmailOf("alice"), export.Account.Email);
        Assert.True(export.Account.HasPassword);
        Assert.DoesNotContain(ApiFactory.Password, body);
        Assert.DoesNotContain(await WithDbAsync(db => db.Users.Select(u => u.PasswordHash!).SingleAsync()), body);
    }

    [Fact]
    public async Task A_deleted_account_cannot_sign_in_and_its_name_and_email_are_free_again()
    {
        var alice = await _api.RegisteredClientAsync("alice");

        (await alice.DeleteAsync("/api/account")).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync(ApiFactory.EmailOf("alice"), ApiFactory.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RegisterAsync("alice", ApiFactory.EmailOf("alice"))).StatusCode);
    }

    [Fact]
    public async Task Signing_out_everywhere_ends_password_sessions_too()
    {
        var alice = await _api.RegisteredClientAsync("alice");
        var otherDevice = _api.CreateHttpsClient();
        (await LogInAsync("alice", ApiFactory.Password, otherDevice)).EnsureSuccessStatusCode();

        (await alice.PostAsync("/api/Auth/logout-everywhere", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.PostAsync("/api/Auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task A_player_without_Steam_can_join_a_team_with_an_invite_link_and_shows_on_the_roster()
    {
        var owner = await _api.SignedInClientAsync("owner");
        var team = await (await owner.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Sensei Five" })).Content.ReadFromJsonAsync<TeamDto>();
        var alice = await _api.RegisteredClientAsync("alice", withEmail: false);

        await ApiFactory.JoinTeamAsync(owner, alice, team!.Id);

        var members = await owner.GetFromJsonAsync<List<TeamMemberDto>>($"/api/Teams/{team.Id}/members");
        var member = Assert.Single(members!, m => m.Username == "alice");
        Assert.Null(member.SteamId);
    }
}
