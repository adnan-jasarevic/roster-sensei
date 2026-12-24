using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace RosterSensei.Tests.Api;

// Calendar and invite links work like passwords, so their secret may not end up in the logs.
public class RequestLoggingApiTests
{
    [Theory]
    [InlineData("/api/calendar/s3cret-token.ics", "/api/calendar/***")]
    [InlineData("/api/Teams/join/s3cret-token", "/api/Teams/join/***")]
    public async Task The_secret_of_a_link_is_not_logged(string path, string logged)
    {
        var logs = new RecordingLogs();
        using var api = new ApiFactory(configureServices: services => services.AddSingleton<ILoggerProvider>(logs));

        var response = await api.CreateHttpsClient().GetAsync(path);

        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized);
        Assert.Contains(logs.Lines, line => line.Contains($"HTTP GET {logged} responded"));
        Assert.DoesNotContain(logs.Lines, line => line.Contains("s3cret-token"));
    }

    // Every line with its scopes, like the JSON console on the server writes them.
    private sealed class RecordingLogs : ILoggerProvider, ISupportExternalScope
    {
        private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        public void Dispose()
        {
        }

        private sealed class Logger(RecordingLogs logs) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => logs._scopes.Push(state);

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var parts = new List<string> { formatter(state, exception) };
                logs._scopes.ForEachScope((scope, list) => list.Add(scope?.ToString() ?? string.Empty), parts);
                logs.Lines.Enqueue(string.Join(" | ", parts));
            }
        }
    }
}
