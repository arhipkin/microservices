using Identity.Application.Administration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Administration;

internal sealed class AdministratorAssignmentStore(
    IdentityDatabase database,
    UserManager<IdentityUser> users,
    RoleManager<IdentityRole> roles,
    TimeProvider clock)
    : IAdministratorAssignmentStore
{
    public async Task<AssignAdministratorResult> AssignAsync(string accountId, Guid correlationId, CancellationToken ct)
    {
        // The two Identity managers and the audit share this scoped context, but save separately.
        await using var transaction = await database.Database.BeginTransactionAsync(ct);
        IdentityUser? account = await database.Users.SingleOrDefaultAsync(user => user.Id == accountId, ct);
        if (account is null)
        {
            return AssignAdministratorResult.AccountNotFound;
        }

        if (!account.EmailConfirmed)
        {
            return AssignAdministratorResult.EmailNotConfirmed;
        }

        ct.ThrowIfCancellationRequested();
        if (await users.IsInRoleAsync(account, AdminAccess.Role))
        {
            return AssignAdministratorResult.AlreadyAssigned;
        }

        if (!await roles.RoleExistsAsync(AdminAccess.Role) &&
            !(await roles.CreateAsync(new IdentityRole(AdminAccess.Role))).Succeeded)
        {
            return AssignAdministratorResult.Failed;
        }

        ct.ThrowIfCancellationRequested();
        if (!(await users.AddToRoleAsync(account, AdminAccess.Role)).Succeeded)
        {
            return AssignAdministratorResult.Failed;
        }

        database.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = clock.GetUtcNow().UtcDateTime,
            Action = "assign_administrator",
            Outcome = "succeeded",
            CorrelationId = correlationId,
            TargetId = account.Id,
        });
        await database.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return AssignAdministratorResult.Assigned;
    }
}
