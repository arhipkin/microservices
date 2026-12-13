using Identity.Application.Persistence;
using Identity.Domain.Accounts;
using Mediator;

namespace Identity.Application.Authentication;

public sealed class PasswordSignInHandler(IAuthenticationStore store, IDatabaseAvailability database, TimeProvider clock)
    : ICommandHandler<PasswordSignInCommand, PasswordSignInResult>
{
    public async ValueTask<PasswordSignInResult> Handle(PasswordSignInCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Email) || string.IsNullOrWhiteSpace(command.Password))
        {
            return new(PasswordSignInStatus.Rejected);
        }

        try
        {
            DateTime nowUtc = clock.GetUtcNow().UtcDateTime;
            string? userId = await store.FindUserIdAsync(command.Email, ct);
            AccountAccess? access = userId is null ? null : await store.ReadAccountAccessAsync(userId, ct);
            if (userId is null || access is { AllowsSignIn: false } ||
                !await store.CheckPasswordAsync(userId, command.Password, ct))
            {
                await store.RecordRejectedSignInAsync(userId, command.Correlation, nowUtc, ct);
                return new(PasswordSignInStatus.Rejected);
            }

            return await store.CreateSessionAsync(userId, access, command.Correlation, nowUtc, ct);
        }
        catch (Exception exception) when (database.IsUnavailable(exception))
        {
            return new(PasswordSignInStatus.DependencyUnavailable);
        }
    }
}
