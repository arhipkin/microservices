using Identity.Application.Persistence;
using Mediator;

namespace Identity.Application.Authentication;

public sealed class LogoutHandler(IAuthenticationStore store, ISessionRevocationStore revocations,
    IDatabaseAvailability database, TimeProvider clock) : ICommandHandler<LogoutCommand, LogoutResult>
{
    public async ValueTask<LogoutResult> Handle(LogoutCommand command, CancellationToken ct)
    {
        try
        {
            if (!await store.EndSessionAsync(command.SessionId, command.Correlation, clock.GetUtcNow().UtcDateTime, ct))
            {
                return new(LogoutStatus.Rejected);
            }
        }
        catch (Exception exception) when (database.IsUnavailable(exception))
        {
            return new(LogoutStatus.DependencyUnavailable);
        }

        // Only advertise revocation after the database commit.
        await revocations.MarkRevokedAsync(command.SessionId, ct);
        return new(LogoutStatus.Succeeded);
    }
}
