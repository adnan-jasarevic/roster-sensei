using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Tests.Infrastructure;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Tests.Api;

// Runs the real API (routing, JWT auth, validation filter, error mapping) in memory, with a private
// database: SQLite, or Postgres when TEST_POSTGRES is set (see TestPostgres). Each test class instance gets its own.
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    // A shared-cache in-memory database lives as long as one connection to it stays open. Every
    // DbContext opens and closes its own connection, like the pooled Postgres connections in production,
    // so parallel requests never share one SqliteConnection. No pooling: handing a connection back to the
    // pool can fail with "unable to delete/modify collation sequence" while parallel requests run queries.
    private readonly string _connectionString;
    private readonly SqliteConnection? _keepAlive;
    private readonly bool _ownsDatabase;

    private readonly IReadOnlyDictionary<string, string> _settings;
    private readonly Action<IServiceCollection>? _configureServices;
    private readonly string _environment;

    // Extra configuration, e.g. to switch on the master tester tools, and service overrides, e.g. a fake Steam.
    // Rate limits are off unless a test switches them on with RateLimiting:Enabled.
    // shareDatabaseWith runs a second app on the first one's database, like a restarted or second instance;
    // the first factory must outlive it.
    public ApiFactory(IReadOnlyDictionary<string, string>? settings = null, Action<IServiceCollection>? configureServices = null,
        string environment = "Testing", ApiFactory? shareDatabaseWith = null)
    {
        _settings = settings ?? new Dictionary<string, string>();
        _configureServices = configureServices;
        _environment = environment;
        if (shareDatabaseWith is not null)
        {
            _connectionString = shareDatabaseWith._connectionString;
            return;
        }

        _ownsDatabase = true;
        _connectionString = TestPostgres.Server is null
            ? $"DataSource=file:api-{Guid.NewGuid():N}?mode=memory&cache=shared;Pooling=False"
            : TestPostgres.NewDatabase();
        if (TestPostgres.Server is null)
        {
            _keepAlive = new SqliteConnection(_connectionString);
            _keepAlive.Open();
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("RateLimiting:Enabled", "false");
        // Production apps warm up before /health turns healthy; tests switch it on with StartupWarmUp:Enabled.
        builder.UseSetting("StartupWarmUp:Enabled", "false");
        // The test client's own origin, so Steam sign-in may return to it. A high index, so a test's own
        // Cors:AllowedOrigins:0 is kept next to it.
        builder.UseSetting("Cors:AllowedOrigins:99", Origin);
        foreach (var (key, value) in _settings)
            builder.UseSetting(key, value);
        // UseSetting reaches the configuration Program.cs reads before Build(), where it checks the key.
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("ConnectionStrings:DefaultConnection", _connectionString);

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options =>
            {
                if (TestPostgres.Server is null)
                    options.UseSqlite(_connectionString);
                else
                    options.UseRosterSenseiPostgres(_connectionString);
            });
            // No background jobs while a test runs; SteamProfileRefreshTests, AvailabilityReminderTests and
            // RefreshTokenTests run them by hand.
            var jobs = new[]
            {
                typeof(RosterSensei.Infrastructure.Steam.SteamProfileRefreshService),
                typeof(RosterSensei.Infrastructure.Services.AvailabilityReminderJob),
                typeof(RosterSensei.Infrastructure.Services.RefreshTokenCleanupService)
            };
            foreach (var job in services.Where(d => jobs.Contains(d.ImplementationType)).ToList())
                services.Remove(job);
            // Steam is faked: a reply's claimed ID is trusted as is, and Steam names come from SignedInClientAsync.
            // A test's own configureServices can swap either for another fake.
            services.RemoveAll<RosterSensei.Application.Interfaces.ISteamOpenIdVerifier>();
            services.AddSingleton<RosterSensei.Application.Interfaces.ISteamOpenIdVerifier>(Steam);
            services.RemoveAll<RosterSensei.Application.Interfaces.ISteamProfileProvider>();
            services.AddSingleton<RosterSensei.Application.Interfaces.ISteamProfileProvider>(SteamNames);
            _configureServices?.Invoke(services);
        });
    }

    // Creates the schema once the app's own container exists, instead of building a second one.
    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
        return host;
    }

    // Over https, so the client keeps and sends the Secure refresh cookie like a browser does.
    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    public const string Origin = "https://localhost";
    public const string LoginPage = Origin + "/login";

    // The fake Steam check every Steam sign-in goes through.
    public ClaimedIdSteamOpenIdVerifier Steam { get; } = new();

    // Steam names the fake Steam knows, by Steam ID. SignedInClientAsync adds one per user.
    public FakeSteamProfiles SteamNames { get; } = new();

    // A made-up SteamID64 per name, the same in every test run (FNV-1a of the name).
    public static string SteamIdOf(string name)
    {
        var hash = 2166136261u;
        foreach (var c in name)
            hash = (hash ^ c) * 16777619u;
        return (76561198000000000L + hash % 1_000_000_000L).ToString();
    }

    // Signs a new user in through (fake) Steam, with name as their Steam name and so their display name,
    // and returns a client that sends their token and holds their refresh cookie.
    public async Task<HttpClient> SignedInClientAsync(string name)
    {
        var steamId = SteamIdOf(name);
        SteamNames.Profiles[steamId] = new RosterSensei.Application.Interfaces.SteamProfile(name, null);

        var client = CreateHttpsClient();
        var auth = await SignInThroughSteamAsync(client, steamId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return client;
    }

    public const string Password = "correct horse battery";

    public static string EmailOf(string name) => $"{name}@example.com";

    // Signs a new user up with a password (and an email, unless withEmail is false), and returns a client that
    // sends their token and holds their refresh cookie. The user has no Steam account.
    public async Task<HttpClient> RegisteredClientAsync(string name, bool withEmail = true)
    {
        var client = CreateHttpsClient();
        var response = await client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
        {
            Username = name,
            Email = withEmail ? EmailOf(name) : null,
            Password = Password
        });
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return client;
    }

    // Runs both steps of a Steam sign-in on this client, as if Steam confirmed steamId, and returns the session.
    public static async Task<AuthResponseDto> SignInThroughSteamAsync(HttpClient client, string steamId)
    {
        var complete = await client.PostAsJsonAsync("/api/Auth/steam/complete", await SteamReplyAsync(client, steamId));
        complete.EnsureSuccessStatusCode();
        return (await complete.Content.ReadFromJsonAsync<AuthResponseDto>())!;
    }

    // Starts a Steam sign-in on this client and returns the reply Steam would send back for steamId.
    public static async Task<CompleteSteamSignInDto> SteamReplyAsync(HttpClient client, string steamId, string returnUrl = LoginPage)
    {
        var start = await client.PostAsJsonAsync("/api/Auth/steam", new StartSteamSignInDto { ReturnUrl = returnUrl });
        start.EnsureSuccessStatusCode();
        return SteamReply((await start.Content.ReadFromJsonAsync<SteamSignInStartedDto>())!, steamId);
    }

    // The reply Steam would send back for steamId to a sign-in that was started.
    public static CompleteSteamSignInDto SteamReply(SteamSignInStartedDto started, string steamId)
    {
        var returnTo = Uri.UnescapeDataString(new Uri(started.RedirectUrl).Query.Split("openid.return_to=")[1].Split('&')[0]);

        return new CompleteSteamSignInDto
        {
            Parameters = new Dictionary<string, string>
            {
                ["openid.mode"] = "id_res",
                ["openid.return_to"] = returnTo,
                ["openid.claimed_id"] = ClaimedIdSteamOpenIdVerifier.ClaimedIdPrefix + steamId
            }
        };
    }

    // The manager makes an invite link and the joiner uses it, so the joiner is on the team as a Player.
    public static async Task JoinTeamAsync(HttpClient manager, HttpClient joiner, int teamId)
    {
        var created = await manager.PostAsync($"/api/Teams/{teamId}/invites", null);
        created.EnsureSuccessStatusCode();
        var link = await created.Content.ReadFromJsonAsync<CreatedInviteDto>();
        (await joiner.PostAsync($"/api/Teams/join/{link!.Token}", null)).EnsureSuccessStatusCode();
    }

    public const string JwtKey = "test-signing-key-that-is-long-enough-for-hs256";

    protected override void Dispose(bool disposing)
    {
        if (disposing && _ownsDatabase && TestPostgres.Server is not null)
        {
            using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connectionString).Options);
            context.Database.EnsureDeleted();
        }
        base.Dispose(disposing);
        if (disposing)
            _keepAlive?.Dispose();
    }
}
