namespace Identity.Domain.Accounts;

public readonly record struct AccountAccess(bool IsBlocked, Guid RevocationVersion)
{
    public bool AllowsSignIn => !IsBlocked;

    public bool AllowsSession(Guid sessionVersion) => !IsBlocked && RevocationVersion == sessionVersion;
}
