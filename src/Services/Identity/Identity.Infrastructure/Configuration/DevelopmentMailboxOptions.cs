namespace Identity.Infrastructure.Configuration;

internal sealed class DevelopmentMailboxOptions
{
    public const string SectionName = "DevelopmentMailbox";

    public string? Directory { get; init; }
}
