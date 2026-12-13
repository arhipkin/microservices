namespace Identity.Application.Registration;

public interface IRegistrationStore
{
    Task<RegistrationResult> CreateWithConfirmationAsync(
        string email, string password, RequestCorrelation correlation, CancellationToken ct);
}
