using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;

namespace RosterSensei.Infrastructure.Persistence;

public static class TransactionExtensions
{
    // Starts a transaction, or returns null when one is already open (for example a manager write),
    // so the caller's statements join it. The caller commits only a transaction it started.
    public static async Task<IDbContextTransaction?> BeginOrJoinTransactionAsync(this DatabaseFacade database, IsolationLevel? isolationLevel = null)
    {
        if (database.CurrentTransaction != null)
            return null;

        return isolationLevel is { } level
            ? await database.BeginTransactionAsync(level)
            : await database.BeginTransactionAsync();
    }
}
