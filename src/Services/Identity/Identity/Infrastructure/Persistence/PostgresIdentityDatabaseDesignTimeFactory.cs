using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Identity.Infrastructure.Persistence;

internal sealed class PostgresIdentityDatabaseDesignTimeFactory : IDesignTimeDbContextFactory<PostgresIdentityDatabase>
{
    public PostgresIdentityDatabase CreateDbContext(string[] args)
    {
        return new PostgresIdentityDatabase(new DbContextOptionsBuilder<PostgresIdentityDatabase>()
            .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__PostgreSql") ?? "Host=localhost;Database=identity")
            .Options);
    }
}
