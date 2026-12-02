using System.Net.Mail;

namespace Identity.Application;

internal enum RegistrationResult
{
    Created,
    InvalidInput,
    Disabled,
    EmailAlreadyRegistered,
    DependencyUnavailable,
}

internal sealed record RequestCorrelation(Guid Id, string? TraceParent, string? TraceState);

internal interface IRegistrationStore
{
    Task<RegistrationResult> CreateWithConfirmationAsync(
        string email, string password, RequestCorrelation correlation, CancellationToken ct);
}

internal sealed record RegistrationPolicy(bool Enabled);

/// <summary>Applies self-registration policy before creating an account and its confirmation request.</summary>
public sealed class RegisterAccount
{
    private readonly RegistrationPolicy _policy;
    private readonly IRegistrationStore _store;

    internal RegisterAccount(RegistrationPolicy policy, IRegistrationStore store)
    {
        _policy = policy;
        _store = store;
    }

    internal Task<RegistrationResult> ExecuteAsync(
        string email, string password, RequestCorrelation correlation, CancellationToken ct)
    {
        if (!_policy.Enabled)
        {
            return Task.FromResult(RegistrationResult.Disabled);
        }

        if (!MailAddress.TryCreate(email, out MailAddress? address) || address.Address != email)
        {
            return Task.FromResult(RegistrationResult.InvalidInput);
        }

        return _store.CreateWithConfirmationAsync(email, password, correlation, ct);
    }
}
