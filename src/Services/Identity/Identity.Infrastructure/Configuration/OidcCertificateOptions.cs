namespace Identity.Infrastructure.Configuration;

internal sealed class OidcCertificateOptions
{
    public string? SigningCertificatePath { get; init; }
    public string? SigningCertificatePassword { get; init; }
    public string? EncryptionCertificatePath { get; init; }
    public string? EncryptionCertificatePassword { get; init; }
    public IReadOnlyList<OidcCertificateEntry> AdditionalSigningCertificates { get; init; } = [];
    public IReadOnlyList<OidcCertificateEntry> AdditionalEncryptionCertificates { get; init; } = [];
}
