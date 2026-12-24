using RosterSensei.Application.Common;
using RosterSensei.Application.Interfaces;
using RosterSensei.Application.Services;
using RosterSensei.Infrastructure.Identity;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Infrastructure.Steam;
using RosterSensei.Infrastructure.Services;
using RosterSensei.Api.Auth;
using RosterSensei.Api.Health;
using RosterSensei.Api.Hosting;
using RosterSensei.Api.Middleware;
using RosterSensei.Api.RateLimiting;
using RosterSensei.Infrastructure.Calendars;
using FluentValidation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Security.Claims;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// HMAC-SHA256 needs a key of at least 256 bits; fail at startup instead of on the first login.
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key is missing or shorter than 32 bytes. Set it with: " +
        "dotnet user-secrets set \"Jwt:Key\" \"<at least 32 random characters>\" --project RosterSensei.Api");
}

// In Production, also refuse other settings that are only safe on a developer's machine.
ProductionConfigChecks.ThrowIfUnsafe(builder.Configuration, builder.Environment);

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    // Kestrel's default is 30 MB, too much for a small server. An endpoint that needs more sets [RequestSizeLimit].
    options.Limits.MaxRequestBodySize = 1_000_000;
});

// Crash reports to Sentry when Sentry:Dsn is set.
builder.AddErrorReporting();

// CORS: only the frontend origins listed under Cors:AllowedOrigins may call the API. Credentials are allowed so
// the browser stores and sends the refresh cookie on login, refresh and logout.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(p =>
        p.WithOrigins(allowedOrigins)
         .AllowAnyMethod()
         .AllowAnyHeader()
         .AllowCredentials()
         .WithExposedHeaders("Retry-After", CorrelationIdMiddleware.HeaderName)
         .SetPreflightMaxAge(TimeSpan.FromMinutes(10)));
});

// Behind a reverse proxy or load balancer, the client's IP (for rate limits and logs) and the original scheme
// (for the HTTPS redirect) come from X-Forwarded-For and X-Forwarded-Proto, trusted only from the proxies
// listed under ForwardedHeaders.
var forwardedHeaders = builder.Configuration.GetSection("ForwardedHeaders");
var useForwardedHeaders = forwardedHeaders.GetValue<bool>("Enabled");
if (useForwardedHeaders)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = forwardedHeaders.GetValue("ForwardLimit", 1);
        foreach (var proxy in forwardedHeaders.GetSection("KnownProxies").Get<string[]>() ?? [])
            options.KnownProxies.Add(IPAddress.Parse(proxy));
        foreach (var network in forwardedHeaders.GetSection("KnownNetworks").Get<string[]>() ?? [])
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    });
}

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(builder.Configuration.GetValue("Hsts:MaxAgeDays", 365));
    options.IncludeSubDomains = builder.Configuration.GetValue("Hsts:IncludeSubDomains", false);
    options.Preload = builder.Configuration.GetValue("Hsts:Preload", false);
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseRosterSenseiPostgres(builder.Configuration.GetConnectionString("DefaultConnection")));

// Users sign in through Steam, or with a password. UserName is the display name, which starts as the Steam
// name, so any characters are allowed (DisplayName checks what's sensible). An email is optional, so
// Identity's own email check (which would require one) is off; the unique index on it still applies.
// Passwords only need a length (see PasswordRules). Too many wrong ones in a row lock the account for a while.
builder.Services.AddIdentity<AppUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = false;
        options.User.AllowedUserNameCharacters = string.Empty;
        options.Password.RequiredLength = PasswordRules.MinLength;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = builder.Configuration.GetValue("Lockout:MaxFailedAttempts", 5);
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(builder.Configuration.GetValue("Lockout:Minutes", 15));
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

// Data Protection keys live in the database, not in the container. Render throws the file system away on
// every restart and deploy, so keys kept there would be replaced each time and anything protected with the
// old ones (Identity tokens, antiforgery, protected cookies) would stop working. The fixed application name
// keeps the key ring the same no matter which path or instance the app runs from. When two instances start
// together and both create a key, both rows are kept and either key can read what the other protected.
builder.Services.AddDataProtection()
    .SetApplicationName("RosterSensei")
    .PersistKeysToDbContext<AppDbContext>();


builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        // The default is 5 minutes, which would stretch a 15-minute token by a third.
        ClockSkew = TimeSpan.FromSeconds(builder.Configuration.GetValue("Jwt:ClockSkewSeconds", 30))
    };

    // An access token outlives a deleted account by up to its lifetime, so each request checks the account still exists.
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            var activeUsers = context.HttpContext.RequestServices.GetRequiredService<IActiveUsers>();
            if (userId == null || !await activeUsers.IsActiveAsync(userId, context.HttpContext.RequestAborted))
                context.Fail("The account no longer exists.");
        }
    };
});
builder.Services.AddSingleton<IActiveUsers, ActiveUsers>();

// Short-lived access tokens plus rotating refresh tokens (see AuthService and RefreshTokenStore).
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton(AuthTokenSettings.From(builder.Configuration));
builder.Services.AddSingleton<RefreshTokenCookie>();
builder.Services.AddSingleton<SteamSignInCookie>();
builder.Services.AddScoped<RefreshTokenStore>();
builder.Services.AddHostedService<RefreshTokenCleanupService>();

builder.Services.AddRosterSenseiRateLimits(builder.Configuration);
builder.Services.AddRosterSenseiHealthChecks();
// Production instances warm themselves up before /health reports them healthy (see StartupWarmUp).
var warmUp = builder.Configuration.GetValue("StartupWarmUp:Enabled", builder.Environment.IsProduction());
builder.Services.AddSingleton(_ => new StartupWarmUpState(pending: warmUp));
if (warmUp)
    builder.Services.AddHostedService<StartupWarmUp>();

builder.Services.AddControllers(options =>
{
    options.Filters.Add<RosterSensei.Api.Filters.ValidationFilter>();
});

builder.Services.AddValidatorsFromAssemblyContaining<RosterSensei.Application.DTOs.CreateTeamDto>();

builder.Services.AddExceptionHandler<RosterSensei.Api.Middleware.GlobalExceptionHandler>();
builder.Services.AddProblemDetails();


builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddScoped<ITeamRepository, TeamRepository>();
builder.Services.AddScoped<ITeamService, TeamService>();
builder.Services.AddScoped<IIdentityService, IdentityService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IMatchRepository, MatchRepository>();
builder.Services.AddScoped<IMatchService, MatchService>();
builder.Services.AddScoped<IOpponentRepository, OpponentRepository>();
builder.Services.AddScoped<IOpponentService, OpponentService>();
builder.Services.AddScoped<IStratRepository, StratRepository>();
builder.Services.AddScoped<IStratbookService, StratbookService>();
builder.Services.AddScoped<IDemoImportRepository, DemoImportRepository>();
builder.Services.AddScoped<IDemoImportService, DemoImportService>();
// DemoImport:Paused turns demo import off for every team, for example after a CS2 update breaks the demo reader.
builder.Services.AddSingleton<IDemoImportSwitch, RosterSensei.Infrastructure.Services.ConfigurationDemoImportSwitch>();
builder.Services.AddScoped<ITeamEventRepository, TeamEventRepository>();
builder.Services.AddScoped<ITeamEventService, TeamEventService>();
builder.Services.AddScoped<ICalendarImportService, CalendarImportService>();
builder.Services.AddScoped<ICalendarFeedService, CalendarFeedService>();
builder.Services.AddScoped<ICalendarFeedRepository, CalendarFeedRepository>();
builder.Services.AddSingleton<ICalendarReader, IcsCalendarReader>();
builder.Services.AddSingleton<ICalendarLinkProtector, CalendarLinkProtector>();
builder.Services.AddScoped<ICalendarSubscriptionService, CalendarSubscriptionService>();
builder.Services.AddScoped<ICalendarSubscriptionRepository, CalendarSubscriptionRepository>();
builder.Services.AddSingleton<ICalendarTokenProtector, CalendarTokenProtector>();
builder.Services.AddSingleton<ICalendarFetcher, CalendarFetcher>();
builder.Services.AddSingleton<CalendarReadGate>();
// Pooled through the factory, so connections are reused and released instead of piling up. No request
// logging: the default logs each request's full address, and a calendar link is a secret.
builder.Services.AddHttpClient(CalendarFetcher.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(CalendarFetcher.CreateHandler)
    .RemoveAllLoggers();
builder.Services.AddScoped<ITeamEventTypeRepository, TeamEventTypeRepository>();
builder.Services.AddScoped<ITeamEventTypeService, TeamEventTypeService>();
builder.Services.AddScoped<ITeamOffDayRepository, TeamOffDayRepository>();
builder.Services.AddScoped<ITeamOffDayService, TeamOffDayService>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<ISteamUserAccounts, SteamUserAccounts>();
builder.Services.AddScoped<ISteamSignInService, SteamSignInService>();
builder.Services.AddScoped<IAccountDataService, AccountDataService>();
// Steam sign-in returns to the same frontend origins CORS allows. Names and avatars come from public
// Steam profiles, so no Steam Web API key is needed.
builder.Services.AddSteam(allowedOrigins);
builder.Services.AddScoped<IMapRatingRepository, MapRatingRepository>();
builder.Services.AddScoped<IMapPoolService, MapPoolService>();
builder.Services.AddScoped<IAvailabilityRepository, AvailabilityRepository>();
builder.Services.AddScoped<IAvailabilityService, AvailabilityService>();
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IAvailabilityReminderService, AvailabilityReminderService>();
builder.Services.AddScoped<ITeamNotifier, TeamNotifier>();
// Sends the weekly availability reminders and deletes old notifications.
builder.Services.AddHostedService<RosterSensei.Infrastructure.Services.AvailabilityReminderJob>();
// Anyone signed in can send feedback; only the Steam account in Feedback:AdminSteamId can read it.
builder.Services.AddSingleton(new RosterSensei.Application.Common.FeedbackSettings(builder.Configuration["Feedback:AdminSteamId"]));
builder.Services.AddScoped<IFeedbackRepository, FeedbackRepository>();
builder.Services.AddScoped<IFeedbackService, FeedbackService>();
// Usage numbers, for the same admin.
builder.Services.AddScoped<IAdminStatsRepository, AdminStatsRepository>();
builder.Services.AddScoped<IAdminStatsService, AdminStatsService>();
// Test data tools. Off unless MasterTester:Enabled is true, the environment is Development, and the user's Steam ID is listed in MasterTester:SteamIds.
builder.Services.AddScoped<IMasterTesterService, RosterSensei.Infrastructure.Services.MasterTesterService>();

var app = builder.Build();

if (useForwardedHeaders)
    app.UseForwardedHeaders();
// Behind the Cloudflare Pages proxy instead: only requests carrying its secret get through.
if (TrustedProxyMiddleware.IsEnabled(app.Configuration))
    app.UseMiddleware<TrustedProxyMiddleware>();

// The first request from outside ends a startup warm-up that is still running (see StartupWarmUp).
var warmUpState = app.Services.GetRequiredService<StartupWarmUpState>();
app.Use((context, next) =>
{
    warmUpState.OnRequest(context);
    return next(context);
});

// Outermost, so every log line and every response (errors and 429s too) has the correlation ID and headers.
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<RequestLoggingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();

if (app.Environment.IsProduction())
{
    app.UseHsts();
    // Health probes from a load balancer often come over plain HTTP inside the network; they aren't redirected.
    app.UseWhen(context => !context.Request.Path.StartsWithSegments("/health"), branch => branch.UseHttpsRedirection());
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();

app.UseAuthentication();
// After authentication, so limits per user can see who is signed in.
app.UseRateLimiter();
app.UseAuthorization();

app.MapRosterSenseiHealthChecks();
app.MapControllers();
app.Run();
