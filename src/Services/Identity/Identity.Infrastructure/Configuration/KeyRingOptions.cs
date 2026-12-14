namespace Identity.Infrastructure.Configuration;

internal sealed class KeyRingOptions
{
    public const string SectionName = "DataProtection";

    public string? ApplicationName { get; init; }
    public string? CertificatePath { get; init; }
    public string? CertificatePassword { get; init; }
    public IReadOnlyList<KeyRingCertificateOptions> DecryptionCertificates { get; init; } = [];
}
