using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RosterSensei.Api.Health;
using RosterSensei.Api.Hosting;
using RosterSensei.Api.Middleware;
using RosterSensei.Infrastructure.Persistence;
using System.Net;
using System.Text.Json;

namespace RosterSensei.Tests.Api;

// Health checks, correlation IDs and security headers, in Testing and in Production.
public class HostingApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Liveness_answers_without_a_token()
    {
        var response = await _api.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", body.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Liveness_also_answers_under_api_for_the_web_app()
    {
        var response = await _api.CreateClient().GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Readiness_checks_the_database()
    {
        var response = await _api.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", body.RootElement.GetProperty("checks").GetProperty("database").GetString());
    }

    [Fact]
    public async Task The_database_check_is_unhealthy_when_the_database_cannot_be_reached()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = "/no/such/folder/db.sqlite", Mode = SqliteOpenMode.ReadOnly }.ToString())
            .Options;
        using var context = new AppDbContext(options);

        var result = await new DatabaseHealthCheck(context).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    [Fact]
    public async Task Liveness_is_degraded_until_the_warm_up_is_done()
    {
        var state = new StartupWarmUpState(pending: true);
        var check = new StartupWarmUpHealthCheck(state);

        // Degraded, so the health check service doesn't log it as an error (and Sentry doesn't report it).
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(new HealthCheckContext())).Status);
        state.Finish();
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext())).Status);
    }

    [Fact]
    public async Task The_hosts_check_answers_503_while_warming_up()
    {
        using var state = new StartupWarmUpState(pending: true);
        using var api = new ApiFactory(configureServices: services => services.AddSingleton(state));

        // /health only: a visitor's request to /api/health ends the warm-up (see A_request_from_outside_ends_the_warm_up).
        var response = await api.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public void A_request_from_outside_ends_the_warm_up()
    {
        using var state = new StartupWarmUpState(pending: true);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/health";
        context.Request.Headers[StartupWarmUpState.Header] = "a-guess";

        state.OnRequest(context);

        Assert.True(state.Done);
        Assert.True(state.Stopping.IsCancellationRequested);
    }

    [Fact]
    public void The_hosts_check_and_the_warm_ups_own_requests_leave_it_running()
    {
        using var state = new StartupWarmUpState(pending: true);
        var health = new DefaultHttpContext();
        health.Request.Path = "/health";
        var own = new DefaultHttpContext();
        own.Request.Path = "/api/Teams/my-teams";
        own.Request.Headers[StartupWarmUpState.Header] = state.Marker;

        state.OnRequest(health);
        state.OnRequest(own);

        Assert.False(state.Done);
        Assert.False(state.Stopping.IsCancellationRequested);
    }

    [Fact]
    public async Task Liveness_turns_healthy_once_a_production_instance_has_warmed_up()
    {
        using var api = new ApiFactory(new Dictionary<string, string> { ["StartupWarmUp:Enabled"] = "true" });
        var client = api.CreateClient();

        var deadline = DateTime.UtcNow + StartupWarmUp.MaxDuration;
        HttpStatusCode status;
        do
        {
            status = (await client.GetAsync("/health")).StatusCode;
            if (status == HttpStatusCode.OK) break;
            Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
            await Task.Delay(50);
        }
        while (DateTime.UtcNow < deadline);

        Assert.Equal(HttpStatusCode.OK, status);
    }

    [Fact]
    public async Task A_sane_correlation_id_is_echoed_back()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Correlation-ID", "abc-123");

        var response = await _api.CreateClient().SendAsync(request);

        Assert.Equal("abc-123", response.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("has spaces and <html>")]
    [InlineData("an-id-that-is-far-too-long-to-be-a-correlation-id-anyone-would-ever-send-on-purpose")]
    public async Task A_missing_or_odd_correlation_id_is_replaced_with_a_new_one(string? incoming)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        if (incoming != null)
            request.Headers.TryAddWithoutValidation("X-Correlation-ID", incoming);

        var response = await _api.CreateClient().SendAsync(request);

        var id = response.Headers.GetValues("X-Correlation-ID").Single();
        Assert.NotEqual(incoming, id);
        Assert.Matches("^[0-9a-f]{32}$", id);
    }

    [Fact]
    public async Task Every_response_has_the_security_headers()
    {
        var response = await _api.CreateClient().GetAsync("/api/Teams/my-teams");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Equal("no-referrer", Header(response, "Referrer-Policy"));
        Assert.Contains("default-src 'none'", Header(response, "Content-Security-Policy"));
        Assert.Contains("frame-ancestors 'none'", Header(response, "Content-Security-Policy"));
        Assert.False(response.Headers.Contains("Server"));
    }

    [Theory]
    [InlineData("/swagger/index.html", true, SecurityHeadersMiddleware.SwaggerPolicy)]
    [InlineData("/swagger/v1/swagger.json", true, SecurityHeadersMiddleware.SwaggerPolicy)]
    [InlineData("/api/Teams/my-teams", true, SecurityHeadersMiddleware.ApiPolicy)]
    // Swagger only exists in Development; anywhere else the path gets the strict policy too.
    [InlineData("/swagger/index.html", false, SecurityHeadersMiddleware.ApiPolicy)]
    public void Swagger_ui_gets_a_policy_that_lets_it_run_in_development(string path, bool development, string expected)
    {
        Assert.Equal(expected, SecurityHeadersMiddleware.PolicyFor(path, development));
    }

    [Fact]
    public async Task The_frontend_may_send_credentials_and_read_the_retry_and_correlation_headers()
    {
        using var api = new ApiFactory(new Dictionary<string, string> { ["Cors:AllowedOrigins:0"] = "http://localhost:5173" });
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/Auth/refresh");
        request.Headers.Add("Origin", "http://localhost:5173");
        request.Headers.Add("Access-Control-Request-Method", "POST");

        var preflight = await api.CreateClient().SendAsync(request);
        var actual = new HttpRequestMessage(HttpMethod.Get, "/health");
        actual.Headers.Add("Origin", "http://localhost:5173");
        var response = await api.CreateClient().SendAsync(actual);

        Assert.Equal("true", Header(preflight, "Access-Control-Allow-Credentials"));
        Assert.Equal("http://localhost:5173", Header(preflight, "Access-Control-Allow-Origin"));
        Assert.Contains("Retry-After", Header(response, "Access-Control-Expose-Headers"));
        Assert.Contains("X-Correlation-ID", Header(response, "Access-Control-Expose-Headers"));
    }

    private static ApiFactory Production(Dictionary<string, string>? extra = null)
    {
        var settings = new Dictionary<string, string>
        {
            ["Cors:AllowedOrigins:0"] = "https://app.example.com",
            ["https_port"] = "443",
        };
        foreach (var (key, value) in extra ?? [])
            settings[key] = value;
        return new ApiFactory(settings, environment: "Production");
    }

    [Fact]
    public async Task In_production_https_responses_carry_hsts()
    {
        using var api = Production();
        var client = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://api.example.com"), AllowAutoRedirect = false });

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("max-age=31536000", Header(response, "Strict-Transport-Security"));
    }

    [Fact]
    public async Task In_production_plain_http_is_redirected_to_https_except_health_probes()
    {
        using var api = Production();
        var client = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://api.example.com"), AllowAutoRedirect = false });

        var redirected = await client.GetAsync("/api/Teams/my-teams");
        var probe = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.TemporaryRedirect, redirected.StatusCode);
        Assert.Equal("https://api.example.com/api/Teams/my-teams", redirected.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
    }

    [Fact]
    public void In_production_the_api_refuses_to_start_with_unsafe_settings()
    {
        using var api = Production(new Dictionary<string, string> { ["MasterTester:Enabled"] = "true" });

        var error = Assert.Throws<InvalidOperationException>(() => api.CreateClient());

        Assert.Contains("MasterTester:Enabled", error.Message);
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(", ", values)
        : response.Content.Headers.TryGetValues(name, out var contentValues) ? string.Join(", ", contentValues)
        : string.Empty;
}
