namespace Identity.Infrastructure.Configuration;

internal sealed class RegistrationOptions
{
    public const string SectionName = "Registration";

    public bool Enabled { get; init; }
}
