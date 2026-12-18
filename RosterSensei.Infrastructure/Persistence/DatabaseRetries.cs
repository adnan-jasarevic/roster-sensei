using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace RosterSensei.Infrastructure.Persistence;

// Neon suspends the database when it's idle and drops connections now and then, so a request can hit a
// connection that's gone or a database that is still starting. Those failures are retried from the start of
// the operation (a single query, a SaveChanges, or a whole transaction) instead of ending in a 500.
//
// A retry must never apply a write twice. Two cases can't be told apart from a lost connection:
// a COMMIT whose reply never arrived, and a transaction that already saved part of its work. In both,
// the operation isn't retried and the error goes up as before.
public static class DatabaseRetries
{
    public const int RetryCount = 3;
    public static readonly TimeSpan RetryDelayCap = TimeSpan.FromSeconds(5);

    // Not marked transient by Npgsql, but sent when Neon suspends or restarts the compute under an open connection.
    private static readonly string[] ExtraRetryCodes = ["57P01", "57P02", "57P03"];

    // Another request won the race. Retried by the execution strategy when they come from a single statement,
    // but inside a transaction the repositories report them as a conflict, as they always have.
    private static readonly string[] RaceCodes = ["40001", "40P01"];

    public static TBuilder UseRosterSenseiPostgres<TBuilder>(this TBuilder options, string? connectionString)
        where TBuilder : DbContextOptionsBuilder
    {
        options.UseNpgsql(connectionString, npgsql => npgsql.ExecutionStrategy(deps => new RetryStrategy(deps)));
        options.AddInterceptors(WriteGuard.Instance);
        // The model is built ahead of time (CompiledModel/), which saves seconds on every start on a small CPU.
        // Not for the dotnet ef tools, which have to see the model as the code describes it to add migrations.
        // After changing the model, run: dotnet ef dbcontext optimize (see CompiledModel/README.md).
        if (!EF.IsDesignTime)
            options.UseModel(CompiledModel.AppDbContextModel.Instance);
        return options;
    }

    // Runs an operation that opens its own transaction. With retries on, EF Core only allows transactions
    // inside the execution strategy, so the whole operation is what gets retried. Inside another operation
    // (a repository write that joins a manager write) it just runs, and the outer one decides.
    public static async Task<T> RunWithRetriesAsync<T>(this DbContext context, Func<Task<T>> operation)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        if (!strategy.RetriesOnFailure)
            return await operation();

        // Entities the failed attempt added are still tracked as Added. If the next attempt adds new
        // instances, both would be inserted, so they're dropped first. Ones added before the operation stay.
        var addedBefore = AddedEntities(context).ToHashSet(ReferenceEqualityComparer.Instance);
        var attempt = 0;
        return await strategy.ExecuteAsync(async () =>
        {
            if (attempt++ > 0)
            {
                foreach (var entity in AddedEntities(context).Where(e => !addedBefore.Contains(e)).ToList())
                    context.Entry(entity).State = EntityState.Detached;
            }
            return await operation();
        });
    }

    private static IEnumerable<object> AddedEntities(DbContext context) =>
        context.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity);

    // A failure of the connection itself, not of the data. Repositories let these through so the
    // execution strategy can retry, instead of turning them into a conflict or a "not found".
    public static bool IsConnectionFailure(this Exception exception)
    {
        for (var ex = exception; ex != null; ex = ex.InnerException)
        {
            switch (ex)
            {
                case PostgresException pg:
                    return ExtraRetryCodes.Contains(pg.SqlState) || (pg.IsTransient && !RaceCodes.Contains(pg.SqlState));
                case NpgsqlException npgsql:
                    return npgsql.IsTransient;
                case TimeoutException:
                    return true;
            }
        }
        return false;
    }

    private sealed class RetryStrategy : NpgsqlRetryingExecutionStrategy
    {
        public RetryStrategy(ExecutionStrategyDependencies dependencies)
            : base(dependencies, RetryCount, RetryDelayCap, ExtraRetryCodes)
        {
        }

        private DbContext Context => Dependencies.CurrentContext.Context;

        protected override void OnFirstExecution()
        {
            base.OnFirstExecution();
            WriteGuard.Reset(Context);
        }

        protected override void OnRetry()
        {
            base.OnRetry();
            WriteGuard.Reset(Context);
        }

        protected override bool ShouldRetryOn(Exception exception) =>
            !WriteGuard.WriteMayHaveLanded(Context) && base.ShouldRetryOn(exception);
    }

    // Notes, per context, when the current attempt has saved changes or sent a COMMIT. After that a retry
    // could repeat work: saved entities are already marked unchanged with their new keys, and a commit
    // that lost its reply may have gone through.
    private sealed class WriteGuard : ISaveChangesInterceptor, IDbTransactionInterceptor
    {
        public static readonly WriteGuard Instance = new();

        // Weak keys: an entry goes away with its context, so nothing is kept alive past the request.
        private static readonly ConditionalWeakTable<DbContext, StrongBox<bool>> Landed = new();

        public static void Reset(DbContext context) => Landed.GetOrCreateValue(context).Value = false;

        public static bool WriteMayHaveLanded(DbContext context) =>
            Landed.TryGetValue(context, out var landed) && landed.Value;

        private static void Mark(DbContext? context)
        {
            if (context != null)
                Landed.GetOrCreateValue(context).Value = true;
        }

        public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
        {
            Mark(eventData.Context);
            return result;
        }

        public ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            Mark(eventData.Context);
            return ValueTask.FromResult(result);
        }

        public InterceptionResult TransactionCommitting(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result)
        {
            Mark(eventData.Context);
            return result;
        }

        public ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Mark(eventData.Context);
            return ValueTask.FromResult(result);
        }
    }
}
