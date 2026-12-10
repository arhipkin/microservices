namespace Identity.Infrastructure.Mail;

internal interface IConfirmationMailbox
{
    Task DeliverAsync(ConfirmationMail mail, CancellationToken ct);
}
