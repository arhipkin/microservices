using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Identity.Infrastructure.Persistence;

internal sealed class SqliteIdentityDatabaseDesignTimeFactory : IDesignTimeDbContextFactory<SqliteIdentityDatabase>
{
    public SqliteIdentityDatabase CreateDbContext(string[] args)
    {
        return new SqliteIdentityDatabase(new DbContextOptionsBuilder<SqliteIdentityDatabase>()
            .UseSqlite(Environment.GetEnvironmentVariable("ConnectionStrings__Sqlite") ?? "Data Source=identity.db")
            .Options);
    }
}
