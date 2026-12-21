using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using RosterSensei.Api.Auth;
using RosterSensei.Application.Interfaces;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Api.Hosting;

// A fresh instance on a small CPU spends its first requests compiling code and queries: on Render's free plan
// the first dashboard load took 4-5 s per request even after the API said it was up. So right after starting,
// the API sends itself the requests a page load makes, and /health answers 503 until that's done. Render only
// moves traffic to a new deploy once /health is fine, so after a release users land on a warm instance.
// After a cold start (the free instance wakes up because someone opened the site) people are already waiting,
// and the warm-up would only compete with their requests for the CPU. So the first request from outside, the
// web app's own /api/health check included, stops the warm-up and /health turns healthy straight away.
// On in Production unless StartupWarmUp:Enabled says otherwise.
public sealed class StartupWarmUpState : IDisposable
{
    // The warm-up's own requests carry this, so they don't count as someone waiting.
    public const string Header = "X-Startup-Warm-Up";

    private readonly CancellationTokenSource _stop = new();
    private volatile bool _done;

    public StartupWarmUpState(bool pending) => _done = !pending;

    public bool Done => _done;

    public string Marker { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Cancelled when a request from outside arrives before the warm-up is done.</summary>
    public CancellationToken Stopping => _stop.Token;

    public void Finish() => _done = true;

    /// <summary>Called for every request: one that isn't the warm-up's own or the host's health check ends it.</summary>
    public void OnRequest(HttpContext context)
    {
        if (_done || context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase)
            || context.Request.Headers[Header] == Marker)
            return;
        _done = true;
        try
        {
            _stop.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Shutting down.
        }
    }

    public void Dispose() => _stop.Dispose();
}

// Degraded, not Unhealthy, while warming up: the health check service logs Unhealthy results as errors, which
// would send a crash report on every start. /health still answers 503 for it (see HealthEndpoints).
public sealed class StartupWarmUpHealthCheck : IHealthCheck
{
    public const string Tag = "startup";

    private readonly StartupWarmUpState _state;

    public StartupWarmUpHealthCheck(StartupWarmUpState state) => _state = state;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(_state.Done ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded("Still warming up."));
}

public sealed class StartupWarmUp : BackgroundService
{
    // Never holds /health back for longer than this, even if the database is slow to wake.
    public static readonly TimeSpan MaxDuration = TimeSpan.FromSeconds(60);

    // No account has this ID, so every query below runs and finds nothing.
    private const string NobodyId = "startup-warm-up";

    private readonly StartupWarmUpState _state;
    private readonly IServiceScopeFactory _scopes;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly IServer _server;
    private readonly IConfiguration _configuration;
    private readonly IOptionsMonitor<JwtBearerOptions> _jwtOptions;
    private readonly ILogger<StartupWarmUp> _logger;

    public StartupWarmUp(StartupWarmUpState state, IServiceScopeFactory scopes, IHostApplicationLifetime lifetime, IServer server,
        IConfiguration configuration, IOptionsMonitor<JwtBearerOptions> jwtOptions, ILogger<StartupWarmUp> logger)
    {
        _state = state;
        _scopes = scopes;
        _lifetime = lifetime;
        _server = server;
        _configuration = configuration;
        _jwtOptions = jwtOptions;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // The requests below need Kestrel listening.
            if (!await WaitForStartAsync(stoppingToken))
                return;

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, _state.Stopping);
            limit.CancelAfter(MaxDuration);
            var watch = Stopwatch.StartNew();
            try
            {
                await RunQueriesAsync(limit.Token);
                await SendRequestsAsync(limit.Token);
                _logger.LogInformation("Warmed up in {Milliseconds} ms.", watch.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (_state.Stopping.IsCancellationRequested)
            {
                _logger.LogInformation("Warm-up stopped after {Milliseconds} ms: requests are already coming in.", watch.ElapsedMilliseconds);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            // A failed warm-up only means slower first requests; the API still has to come up.
            _logger.LogWarning(ex, "Warm-up didn't finish.");
        }
        finally
        {
            _state.Finish();
        }
    }

    private async Task<bool> WaitForStartAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var onStarted = _lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        using var onStopping = stoppingToken.Register(() => started.TrySetCanceled(stoppingToken));
        await started.Task;
        return !stoppingToken.IsCancellationRequested;
    }

    // The queries behind the first screens: the account check on every request, the team list, the dashboard and
    // the roster. Read as one existing team member, so the dashboard runs all of its queries and not just the
    // membership check, and turned into JSON with the controllers' own settings. Nothing is kept or sent anywhere.
    private async Task RunQueriesAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IActiveUsers>().IsActiveAsync(NobodyId, cancellationToken);

        var member = await services.GetRequiredService<AppDbContext>().TeamMembers.AsNoTracking()
            .OrderBy(m => m.TeamId)
            .Select(m => new { m.TeamId, m.UserId })
            .FirstOrDefaultAsync(cancellationToken);
        var (teamId, userId) = member is null ? (0, NobodyId) : (member.TeamId, member.UserId);

        var json = services.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value.JsonSerializerOptions;
        var teams = services.GetRequiredService<ITeamService>();
        JsonSerializer.Serialize(await teams.GetUserTeamsAsync(userId, cancellationToken), json);
        JsonSerializer.Serialize((await teams.GetTeamDashboardAsync(teamId, userId, cancellationToken)).Data, json);
        JsonSerializer.Serialize((await teams.GetTeamMembersAsync(teamId, userId, cancellationToken)).Data, json);
    }

    // Through the whole middleware pipeline. First the refresh every visit starts with, with a made-up refresh
    // token, then two pages with a valid access token for an account that doesn't exist. Each ends in a 401
    // after doing the work a real request does up to that point.
    private async Task SendRequestsAsync(CancellationToken cancellationToken)
    {
        var baseAddress = LocalAddress();
        if (baseAddress is null)
            return;

        // UseCookies off, so the Cookie header below is sent as it is.
        using var http = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { BaseAddress = baseAddress, Timeout = MaxDuration };
        http.DefaultRequestHeaders.Add(StartupWarmUpState.Header, _state.Marker);
        var secret = _configuration["TrustedProxy:Secret"];
        if (!string.IsNullOrWhiteSpace(secret))
            http.DefaultRequestHeaders.Add(TrustedProxyMiddleware.SecretHeader, secret);

        using (var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/refresh"))
        {
            refresh.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={Guid.NewGuid():N}");
            using var response = await http.SendAsync(refresh, cancellationToken);
        }

        var token = TokenForNobody();
        if (token is not null)
            http.DefaultRequestHeaders.Authorization = new("Bearer", token);

        foreach (var path in new[] { "/api/Teams/my-teams", "/api/Teams/0/dashboard" })
        {
            using var response = await http.GetAsync(path, cancellationToken);
        }
    }

    private Uri? LocalAddress()
    {
        var address = _server.Features.Get<IServerAddressesFeature>()?.Addresses
            .FirstOrDefault(a => a.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
        if (address is null || !Uri.TryCreate(address.Replace("[::]", "localhost").Replace("0.0.0.0", "localhost")
                .Replace("://+", "://localhost").Replace("://*", "://localhost"), UriKind.Absolute, out var uri))
            return null;
        return uri;
    }

    private string? TokenForNobody()
    {
        var parameters = _jwtOptions.Get(JwtBearerDefaults.AuthenticationScheme).TokenValidationParameters;
        if (parameters.IssuerSigningKey is null)
            return null;
        // The same token handler JwtBearer checks tokens with, so writing this one compiles little extra.
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = parameters.ValidIssuer,
            Audience = parameters.ValidAudience,
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = NobodyId },
            Expires = DateTime.UtcNow.AddMinutes(2),
            SigningCredentials = new SigningCredentials(parameters.IssuerSigningKey, SecurityAlgorithms.HmacSha256)
        });
    }
}
