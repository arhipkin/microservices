using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure;

internal abstract class IdentityDatabase(DbContextOptions options)
    : IdentityDbContext<IdentityUser>(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<ConfirmationRequest> ConfirmationOutbox => Set<ConfirmationRequest>();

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
    }
}

internal sealed class SqliteIdentityDatabase(DbContextOptions<SqliteIdentityDatabase> options) : IdentityDatabase(options);

internal sealed class PostgresIdentityDatabase(DbContextOptions<PostgresIdentityDatabase> options) : IdentityDatabase(options);
