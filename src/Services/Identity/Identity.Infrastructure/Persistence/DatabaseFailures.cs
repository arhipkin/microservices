using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Identity.Infrastructure.Persistence;

internal static class DatabaseFailures
{
    public static bool IsAvailabilityFailure(Exception? exception)
    {
        return exception switch
        {
            DbUpdateException update => IsAvailabilityFailure(update.InnerException),
            // The default Npgsql EF execution strategy wraps transient provider failures.
            InvalidOperationException { InnerException: NpgsqlException { IsTransient: true } } => true,
            NpgsqlException postgres => postgres.IsTransient,
            _ => false,
        };
    }
}
