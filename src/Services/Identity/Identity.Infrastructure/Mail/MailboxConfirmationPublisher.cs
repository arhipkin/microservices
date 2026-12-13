using Identity.Application.Registration;

namespace Identity.Infrastructure.Mail;

internal sealed class MailboxConfirmationPublisher(IConfirmationMailbox mailbox) : IConfirmationPublisher
{
    public async Task<bool> PublishAsync(ConfirmationMail mail, RequestCorrelation correlation, CancellationToken ct)
    {
        await mailbox.DeliverAsync(mail, ct);
        return true;
    }
}
