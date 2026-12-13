using Identity.Application.Administration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Administration;

internal sealed class AdminAccountReader(IdentityDatabase database, UserManager<IdentityUser> users) : IAdminAccountReader
{
    public Task<bool> IsAdministratorAsync(string accountId, CancellationToken ct)
    {
        string? roleName = users.NormalizeName(AdminAccess.Role);
        return (from member in database.UserRoles
                join role in database.Roles on member.RoleId equals role.Id
                where member.UserId == accountId && role.NormalizedName == roleName
                select member).AnyAsync(ct);
    }

    public Task<AccountSearchResult?> FindByEmailAsync(string email, CancellationToken ct)
    {
        string? normalizedEmail = users.NormalizeEmail(email);
        return database.Users.AsNoTracking().Where(user => user.NormalizedEmail == normalizedEmail)
            .Select(user => new AccountSearchResult(user.Id, user.EmailConfirmed)).SingleOrDefaultAsync(ct);
    }
}
