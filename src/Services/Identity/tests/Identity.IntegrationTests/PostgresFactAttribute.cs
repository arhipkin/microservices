using Xunit;

namespace Identity.IntegrationTests;

internal sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("IDENTITY_TEST_POSTGRES")))
        {
            Skip = "Set IDENTITY_TEST_POSTGRES to run against PostgreSQL.";
        }
    }
}
