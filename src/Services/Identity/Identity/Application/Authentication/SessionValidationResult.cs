namespace Identity.Application.Authentication;

public enum SessionValidationResult
{
    Active,
    Revoked,
    Unavailable,
}
