using Identity.Application.Persistence;

namespace Identity.Infrastructure.Persistence;

internal sealed class DatabaseAvailability : IDatabaseAvailability
{
    public bool IsUnavailable(Exception exception) => DatabaseFailures.IsAvailabilityFailure(exception);
}
