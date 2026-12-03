using Npgsql;

namespace RosterSensei.Tests.Infrastructure;

// With TEST_POSTGRES set to a connection string, each test database is a new Postgres database on that
// server (CI does this, so the queries also run on the database production uses). Without it, tests use
// in-memory SQLite.
public static class TestPostgres
{
    public static string? Server =>
        Environment.GetEnvironmentVariable("TEST_POSTGRES") is { Length: > 0 } value ? value : null;

    public static string NewDatabase() =>
        new NpgsqlConnectionStringBuilder(Server) { Database = $"rs_test_{Guid.NewGuid():N}" }.ConnectionString;
}
