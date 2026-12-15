namespace MC.DMS.Application.Interfaces;

/// <summary>
/// Service contract for hashing and verifying passwords.
/// </summary>
public interface IPasswordHasher
{
    /// <summary>
    /// Hashes a plain-text password and returns the hash and salt.
    /// </summary>
    (string Hash, string Salt) Hash(string plainPassword);

    /// <summary>
    /// Verifies a plain-text password against a stored hash and salt.
    /// </summary>
    bool Verify(string plainPassword, string storedHash, string storedSalt);
}
