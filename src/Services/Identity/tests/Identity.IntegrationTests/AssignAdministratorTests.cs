using Identity.Api.Administration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class AssignAdministratorTests
{
    [Theory]
    [InlineData(false, "Учётная запись не найдена.")]
    [InlineData(true, "Email учётной записи не подтверждён.")]
    public async Task AssignAdministrator_RejectsMissingOrUnconfirmedAccount(bool exists, string message)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        string accountId = exists ? await CreateAccountAsync(fixture, confirmed: false, ct) : Guid.NewGuid().ToString();

        (int exitCode, string output) = await RunCommandAsync(fixture, accountId, ct);

        Assert.NotEqual(0, exitCode);
        Assert.Contains(message, output);
        await using AsyncServiceScope scope = fixture.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.Empty(await database.UserRoles.ToListAsync(ct));
        Assert.Empty(await database.AuditEntries.ToListAsync(ct));
        Assert.Empty(await database.Roles.ToListAsync(ct));
    }

    [Fact]
    public async Task AssignAdministrator_ConfirmedAccount_PersistsMembershipAndAuditsOnlyTheFirstAssignment()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        string accountId = await CreateAccountAsync(fixture, confirmed: true, ct);

        DateTime started = DateTime.UtcNow;
        (int exitCode, string output) = await RunCommandAsync(fixture, accountId, ct);
        Assert.Equal(0, exitCode);
        Assert.Contains("Роль администратора назначена.", output);
        DateTime completed = DateTime.UtcNow;

        (int repeatExitCode, string repeatOutput) = await RunCommandAsync(fixture, accountId, ct);
        Assert.Equal(0, repeatExitCode);
        Assert.Contains("Роль администратора уже назначена.", repeatOutput);

        await using AsyncServiceScope scope = fixture.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        IdentityUser account = await database.Users.SingleAsync(ct);
        Assert.Equal("Administrator", Assert.Single(await users.GetRolesAsync(account)));
        AuditEntry audit = await database.AuditEntries.SingleAsync(ct);
        Assert.Equal("assign_administrator", audit.Action);
        Assert.Equal("succeeded", audit.Outcome);
        Assert.Equal(accountId, audit.TargetId);
        Assert.Null(audit.ActorId); // The deployment operator is not an Identity account.
        Assert.InRange(audit.OccurredAtUtc, started, completed);
        Assert.NotEqual(Guid.Empty, audit.CorrelationId);
        Assert.Contains(audit.CorrelationId.ToString("D"), output);
    }

    [Fact]
    public async Task AssignAdministrator_FailureAfterAuditWrite_RollsBackMembershipAndAudit()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        var fault = new FailAfterAuditWrite();
        await using var fixture = await IdentityFixture.CreateAsync(ct, interceptor: fault);
        string accountId = await CreateAccountAsync(fixture, confirmed: true, ct);

        (int exitCode, string output) = await RunCommandAsync(fixture, accountId, ct);

        Assert.True(fault.Triggered);
        Assert.NotEqual(0, exitCode);
        Assert.Contains("Не удалось подтвердить назначение роли администратора.", output);
        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
            Assert.Empty(await database.UserRoles.ToListAsync(ct));
            Assert.Empty(await database.AuditEntries.ToListAsync(ct));
            Assert.Empty(await database.Roles.ToListAsync(ct));
        }

        (int retryExitCode, string retryOutput) = await RunCommandAsync(fixture, accountId, ct);
        Assert.Equal(0, retryExitCode);
        Assert.Contains("Роль администратора назначена.", retryOutput);
    }

    private static async Task<string> CreateAccountAsync(IdentityFixture fixture, bool confirmed, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        string email = $"{Guid.NewGuid():N}@example.org";
        var user = new IdentityUser(email) { Email = email, EmailConfirmed = confirmed };
        ct.ThrowIfCancellationRequested();
        Assert.True((await users.CreateAsync(user)).Succeeded);
        return user.Id;
    }

    private static async Task<(int ExitCode, string Output)> RunCommandAsync(
        IdentityFixture fixture, string accountId, CancellationToken ct)
    {
        using var output = new StringWriter();
        int exitCode = await AssignAdministratorCli.RunAsync([AssignAdministratorCli.Name, accountId],
            fixture.Services, output, ct);
        return (exitCode, output.ToString());
    }

    private sealed class FailAfterAuditWrite : SaveChangesInterceptor
    {
        public bool Triggered { get; private set; }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (!Triggered && eventData.Context!.ChangeTracker.Entries<AuditEntry>()
                .Any(entry => entry.Entity.Action == "assign_administrator"))
            {
                Triggered = true;
                throw new DbUpdateException("Injected failure after the assignment audit write.");
            }

            return ValueTask.FromResult(result);
        }
    }
}
