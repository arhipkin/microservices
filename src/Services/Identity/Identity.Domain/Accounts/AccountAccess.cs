using System.Buffers.Binary;

namespace Identity.Domain.Accounts;

public readonly record struct AccountAccess(bool IsBlocked, Guid RevocationVersion)
{
    public bool AllowsSignIn => !IsBlocked;

    public bool AllowsSession(Guid sessionVersion) => !IsBlocked && RevocationVersion == sessionVersion;

    public AccountAccess WithBlocking(bool blocked)
    {
        if (!blocked || IsBlocked)
        {
            return this with { IsBlocked = blocked };
        }

        // Keep the existing GUID representation in storage and claims, while advancing monotonically.
        Span<byte> bytes = stackalloc byte[16];
        RevocationVersion.TryWriteBytes(bytes, bigEndian: true, out _);
        UInt128 next = checked(BinaryPrimitives.ReadUInt128BigEndian(bytes) + 1);
        BinaryPrimitives.WriteUInt128BigEndian(bytes, next);
        return new AccountAccess(true, new Guid(bytes, bigEndian: true));
    }
}
