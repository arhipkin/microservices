namespace Identity.Application.Registration;

public interface IResendConfirmationStore
{
    Task<ResendConfirmationResult> ResendAsync(
        string email, RequestCorrelation correlation, CancellationToken ct);
}
