namespace Identity.Infrastructure.Configuration;

internal sealed class DatabaseOptions
{
    public const string PostgreSql = "PostgreSql";

    public string? ConnectionString { get; internal set; }
}
