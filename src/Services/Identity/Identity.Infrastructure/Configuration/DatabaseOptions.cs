namespace Identity.Infrastructure.Configuration;

internal sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public const string Sqlite = "Sqlite";
    public const string PostgreSql = "PostgreSql";

    public string? Provider { get; set; }
    public string? ConnectionString { get; internal set; }
}
