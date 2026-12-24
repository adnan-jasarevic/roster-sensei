using RosterSensei.Application.Common;
using RosterSensei.Application.Interfaces;
using RosterSensei.Application.Services;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Identity;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Infrastructure.Steam;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RosterSensei.Tests.Infrastructure;

// A throwaway database built from the real AppDbContext model, so the services run against the real
// repositories, unique indexes and transactions. In-memory SQLite, or Postgres when TEST_POSTGRES is set
// (see TestPostgres). Each test class instance gets its own.
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection? _connection;
    private readonly string? _postgres = TestPostgres.Server is null ? null : TestPostgres.NewDatabase();

    public TestDatabase()
    {
        if (_postgres is null)
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();
        }

        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public AppDbContext CreateContext(params IInterceptor[] interceptors) => new(_postgres is null
        ? new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection!).AddInterceptors(interceptors).Options
        : new DbContextOptionsBuilder<AppDbContext>().UseRosterSenseiPostgres(_postgres).AddInterceptors(interceptors).Options);

    // The Postgres connection string, or null on SQLite.
    public string? PostgresConnectionString => _postgres;

    // Runs once, just before the next manager write starts, as if another request changed the team
    // between the service's own role check and its save.
    public Action? BeforeNextManagerWrite { get; set; }

    private ITeamRepository Teams(AppDbContext context) =>
        RaceTeamRepository.Wrap(new TeamRepository(context), () =>
        {
            var action = BeforeNextManagerWrite;
            BeforeNextManagerWrite = null;
            action?.Invoke();
        });

    public void SetRole(int teamId, string userId, TeamRole role)
    {
        using var context = CreateContext();
        context.TeamMembers.Single(m => m.TeamId == teamId && m.UserId == userId).Role = role;
        context.SaveChanges();
    }

    public void RemoveMember(int teamId, string userId)
    {
        using var context = CreateContext();
        context.TeamMembers.Remove(context.TeamMembers.Single(m => m.TeamId == teamId && m.UserId == userId));
        context.SaveChanges();
    }

    // Services get a fresh context each time, like one HTTP request in the API.
    public TeamService TeamService()
    {
        var context = CreateContext();
        return new TeamService(Teams(context), new FakeIdentityService(context), Time);
    }

    // Steam stand-ins shared by every service this database hands out.
    public FakeSteamOpenIdVerifier SteamOpenId { get; } = new();
    public FakeSteamProfiles SteamProfiles { get; } = new();
    public FakeTime Time { get; } = new();
    public FakeDemoImportSwitch DemoImportSwitch { get; } = new();
    public const string FrontendOrigin = "http://localhost:5173";

    // Keys for this test database only, shared by every store it hands out, like API instances sharing a key ring.
    private readonly Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider _protection = new();

    public SteamSignInStateStore SteamStates() => new(CreateContext(), _protection, Time);

    public RefreshTokenStore RefreshTokens(RosterSensei.Infrastructure.Services.AuthTokenSettings? settings = null) =>
        new(CreateContext(), settings ?? new RosterSensei.Infrastructure.Services.AuthTokenSettings(), Time);

    public int UsedSteamSignIns()
    {
        using var context = CreateContext();
        return context.UsedSteamSignIns.Count();
    }

    public SteamProfileRefresher SteamProfileRefresher()
    {
        var context = CreateContext();
        return new SteamProfileRefresher(context, SteamProfiles, new UserRepository(context, new Microsoft.AspNetCore.Identity.UpperInvariantLookupNormalizer()), new SteamSignInStateStore(context, _protection, Time), Time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SteamProfileRefresher>.Instance);
    }

    public DemoImportService DemoImportService()
    {
        var context = CreateContext();
        return new DemoImportService(new MatchRepository(context), Teams(context), new DemoImportRepository(context), new FakeIdentityService(context), DemoImportSwitch, Time, Notifier(context));
    }

    public void SetSteamId(string userId, string steamId, bool verified = true)
    {
        using var context = CreateContext();
        var user = context.Users.Single(u => u.Id == userId);
        user.SteamId = steamId;
        user.SteamVerified = verified;
        context.SaveChanges();
    }

    public MatchService MatchService()
    {
        var context = CreateContext();
        return new MatchService(new MatchRepository(context), Teams(context), new FakeIdentityService(context), Notifier(context));
    }

    public OpponentService OpponentService()
    {
        var context = CreateContext();
        return new OpponentService(new OpponentRepository(context), Teams(context));
    }

    public StratbookService StratbookService()
    {
        var context = CreateContext();
        return new StratbookService(new StratRepository(context), Teams(context));
    }

    public TeamEventService EventService()
    {
        var context = CreateContext();
        return new TeamEventService(new TeamEventRepository(context), Teams(context), Notifier(context));
    }

    public TeamEventTypeService EventTypeService()
    {
        var context = CreateContext();
        return new TeamEventTypeService(new TeamEventTypeRepository(context), Teams(context));
    }

    public CalendarImportService CalendarImportService()
    {
        var context = CreateContext();
        return new CalendarImportService(new TeamEventRepository(context), new TeamEventTypeRepository(context), Teams(context));
    }

    public FakeCalendarFetcher CalendarFetcher { get; } = new();
    public CalendarReadGate CalendarReadGate { get; } = new();

    public CalendarFeedService CalendarFeedService()
    {
        var context = CreateContext();
        var import = new CalendarImportService(new TeamEventRepository(context), new TeamEventTypeRepository(context), Teams(context));
        return new CalendarFeedService(new CalendarFeedRepository(context), new TeamEventRepository(context), Teams(context),
            CalendarFetcher, new RosterSensei.Infrastructure.Calendars.IcsCalendarReader(), new FakeLinkProtector(), import, CalendarReadGate, Time);
    }

    public TeamOffDayService OffDayService()
    {
        var context = CreateContext();
        return new TeamOffDayService(new TeamOffDayRepository(context), Teams(context));
    }

    public AvailabilityService AvailabilityService()
    {
        var context = CreateContext();
        return new AvailabilityService(new AvailabilityRepository(context), Teams(context), Time);
    }

    private TeamNotifier Notifier(AppDbContext context) => new(new NotificationRepository(context), Time);

    public NotificationService NotificationService() => new(new NotificationRepository(CreateContext()), Time);

    public AvailabilityReminderService ReminderService()
    {
        var context = CreateContext();
        return new AvailabilityReminderService(new NotificationRepository(context), new AvailabilityRepository(context), Teams(context), Time);
    }

    public MapPoolService MapPoolService()
    {
        var context = CreateContext();
        return new MapPoolService(new MapRatingRepository(context), Teams(context));
    }

    // The ID of the team's type made from the given premade type.
    public int TypeId(int teamId, EventTypePreset preset)
    {
        using var context = CreateContext();
        return context.TeamEventTypes.Where(t => t.TeamId == teamId && t.Preset == preset).Select(t => t.Id).Single();
    }

    public AccountService AccountService() =>
        new(new UserRepository(CreateContext(), new Microsoft.AspNetCore.Identity.UpperInvariantLookupNormalizer()), SteamProfiles, Time);

    public FakeActiveUsers ActiveUsers { get; } = new();

    public RosterSensei.Infrastructure.Services.AccountDataService AccountDataService() => new(CreateContext(), ActiveUsers, Time);

    public string AddUser(string name)
    {
        using var context = CreateContext();
        var user = new AppUser
        {
            Id = name,
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = EmailOf(name),
            NormalizedEmail = EmailOf(name).ToUpperInvariant()
        };
        context.Users.Add(user);
        context.SaveChanges();
        return user.Id;
    }

    public static string EmailOf(string name) => $"{name}@example.com";

    // Creates a team owned by ownerId, who is also its Captain, like a team made in the app.
    public int AddTeam(string ownerId, params (string UserId, TeamRole Role)[] members) =>
        AddTeam(ownerId, TeamRole.Captain, members);

    // Creates a team owned by ownerId in ownerRole, with the other members added directly in the given roles.
    public int AddTeam(string ownerId, TeamRole ownerRole, params (string UserId, TeamRole Role)[] members)
    {
        using var context = CreateContext();
        var team = new Team { Name = $"Team of {ownerId}", OwnerId = ownerId, EventTypes = EventTypeCatalog.CreateDefaults() };
        team.Members.Add(new TeamMember { UserId = ownerId, Role = ownerRole });
        foreach (var (userId, role) in members)
            team.Members.Add(new TeamMember { UserId = userId, Role = role });

        context.Teams.Add(team);
        context.SaveChanges();
        return team.Id;
    }

    public TeamRole? RoleOf(int teamId, string userId)
    {
        using var context = CreateContext();
        return context.TeamMembers
            .Where(m => m.TeamId == teamId && m.UserId == userId)
            .Select(m => (TeamRole?)m.Role)
            .FirstOrDefault();
    }

    public string OwnerOf(int teamId)
    {
        using var context = CreateContext();
        return context.Teams.Where(t => t.Id == teamId).Select(t => t.OwnerId).Single();
    }

    public void Dispose()
    {
        if (_connection is not null)
        {
            _connection.Dispose();
            return;
        }

        using var context = CreateContext();
        context.Database.EnsureDeleted();
    }

    private sealed class FakeIdentityService : IIdentityService
    {
        private readonly AppDbContext _context;

        public FakeIdentityService(AppDbContext context) => _context = context;

        public Task<string> GetUsernameByIdAsync(string userId) =>
            Task.FromResult(_context.Users.FirstOrDefault(u => u.Id == userId)?.UserName ?? "Unknown");

        public Task<Dictionary<string, string>> GetUsernamesByIdsAsync(IEnumerable<string> userIds)
        {
            var ids = userIds.ToList();
            return Task.FromResult(_context.Users
                .Where(u => ids.Contains(u.Id))
                .ToDictionary(u => u.Id, u => u.UserName ?? string.Empty));
        }

        public Task<Dictionary<string, SteamAccountLink>> GetUserIdsBySteamIdsAsync(IEnumerable<string> steamIds)
        {
            var ids = steamIds.ToList();
            return Task.FromResult(_context.Users
                .Where(u => u.SteamId != null && ids.Contains(u.SteamId))
                .ToDictionary(u => u.SteamId!, u => new SteamAccountLink(u.Id, u.SteamVerified)));
        }
    }
}
