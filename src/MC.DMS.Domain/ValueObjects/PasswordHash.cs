namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Value object encapsulating a password hash and its associated salt.
/// Both hash and salt must be non-empty.
/// </summary>
public readonly record struct PasswordHash
{
    public string Hash { get; }
    public string Salt { get; }

    public PasswordHash(string hash, string salt)
    {
        if (string.IsNullOrWhiteSpace(hash))
            throw new ArgumentException("Password hash cannot be empty.", nameof(hash));

        if (string.IsNullOrWhiteSpace(salt))
            throw new ArgumentException("Password salt cannot be empty.", nameof(salt));

        Hash = hash;
        Salt = salt;
    }

    public override string ToString() => "[PROTECTED]";
}
