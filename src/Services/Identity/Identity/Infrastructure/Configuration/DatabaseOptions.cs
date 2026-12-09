namespace Identity.Infrastructure.Configuration;

internal sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string? Provider { get; init; }
}
