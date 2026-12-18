using Microsoft.AspNetCore.Mvc.Testing;
using RosterSensei.Api.Hosting;
using RosterSensei.Application.DTOs;
using System.Net;
using System.Net.Http.Json;

namespace RosterSensei.Tests.Api;

// Hosting behind the Cloudflare Pages proxy: only requests with the shared secret reach the API, and the
// visitor IP the proxy sends is the one the rate limits count.
public class TrustedProxyApiTests : IDisposable
{
    private const string Secret = "a-proxy-secret-that-is-long-enough-000";

    private readonly ApiFactory _api = new(new Dictionary<string, string>
    {
        ["TrustedProxy:Secret"] = Secret,
        ["RateLimiting:Enabled"] = "true",
        ["RateLimiting:SignIn:PermitLimit"] = "1",
        ["RateLimiting:Global:PermitLimit"] = "50",
    });

    public void Dispose() => _api.Dispose();

    private static HttpRequestMessage ViaProxy(HttpMethod method, string path, string? clientIp = null, string secret = Secret)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add(TrustedProxyMiddleware.SecretHeader, secret);
        if (clientIp != null)
            request.Headers.Add(TrustedProxyMiddleware.ClientIpHeader, clientIp);
        return request;
    }

    // Steam sign-in's first step, refused by validation; the rate limit counts it anyway.
    private Task<HttpResponseMessage> LogInAsync(string clientIp)
    {
        var request = ViaProxy(HttpMethod.Post, "/api/Auth/steam", clientIp);
        request.Content = JsonContent.Create(new StartSteamSignInDto { ReturnUrl = "" });
        return _api.CreateClient().SendAsync(request);
    }

    [Fact]
    public async Task Requests_that_skip_the_proxy_get_404()
    {
        var response = await _api.CreateClient().GetAsync("/api/Teams/my-teams");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_wrong_secret_gets_404()
    {
        var response = await _api.CreateClient().SendAsync(ViaProxy(HttpMethod.Get, "/api/Teams/my-teams", secret: Secret + "x"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Requests_through_the_proxy_reach_the_api()
    {
        var response = await _api.CreateClient().SendAsync(ViaProxy(HttpMethod.Get, "/api/Teams/my-teams"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_liveness_check_needs_no_secret()
    {
        var response = await _api.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // It connects to the database, so calling it in a loop would keep a scale-to-zero database awake.
    [Theory]
    [InlineData("/health/ready")]
    [InlineData("/health/ready/")]
    [InlineData("/Health/Ready")]
    public async Task The_readiness_check_gets_404_without_the_secret(string path)
    {
        var response = await _api.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_readiness_check_answers_with_the_secret()
    {
        var response = await _api.CreateClient().SendAsync(ViaProxy(HttpMethod.Get, "/health/ready"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Rate_limits_count_the_visitor_ip_the_proxy_sends()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await LogInAsync("203.0.113.1")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LogInAsync("203.0.113.1")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await LogInAsync("203.0.113.2")).StatusCode);
    }

    [Fact]
    public async Task In_production_proxied_requests_count_as_https()
    {
        using var api = new ApiFactory(new Dictionary<string, string>
        {
            ["TrustedProxy:Secret"] = Secret,
            ["Cors:AllowedOrigins:0"] = "https://app.example.com",
            ["https_port"] = "443",
        }, environment: "Production");
        var client = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://api.example.com"), AllowAutoRedirect = false });

        var response = await client.SendAsync(ViaProxy(HttpMethod.Get, "/api/Teams/my-teams"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("max-age=", response.Headers.GetValues("Strict-Transport-Security").Single());
    }
}
