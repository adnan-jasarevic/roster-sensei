using Microsoft.Extensions.Configuration;
using RosterSensei.Api.Hosting;
using Sentry;

namespace RosterSensei.Tests;

// What leaves the API in a crash report.
public class ErrorReportingTests
{
    [Fact]
    public void Off_without_a_dsn()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sentry:Dsn"] = " ",
        }).Build();

        Assert.False(ErrorReporting.IsEnabled(config));
    }

    [Fact]
    public void A_cancelled_sign_in_check_is_not_reported()
    {
        const string jwt = "Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerHandler";

        Assert.True(ErrorReporting.IsIgnoredLogEntry(jwt, new OperationCanceledException()));
        Assert.True(ErrorReporting.IsIgnoredLogEntry(jwt, new TaskCanceledException()));
        Assert.False(ErrorReporting.IsIgnoredLogEntry(jwt, new InvalidOperationException("boom")));
        Assert.False(ErrorReporting.IsIgnoredLogEntry("RosterSensei.Api.Middleware.GlobalExceptionHandler",
            new OperationCanceledException()));
        Assert.True(ErrorReporting.IsIgnoredLogEntry("Microsoft.EntityFrameworkCore.Database.Command", null));
    }

    [Fact]
    public void Reports_carry_no_user_headers_cookies_or_query()
    {
        var sentryEvent = new SentryEvent(new InvalidOperationException("boom"))
        {
            User = new SentryUser { Id = "user-1", Email = "player@example.com", IpAddress = "203.0.113.5" },
            ServerName = "srv-123",
        };
        sentryEvent.Request.Url = "https://api.example.com/api/auth/steam/callback?openid.sig=secret";
        sentryEvent.Request.QueryString = "openid.sig=secret";
        sentryEvent.Request.Cookies = "rs_refresh=token";
        sentryEvent.Request.Headers["Authorization"] = "Bearer token";
        sentryEvent.Request.Env["REMOTE_ADDR"] = "203.0.113.5";
        sentryEvent.Request.Data = "{\"password\":\"x\"}";

        var scrubbed = ErrorReporting.Scrub(sentryEvent);

        Assert.Null(scrubbed.User.Id);
        Assert.Null(scrubbed.User.Email);
        Assert.Null(scrubbed.User.IpAddress);
        Assert.Null(scrubbed.ServerName);
        Assert.Equal("https://api.example.com/api/auth/steam/callback", scrubbed.Request.Url);
        Assert.Null(scrubbed.Request.QueryString);
        Assert.Null(scrubbed.Request.Cookies);
        Assert.Null(scrubbed.Request.Data);
        Assert.Empty(scrubbed.Request.Headers);
        Assert.Empty(scrubbed.Request.Env);
    }

    [Theory]
    [InlineData("https://api.example.com/api/calendar/s3cret.ics", "https://api.example.com/api/calendar/***")]
    [InlineData("https://api.example.com/api/Teams/join/s3cret?x=1", "https://api.example.com/api/Teams/join/***")]
    [InlineData("https://api.example.com/api/teams/4/calendar-feeds/7", "https://api.example.com/api/teams/4/calendar-feeds/7")]
    public void Reports_hide_the_secret_of_a_link(string url, string expected)
    {
        var sentryEvent = new SentryEvent();
        sentryEvent.Request.Url = url;

        Assert.Equal(expected, ErrorReporting.Scrub(sentryEvent).Request.Url);
    }

    [Fact]
    public void Breadcrumb_urls_lose_their_query()
    {
        var breadcrumb = new Breadcrumb("GET", "http", new Dictionary<string, string>
        {
            ["url"] = "https://steamcommunity.com/openid/login?openid.sig=secret",
            ["method"] = "GET",
        }, "http.client");

        var scrubbed = ErrorReporting.Scrub(breadcrumb);

        Assert.Equal("https://steamcommunity.com/openid/login", scrubbed.Data!["url"]);
        Assert.Equal("GET", scrubbed.Data["method"]);
        Assert.Equal("http.client", scrubbed.Category);
    }

    [Fact]
    public void Breadcrumbs_without_a_url_are_left_alone()
    {
        var breadcrumb = new Breadcrumb("Something happened", "default");

        Assert.Same(breadcrumb, ErrorReporting.Scrub(breadcrumb));
    }
}
