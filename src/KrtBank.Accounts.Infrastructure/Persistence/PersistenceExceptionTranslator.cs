using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KrtBank.Accounts.Infrastructure.Persistence;

/// <summary>
/// Turns database failures that carry business meaning into the Application's coded errors,
/// so the HTTP layer maps them like any other. Applied by <see cref="AccountsDbContext.SaveChangesAsync(bool, CancellationToken)"/>. Extension point for other constraints and
/// for <see cref="DbUpdateConcurrencyException"/> (<c>account.concurrency_conflict</c>).
/// </summary>
internal static class PersistenceExceptionTranslator
{
    /// <summary>The translated exception, or null when <paramref name="exception"/> has no business meaning.</summary>
    public static UseCaseException? Translate(Exception exception) =>
        exception switch
        {
            DbUpdateException { InnerException: PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: AccountConfiguration.CpfUniqueIndex,
            } } => AccountUseCaseErrors.CpfAlreadyRegistered(),
            // The Version concurrency token matched no row: someone else changed the Account first.
            DbUpdateConcurrencyException => AccountUseCaseErrors.ConcurrencyConflict(),
            _ => null,
        };
}
