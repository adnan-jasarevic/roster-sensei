using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Persistence;
using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// Connections that die under a request (Neon suspending the database, a dropped socket) are retried, and a
// write is never applied twice. The connection is killed for real with pg_terminate_backend, so these only
// do something on Postgres; on SQLite there is no retry policy and the tests return early.
public class DatabaseRetryTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _captain;
    private readonly int _teamId;

    public DatabaseRetryTests()
    {
        _captain = _db.AddUser("captain");
        _teamId = _db.AddTeam(_captain);
    }

    public void Dispose() => _db.Dispose();

    private bool OnPostgres => _db.PostgresConnectionString is not null;

    private int MatchCount(string opponent)
    {
        using var context = _db.CreateContext();
        return context.Matches.Count(m => m.TeamId == _teamId && m.OpponentName == opponent);
    }

    private Match NewMatch(string opponent) => new()
    {
        TeamId = _teamId,
        OpponentName = opponent,
        ScheduledDate = DateTime.UtcNow.AddDays(1),
        Status = MatchStatus.Scheduled
    };

    [Fact]
    public async Task Read_is_retried_when_its_connection_drops()
    {
        if (!OnPostgres)
            return;

        var killer = new ConnectionKiller(_db.PostgresConnectionString!, sql => sql.Contains("FROM \"Teams\""));
        await using var context = _db.CreateContext(killer);

        var teams = await new TeamRepository(context).GetTeamsByUserIdAsync(_captain);

        Assert.Equal(1, killer.Kills);
        Assert.Single(teams);
    }

    [Fact]
    public async Task Manager_write_is_retried_when_its_connection_drops_before_saving()
    {
        if (!OnPostgres)
            return;

        // Dies on the INSERT, so the first attempt saves nothing and the whole transaction runs again.
        var killer = new ConnectionKiller(_db.PostgresConnectionString!, sql => sql.Contains("INSERT INTO \"Matches\""));
        await using var context = _db.CreateContext(killer);
        var matches = new MatchRepository(context);

        var write = await new TeamRepository(context).WriteAsManagerAsync(_teamId, _captain, () => matches.AddAsync(NewMatch("Retried")));

        Assert.Equal(1, killer.Kills);
        Assert.True(write.Done);
        Assert.Equal(1, MatchCount("Retried"));
    }

    [Fact]
    public async Task Team_create_is_retried_once_and_still_checks_the_team_limit()
    {
        if (!OnPostgres)
            return;

        var killer = new ConnectionKiller(_db.PostgresConnectionString!, sql => sql.Contains("INSERT INTO \"Teams\""));
        await using var context = _db.CreateContext(killer);
        var team = new Team { Name = "Retried team", OwnerId = _captain };
        team.Members.Add(new TeamMember { UserId = _captain, Role = TeamRole.Captain });

        Assert.Equal(WriteOutcome.Done, await new TeamRepository(context).AddOwnedTeamAsync(team, maxOwnedTeams: 3));

        Assert.Equal(1, killer.Kills);
        await using var check = _db.CreateContext();
        Assert.Equal(1, check.Teams.Count(t => t.Name == "Retried team"));
        Assert.Equal(1, check.TeamMembers.Count(m => m.TeamId == team.Id));
    }

    [Fact]
    public async Task Plain_save_is_retried_when_its_connection_drops()
    {
        if (!OnPostgres)
            return;

        var killer = new ConnectionKiller(_db.PostgresConnectionString!, sql => sql.Contains("INSERT INTO \"Matches\""));
        await using var context = _db.CreateContext(killer);

        await new MatchRepository(context).AddAsync(NewMatch("Plain"));

        Assert.Equal(1, killer.Kills);
        Assert.Equal(1, MatchCount("Plain"));
    }

    [Fact]
    public async Task Write_is_not_retried_once_its_commit_was_sent()
    {
        if (!OnPostgres)
            return;

        // The commit's reply is lost. The write may or may not have landed, so running it again could save
        // it twice; the error goes up instead.
        var killer = new ConnectionKiller(_db.PostgresConnectionString!, killOnCommit: true);
        await using var context = _db.CreateContext(killer);
        var matches = new MatchRepository(context);

        await Assert.ThrowsAnyAsync<Exception>(() =>
            new TeamRepository(context).WriteAsManagerAsync(_teamId, _captain, () => matches.AddAsync(NewMatch("Once"))));

        Assert.Equal(1, killer.Kills);
        Assert.Equal(0, MatchCount("Once"));
    }

    [Fact]
    public async Task Write_is_not_retried_after_part_of_it_was_saved()
    {
        if (!OnPostgres)
            return;

        // The first save went through inside the transaction, then the connection died. Retrying would add
        // the first match again with the key it already got, so the error goes up and the rollback leaves nothing.
        var killer = new ConnectionKiller(_db.PostgresConnectionString!, sql => sql.Contains("INSERT INTO \"Matches\""), skip: 1);
        await using var context = _db.CreateContext(killer);
        var matches = new MatchRepository(context);

        await Assert.ThrowsAnyAsync<Exception>(() =>
            new TeamRepository(context).WriteAsManagerAsync(_teamId, _captain, async () =>
            {
                await matches.AddAsync(NewMatch("First"));
                return await matches.AddAsync(NewMatch("Second"));
            }));

        Assert.Equal(1, killer.Kills);
        Assert.Equal(0, MatchCount("First"));
        Assert.Equal(0, MatchCount("Second"));
    }

    [Fact]
    public void Lost_races_still_count_as_conflicts_and_not_as_connection_failures()
    {
        Assert.False(new PostgresException("could not serialize access", "ERROR", "ERROR", "40001").IsConnectionFailure());
        Assert.False(new PostgresException("deadlock detected", "ERROR", "ERROR", "40P01").IsConnectionFailure());
        Assert.False(new PostgresException("duplicate key", "ERROR", "ERROR", "23505").IsConnectionFailure());
        Assert.False(new DbUpdateException("duplicate", new PostgresException("duplicate key", "ERROR", "ERROR", "23505")).IsConnectionFailure());

        Assert.True(new PostgresException("terminating connection due to administrator command", "FATAL", "FATAL", "57P01").IsConnectionFailure());
        Assert.True(new NpgsqlException("Exception while reading from stream", new IOException()).IsConnectionFailure());
        Assert.True(new DbUpdateException("save failed", new NpgsqlException("Exception while writing to stream", new IOException())).IsConnectionFailure());
    }

    // Kills the connection's own server process just before the first matching command (after skipping
    // `skip` matches) or just before the first commit, like Neon dropping it.
    private sealed class ConnectionKiller : DbCommandInterceptor, IDbTransactionInterceptor
    {
        private readonly string _connectionString;
        private readonly Func<string, bool>? _matches;
        private readonly bool _killOnCommit;
        private int _skip;

        public ConnectionKiller(string connectionString, Func<string, bool>? matches = null, int skip = 0, bool killOnCommit = false)
        {
            _connectionString = connectionString;
            _matches = matches;
            _skip = skip;
            _killOnCommit = killOnCommit;
        }

        public int Kills { get; private set; }

        private async Task KillAsync(DbConnection? connection)
        {
            Kills++;
            var pid = ((NpgsqlConnection)connection!).ProcessID;
            await using var admin = new NpgsqlConnection(_connectionString);
            await admin.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT pg_terminate_backend(@pid)", admin);
            command.Parameters.AddWithValue("pid", pid);
            await command.ExecuteScalarAsync();
        }

        private async Task BeforeCommandAsync(DbCommand command)
        {
            if (Kills > 0 || _matches is null || !_matches(command.CommandText))
                return;
            if (_skip-- > 0)
                return;
            await KillAsync(command.Connection);
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await BeforeCommandAsync(command);
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await BeforeCommandAsync(command);
            return result;
        }

        public async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (_killOnCommit && Kills == 0)
                await KillAsync(transaction.Connection);
            return result;
        }
    }
}
