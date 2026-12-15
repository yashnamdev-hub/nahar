using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;

namespace MC.DMS.Infrastructure.Security;

public sealed class BcryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 12;

    public (string Hash, string Salt) Hash(string plainPassword)
    {
        var hash = BCrypt.Net.BCrypt.HashPassword(plainPassword, WorkFactor);
        return (hash, "bcrypt_embedded");
    }

    public bool Verify(string plainPassword, string storedHash, string storedSalt)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(plainPassword, storedHash);
        }
        catch
        {
            return false;
        }
    }
}
