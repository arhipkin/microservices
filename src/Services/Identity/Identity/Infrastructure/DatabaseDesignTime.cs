using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Identity.Infrastructure;

internal sealed class SqliteDesignTime : IDesignTimeDbContextFactory<SqliteIdentityDatabase>
{
    public SqliteIdentityDatabase CreateDbContext(string[] args)
    {
        return new SqliteIdentityDatabase(new DbContextOptionsBuilder<SqliteIdentityDatabase>()
            .UseSqlite(Environment.GetEnvironmentVariable("ConnectionStrings__Sqlite") ?? "Data Source=identity.db")
            .Options);
    }
}

internal sealed class PostgresDesignTime : IDesignTimeDbContextFactory<PostgresIdentityDatabase>
{
    public PostgresIdentityDatabase CreateDbContext(string[] args)
    {
        return new PostgresIdentityDatabase(new DbContextOptionsBuilder<PostgresIdentityDatabase>()
            .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__PostgreSql") ?? "Host=localhost;Database=identity")
            .Options);
    }
}
