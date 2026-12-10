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

    // Registers and logs in a user, and returns a client that sends their token and holds their refresh cookie.
    public async Task<HttpClient> SignedInClientAsync(string name)
    {
        var client = CreateHttpsClient();
        var register = await client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
        {
            Email = EmailOf(name),
            Username = name,
            Password = Password
        });
        register.EnsureSuccessStatusCode();

        var login = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto { Email = EmailOf(name), Password = Password });
        login.EnsureSuccessStatusCode();
        var auth = await login.Content.ReadFromJsonAsync<AuthResponseDto>();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    public const string Password = "Str0ng!Passw0rd";
    public const string JwtKey = "test-signing-key-that-is-long-enough-for-hs256";

    public static string EmailOf(string name) => $"{name}@example.com";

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
