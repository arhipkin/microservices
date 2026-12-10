namespace Identity.Infrastructure.Registration;

internal sealed record ConfirmationSettings(Uri GatewayOrigin, TimeSpan Lifetime, TimeSpan ResendPause);
