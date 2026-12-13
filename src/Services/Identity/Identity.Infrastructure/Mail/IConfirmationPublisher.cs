using Identity.Application.Registration;

namespace Identity.Infrastructure.Mail;

internal interface IConfirmationPublisher
{
    // True means the selected destination confirmed receipt.
    Task<bool> PublishAsync(ConfirmationMail mail, RequestCorrelation correlation, CancellationToken ct);
}
