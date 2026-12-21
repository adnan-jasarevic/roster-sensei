using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Identity;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests.Api;

// Signing in through Steam. PasswordSignInApiTests covers the other way in. Steam's own check is faked (it trusts the claimed ID);
// SteamOpenIdVerifierTests covers the real one.
public class SteamSignInApiTests : IDisposable
{
    private const string SteamId64 = "76561197960287930";
    private const string OtherSteamId64 = "76561198099999999";

    // Starts at the real time, since the access tokens it signs are checked against the real clock.
    private readonly FakeTime _time = new() { Now = DateTimeOffset.UtcNow };
    private readonly ApiFactory _api;

    public SteamSignInApiTests()
    {
        _api = new ApiFactory(configureServices: services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(_time);
        });
    }

    public void Dispose() => _api.Dispose();

    private Task<HttpResponseMessage> CompleteAsync(HttpClient client, CompleteSteamSignInDto reply) =>
        client.PostAsJsonAsync("/api/Auth/steam/complete", reply);

    private static CompleteSteamSignInDto WithParameter(CompleteSteamSignInDto reply, string key, string value) => new()
    {
        Parameters = new Dictionary<string, string>(reply.Parameters) { [key] = value }
    };

    private async Task<AccountDto> AccountOfAsync(AuthResponseDto session)
    {
        var client = _api.CreateHttpsClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        return (await client.GetFromJsonAsync<AccountDto>("/api/Account"))!;
    }

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = _api.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<int> UserCountAsync() => WithDbAsync(db => db.Users.CountAsync());

    private Task<int> UsedSignInsAsync() => WithDbAsync(db => db.UsedSteamSignIns.CountAsync());

    [Fact]
    public async Task The_first_sign_in_makes_an_account_named_after_the_Steam_name()
    {
        _api.SteamNames.Profiles[SteamId64] = new SteamProfile("gaben", "https://avatars.steamstatic.com/a_medium.jpg");

        var session = await ApiFactory.SignInThroughSteamAsync(_api.CreateHttpsClient(), SteamId64);

        Assert.Equal("gaben", session.Username);
        var account = await AccountOfAsync(session);
        Assert.Equal("gaben", account.DisplayName);
        Assert.Equal(SteamId64, account.Steam.SteamId);
        Assert.True(account.Steam.Verified);
        Assert.Equal("gaben", account.Steam.PersonaName);
        Assert.Equal("https://avatars.steamstatic.com/a_medium.jpg", account.Steam.AvatarUrl);
        Assert.Equal($"https://steamcommunity.com/profiles/{SteamId64}", account.Steam.ProfileUrl);

        // An account made through Steam has no email or password.
        var user = await WithDbAsync(db => db.Users.SingleAsync());
        Assert.Null(user.Email);
        Assert.Null(user.PasswordHash);
    }

    [Fact]
    public async Task Signing_in_again_opens_the_same_account()
    {
        var first = _api.CreateHttpsClient();
        var session = await ApiFactory.SignInThroughSteamAsync(first, SteamId64);
        first.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        (await first.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Sensei Five" })).EnsureSuccessStatusCode();

        var second = _api.CreateHttpsClient();
        var again = await ApiFactory.SignInThroughSteamAsync(second, SteamId64);
        second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", again.Token);

        var teams = await second.GetFromJsonAsync<List<TeamDto>>("/api/Teams/my-teams");
        Assert.Equal("Sensei Five", Assert.Single(teams!).Name);
        Assert.Equal(1, await UserCountAsync());
    }

    [Fact]
    public async Task A_taken_name_gets_a_number()
    {
        _api.SteamNames.Profiles[SteamId64] = new SteamProfile("gaben", null);
        _api.SteamNames.Profiles[OtherSteamId64] = new SteamProfile("GABEN", null);
        await ApiFactory.SignInThroughSteamAsync(_api.CreateHttpsClient(), SteamId64);

        var session = await ApiFactory.SignInThroughSteamAsync(_api.CreateHttpsClient(), OtherSteamId64);

        Assert.Equal("GABEN 2", session.Username);
    }

    [Fact]
    public async Task When_Steam_has_no_name_the_account_starts_as_Player_and_the_refresh_picks_it_up_soon()
    {
        var session = await ApiFactory.SignInThroughSteamAsync(_api.CreateHttpsClient(), SteamId64);

        Assert.Equal("Player", session.Username);
        var due = await WithDbAsync(db => db.Users.Select(u => u.SteamProfileRefreshDueAt).SingleAsync());
        // Postgres keeps microseconds, so compare to the millisecond.
        Assert.NotNull(due);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, due.Value, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task A_Steam_name_with_odd_characters_is_cleaned_up()
    {
        _api.SteamNames.Profiles[SteamId64] = new SteamProfile("  ​kenny\tS  ", null);

        var session = await ApiFactory.SignInThroughSteamAsync(_api.CreateHttpsClient(), SteamId64);

        Assert.Equal("kenny S", session.Username);
    }

    [Fact]
    public async Task Signing_in_sets_the_refresh_cookie()
    {
        var client = _api.CreateHttpsClient();
        await ApiFactory.SignInThroughSteamAsync(client, SteamId64);

        var refresh = await client.PostAsync("/api/Auth/refresh", null);

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }

    [Theory]
    [InlineData("https://evil.example/login")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user@localhost/login")]
    [InlineData("https://localhost/login#x")]
    public async Task Steam_may_only_return_to_our_own_frontend(string returnUrl)
    {
        var response = await _api.CreateHttpsClient().PostAsJsonAsync("/api/Auth/steam", new StartSteamSignInDto { ReturnUrl = returnUrl });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Starting_returns_a_Steam_page_that_comes_back_to_the_login_page_with_a_state()
    {
        var response = await _api.CreateHttpsClient().PostAsJsonAsync("/api/Auth/steam", new StartSteamSignInDto { ReturnUrl = ApiFactory.LoginPage + "?old=1" });

        response.EnsureSuccessStatusCode();
        var started = await response.Content.ReadFromJsonAsync<SteamSignInStartedDto>();
        Assert.StartsWith("https://steamcommunity.com/openid/login?", started!.RedirectUrl);
        var returnTo = Uri.UnescapeDataString(new Uri(started.RedirectUrl).Query.Split("openid.return_to=")[1].Split('&')[0]);
        Assert.Matches($"^{ApiFactory.LoginPage}\\?rs_state=[A-Za-z0-9_-]+$", returnTo);
    }

    [Fact]
    public async Task A_reply_can_only_be_finished_in_the_browser_that_started_it()
    {
        // Someone starts a sign-in with their own Steam account and sends the reply link to a victim.
        var reply = await ApiFactory.SteamReplyAsync(_api.CreateHttpsClient(), SteamId64);

        var response = await CompleteAsync(_api.CreateHttpsClient(), reply);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _api.Steam.VerifyCalls);
        Assert.Equal(0, await UserCountAsync());
    }

    [Fact]
    public async Task Finishing_a_sign_in_removes_the_browser_key()
    {
        var client = _api.CreateHttpsClient();
        var reply = await ApiFactory.SteamReplyAsync(client, SteamId64);
        (await CompleteAsync(client, reply)).EnsureSuccessStatusCode();

        var replay = await CompleteAsync(client, reply);

        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal(1, _api.Steam.VerifyCalls);
    }

    [Fact]
    public async Task A_reply_can_be_used_once_even_with_the_browser_key_kept()
    {
        // Keeps its own copy of the cookie, as someone replaying a captured request would.
        var client = _api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        var start = await client.PostAsJsonAsync("/api/Auth/steam", new StartSteamSignInDto { ReturnUrl = ApiFactory.LoginPage });
        var started = await start.Content.ReadFromJsonAsync<SteamSignInStartedDto>();
        client.DefaultRequestHeaders.Add("Cookie", start.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var reply = ApiFactory.SteamReply(started!, SteamId64);
        (await CompleteAsync(client, reply)).EnsureSuccessStatusCode();

        // Steam's own check is faked and says yes again, so only our record stops the second one.
        var replay = await CompleteAsync(client, reply);

        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal(2, _api.Steam.VerifyCalls);
    }

    [Fact]
    public async Task Only_the_latest_sign_in_started_in_a_browser_can_finish()
    {
        var client = _api.CreateHttpsClient();
        var older = await ApiFactory.SteamReplyAsync(client, SteamId64);
        await ApiFactory.SteamReplyAsync(client, SteamId64);

        var response = await CompleteAsync(client, older);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_same_reply_sent_twice_at_once_signs_in_once()
    {
        var client = _api.CreateHttpsClient();
        var reply = await ApiFactory.SteamReplyAsync(client, SteamId64);

        var results = await Task.WhenAll(CompleteAsync(client, reply), CompleteAsync(client, reply));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal(1, await UserCountAsync());
    }

    [Fact]
    public async Task A_sign_in_expires_after_ten_minutes()
    {
        var client = _api.CreateHttpsClient();
        var reply = await ApiFactory.SteamReplyAsync(client, SteamId64);
        _time.Advance(SteamSignInStateStore.Lifetime + TimeSpan.FromSeconds(1));

        var response = await CompleteAsync(client, reply);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _api.Steam.VerifyCalls);
    }

    [Fact]
    public async Task A_reply_with_an_edited_return_URL_is_refused()
    {
        var client = _api.CreateHttpsClient();
        var reply = await ApiFactory.SteamReplyAsync(client, SteamId64);

        var response = await CompleteAsync(client, WithParameter(reply, "openid.return_to", reply.Parameters["openid.return_to"] + "&x=1"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _api.Steam.VerifyCalls);
    }

    [Fact]
    public async Task Cancelling_at_Steam_says_so()
    {
        var client = _api.CreateHttpsClient();
        var reply = await ApiFactory.SteamReplyAsync(client, SteamId64);

        var response = await CompleteAsync(client, WithParameter(reply, "openid.mode", "cancel"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("cancelled", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task No_account_is_made_when_Steam_does_not_confirm_the_reply()
    {
        _api.Steam.Confirms = false;
        var client = _api.CreateHttpsClient();

        var response = await CompleteAsync(client, await ApiFactory.SteamReplyAsync(client, SteamId64));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await UserCountAsync());
        Assert.Equal(0, await UsedSignInsAsync());
    }

    [Fact]
    public async Task Signing_in_takes_the_Steam_ID_over_from_an_old_pasted_link()
    {
        await WithDbAsync(async db =>
        {
            db.Users.Add(new AppUser { UserName = "old", NormalizedUserName = "OLD", SteamId = SteamId64, SteamVerified = false });
            return await db.SaveChangesAsync();
        });

        var session = await ApiFactory.SignInThroughSteamAsync(_api.CreateHttpsClient(), SteamId64);

        var account = await AccountOfAsync(session);
        Assert.Equal("Player", account.DisplayName);
        Assert.True(account.Steam.Verified);
        Assert.Null(await WithDbAsync(db => db.Users.Where(u => u.UserName == "old").Select(u => u.SteamId).SingleAsync()));
    }

    [Fact]
    public async Task Two_first_sign_ins_at_once_end_with_one_account()
    {
        _api.SteamNames.Profiles[SteamId64] = new SteamProfile("gaben", null);
        var clients = Enumerable.Range(0, 4).Select(_ => _api.CreateHttpsClient()).ToList();
        var replies = await Task.WhenAll(clients.Select(c => ApiFactory.SteamReplyAsync(c, SteamId64)));

        var results = await Task.WhenAll(clients.Select((c, i) => CompleteAsync(c, replies[i])));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, await UserCountAsync());
    }

    [Fact]
    public async Task An_oversized_reply_is_rejected_before_anything_else()
    {
        var reply = new CompleteSteamSignInDto
        {
            Parameters = Enumerable.Range(0, 50).ToDictionary(i => $"openid.x{i}", _ => "y")
        };

        var response = await CompleteAsync(_api.CreateHttpsClient(), reply);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _api.Steam.VerifyCalls);
    }

    [Theory]
    [InlineData("/api/Auth/steam")]
    [InlineData("/api/Auth/steam/complete")]
    public async Task Another_site_cannot_start_or_finish_a_sign_in(string path)
    {
        object body = path.EndsWith("complete")
            ? new CompleteSteamSignInDto { Parameters = new Dictionary<string, string> { ["openid.mode"] = "id_res" } }
            : new StartSteamSignInDto { ReturnUrl = ApiFactory.LoginPage };
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, body.GetType()) };
        request.Headers.Add("Origin", "https://evil.example");

        var response = await _api.CreateHttpsClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Only_finished_sign_ins_are_stored()
    {
        for (var i = 0; i < 5; i++)
            await ApiFactory.SteamReplyAsync(_api.CreateHttpsClient(), SteamId64);
        Assert.Equal(0, await UsedSignInsAsync());

        await ApiFactory.SignInThroughSteamAsync(_api.CreateHttpsClient(), SteamId64);

        Assert.Equal(1, await UsedSignInsAsync());
    }

    [Theory]
    [InlineData("/api/Account/steam/sign-in")]
    [InlineData("/api/Account/steam/sign-in/complete")]
    public async Task The_old_Steam_link_endpoints_are_gone(string path)
    {
        var response = await _api.CreateHttpsClient().PostAsJsonAsync(path, new { email = "a@example.com", password = "x", username = "abc" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
