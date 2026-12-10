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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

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
    }
}
