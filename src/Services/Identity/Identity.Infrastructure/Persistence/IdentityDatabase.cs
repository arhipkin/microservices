using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence;

internal abstract class IdentityDatabase(DbContextOptions options)
    : IdentityDbContext<IdentityUser>(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<ConfirmationRequest> ConfirmationOutbox => Set<ConfirmationRequest>();
    public DbSet<ConfirmationThrottle> ConfirmationThrottles => Set<ConfirmationThrottle>();
    public DbSet<IdentitySession> IdentitySessions => Set<IdentitySession>();
    public DbSet<AccountState> AccountStates => Set<AccountState>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    // Within a write transaction, serialize session creation and account blocking even when
    // a legacy account doesn't yet have an AccountState row. No user values are changed.
    internal async Task<bool> LockAccountAsync(string accountId, CancellationToken ct) =>
        await Users.Where(user => user.Id == accountId)
            .ExecuteUpdateAsync(update => update.SetProperty(user => user.ConcurrencyStamp, user => user.ConcurrencyStamp), ct) == 1;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.UseOpenIddict();

        // UserManager and the relational constraint both enforce normalized email uniqueness.
        builder.Entity<IdentityUser>().HasIndex(user => user.NormalizedEmail).IsUnique();

        builder.Entity<ConfirmationRequest>(outbox =>
        {
            outbox.HasKey(request => request.MessageId);
            outbox.Property(request => request.RecipientEmail).HasMaxLength(254);
            outbox.HasIndex(request => new { request.DeliveredAtUtc, request.NextAttemptAtUtc });
        });

        builder.Entity<ConfirmationThrottle>(throttle =>
        {
            throttle.HasKey(state => state.UserId);
            throttle.Property(state => state.Version).IsConcurrencyToken();
        });

        builder.Entity<IdentitySession>(session =>
        {
            session.HasKey(item => item.Id);
            session.Property(item => item.UserId).HasMaxLength(450);
            session.HasIndex(item => item.UserId);
            session.HasIndex(item => item.ExpiresAtUtc);
        });

        builder.Entity<AccountState>(state =>
        {
            state.HasKey(item => item.UserId);
            state.Property(item => item.UserId).HasMaxLength(450);
        });

        builder.Entity<AuditEntry>(audit =>
        {
            audit.ToTable("LoginAudits"); // Keep the existing physical table for Identity audit events.
            audit.HasKey(item => item.Id);
            audit.Property(item => item.Action).HasMaxLength(64);
            audit.Property(item => item.Outcome).HasMaxLength(32);
            audit.Property(item => item.ActorId).HasMaxLength(450);
            audit.Property(item => item.TargetId).HasMaxLength(450);
            audit.HasIndex(item => item.OccurredAtUtc);
        });
    }
}
