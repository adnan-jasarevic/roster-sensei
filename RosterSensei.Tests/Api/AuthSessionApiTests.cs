using Microsoft.AspNetCore.Mvc.Testing;
using RosterSensei.Application.DTOs;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace RosterSensei.Tests.Api;

// The session over HTTP: login sets the refresh cookie, refresh rotates it, logout and reuse end it.
// Cookies are handled by hand here, so the tests can see exactly what the API sets.
public class AuthSessionApiTests : IDisposable
{
    private const string Frontend = "http://localhost:5173";

    private readonly ApiFactory _api = new(new Dictionary<string, string>
    {
        ["Cors:AllowedOrigins:0"] = Frontend,
        ["Jwt:AccessTokenMinutes"] = "15",
        ["RefreshTokens:ReuseGraceSeconds"] = "0",
        ["Lockout:MaxFailedAttempts"] = "3",
    });

    public void Dispose() => _api.Dispose();

    private HttpClient Client() => _api.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false
    });

    private async Task<HttpResponseMessage> RegisterAndLogInAsync(string name)
    {
        var client = Client();
        (await client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
        {
            Email = ApiFactory.EmailOf(name),
            Username = name,
            Password = ApiFactory.Password
        })).EnsureSuccessStatusCode();
        return await LogInAsync(name, ApiFactory.Password);
    }

    private Task<HttpResponseMessage> LogInAsync(string name, string password) =>
        Client().PostAsJsonAsync("/api/Auth/login", new LoginDto { Email = ApiFactory.EmailOf(name), Password = password });

    private Task<HttpResponseMessage> PostWithCookieAsync(string path, string? refreshToken, string? origin = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (refreshToken != null)
            request.Headers.Add("Cookie", $"rs_refresh={refreshToken}");
        if (origin != null)
            request.Headers.Add("Origin", origin);
        return Client().SendAsync(request);
    }

    private Task<HttpResponseMessage> RefreshAsync(string? refreshToken, string? origin = null) =>
        PostWithCookieAsync("/api/Auth/refresh", refreshToken, origin);

    private static string? SetCookieOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.FirstOrDefault(c => c.StartsWith("rs_refresh=")) : null;

    private static string RefreshTokenOf(HttpResponseMessage response) =>
        SetCookieOf(response)!.Split(';')[0]["rs_refresh=".Length..];

    private async Task<HttpStatusCode> CallApiWithAsync(HttpResponseMessage authResponse)
    {
        var auth = await authResponse.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.False(string.IsNullOrWhiteSpace(auth!.Username));
        var client = Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return (await client.GetAsync("/api/Teams/my-teams")).StatusCode;
    }

    [Fact]
    public async Task Login_sets_the_refresh_token_as_an_http_only_cookie_for_the_auth_path_only()
    {
        var login = await RegisterAndLogInAsync("alice");

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = SetCookieOf(login)!.ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains("path=/api/auth", cookie);
        Assert.Contains("expires=", cookie);
        Assert.Equal("no-store", login.Headers.CacheControl?.ToString());
        // The body only has the access token, never the refresh token.
        Assert.DoesNotContain(RefreshTokenOf(login), await login.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_access_token_lasts_as_long_as_configured()
    {
        var login = await RegisterAndLogInAsync("alice");
        var auth = await login.Content.ReadFromJsonAsync<AuthResponseDto>();

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(auth!.Token);

        Assert.InRange(jwt.ValidTo - jwt.ValidFrom, TimeSpan.FromMinutes(14.9), TimeSpan.FromMinutes(15.1));
    }

    [Fact]
    public async Task A_refresh_returns_a_working_access_token_and_a_new_cookie()
    {
        var login = await RegisterAndLogInAsync("alice");

        var refresh = await RefreshAsync(RefreshTokenOf(login), Frontend);

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.NotEqual(RefreshTokenOf(login), RefreshTokenOf(refresh));
        Assert.Equal(HttpStatusCode.OK, await CallApiWithAsync(refresh));
    }

    [Fact]
    public async Task A_refresh_without_a_cookie_is_refused()
    {
        var response = await RefreshAsync(null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(await MessageOf(response)));
    }

    [Fact]
    public async Task A_refresh_with_an_unknown_cookie_is_refused_and_the_cookie_cleared()
    {
        var response = await RefreshAsync("made-up");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookieOf(response));
    }

    [Fact]
    public async Task Reusing_an_old_refresh_token_ends_the_session_for_everyone_holding_it()
    {
        var login = await RegisterAndLogInAsync("alice");
        var stolen = RefreshTokenOf(login);
        var refreshed = await RefreshAsync(stolen);

        var reuse = await RefreshAsync(stolen);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(RefreshTokenOf(refreshed))).StatusCode);
    }

    [Fact]
    public async Task Logging_out_revokes_the_refresh_token_and_clears_the_cookie()
    {
        var login = await RegisterAndLogInAsync("alice");
        var token = RefreshTokenOf(login);

        var logout = await PostWithCookieAsync("/api/Auth/logout", token, Frontend);

        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookieOf(logout));
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(token)).StatusCode);
    }

    [Fact]
    public async Task Logging_out_without_a_cookie_still_succeeds()
    {
        Assert.Equal(HttpStatusCode.OK, (await PostWithCookieAsync("/api/Auth/logout", null)).StatusCode);
    }

    [Theory]
    [InlineData("/api/Auth/refresh")]
    [InlineData("/api/Auth/logout")]
    public async Task Another_site_cannot_use_the_cookie(string path)
    {
        var login = await RegisterAndLogInAsync("alice");

        var response = await PostWithCookieAsync(path, RefreshTokenOf(login), "https://evil.example");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        // The session is untouched.
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(RefreshTokenOf(login), Frontend)).StatusCode);
    }

    [Fact]
    public async Task Concurrent_refreshes_with_one_cookie_do_not_end_the_session_within_the_grace_period()
    {
        using var lenient = new ApiFactory(new Dictionary<string, string> { ["RefreshTokens:ReuseGraceSeconds"] = "30" });
        var client = lenient.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        (await client.PostAsJsonAsync("/api/Auth/register", new RegisterDto { Email = ApiFactory.EmailOf("alice"), Username = "alice", Password = ApiFactory.Password })).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto { Email = ApiFactory.EmailOf("alice"), Password = ApiFactory.Password });
        var token = RefreshTokenOf(login);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/refresh");
            request.Headers.Add("Cookie", $"rs_refresh={token}");
            return client.SendAsync(request);
        }));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }

    [Fact]
    public async Task Too_many_wrong_passwords_lock_the_account_for_a_while()
    {
        await RegisterAndLogInAsync("alice");
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("alice", "Wr0ng!Password")).StatusCode);

        var locking = await LogInAsync("alice", "Wr0ng!Password");
        var rightPassword = await LogInAsync("alice", ApiFactory.Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, locking.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rightPassword.StatusCode);
        Assert.InRange(rightPassword.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
        using var body = JsonDocument.Parse(await rightPassword.Content.ReadAsStringAsync());
        Assert.Equal(429, body.RootElement.GetProperty("status").GetInt32());
        Assert.Contains("Too many wrong passwords", body.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_right_password_resets_the_count_of_wrong_ones()
    {
        await RegisterAndLogInAsync("alice");
        for (var round = 0; round < 3; round++)
        {
            await LogInAsync("alice", "Wr0ng!Password");
            await LogInAsync("alice", "Wr0ng!Password");
            Assert.Equal(HttpStatusCode.OK, (await LogInAsync("alice", ApiFactory.Password)).StatusCode);
        }
    }

    private static async Task<string?> MessageOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("message").GetString();
    }
}
