namespace Identity.Infrastructure.Mail;

internal sealed record ConfirmationMail(Guid MessageId, string RecipientEmail, string ConfirmationUrl, DateTime ExpiresAtUtc);
