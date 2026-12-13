using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Hosting;

public static class PostgresSchemaMigration
{
    public static async Task ApplyAsync(string connectionString)
    {
        await using var database = new PostgresIdentityDatabase(new DbContextOptionsBuilder<PostgresIdentityDatabase>()
            .UseNpgsql(connectionString)
            .Options);
        await database.Database.MigrateAsync();
    }
}
