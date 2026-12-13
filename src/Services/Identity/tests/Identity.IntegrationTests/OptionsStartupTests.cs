using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class OptionsStartupTests
{
    [Theory]
    [InlineData("Database:Provider", "unknown", "Database:Provider")]
    [InlineData("ConnectionStrings:Sqlite", "", "ConnectionStrings")]
    [InlineData("Oidc:Issuer", "not-an-origin", "Oidc:Issuer")]
    [InlineData("Identity:Lockout:MaxFailedAccessAttempts", "0", "Identity account lockout")]
    [InlineData("Identity:Lockout:DefaultLockoutTimeSpan", "00:00:00", "Identity account lockout")]
    [InlineData("ConfirmationKafka:Enabled", "true", "ConfirmationKafka:BootstrapServers")]
    public async Task Startup_RejectsInvalidOptions(string setting, string value, string expectedMessage)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = "Development",
        });
        builder.WebHost.UseTestServer();
        var settings = new Dictionary<string, string?>
        {
            ["Database:Provider"] = "Sqlite",
            ["ConnectionStrings:Sqlite"] = "Data Source=:memory:",
            ["Confirmation:GatewayOrigin"] = "https://gateway.example",
            ["Oidc:Issuer"] = "https://gateway.example",
        };
        settings[setting] = value;
        builder.Configuration.AddInMemoryCollection(settings);

        await using WebApplication app = Program.BuildApp(builder);
        Exception? error = await Record.ExceptionAsync(() => app.StartAsync());
        Assert.NotNull(error);
        IEnumerable<Exception> failures = error is AggregateException aggregate ? aggregate.Flatten().InnerExceptions : [error];
        Assert.Contains(failures.OfType<OptionsValidationException>(), failure =>
            failure.Message.Contains(expectedMessage, StringComparison.Ordinal));
    }
}
