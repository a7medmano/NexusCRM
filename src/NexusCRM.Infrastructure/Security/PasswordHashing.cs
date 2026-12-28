using Microsoft.AspNetCore.Identity;

namespace NexusCRM.Infrastructure.Security;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string hash, string password);
}

/// <summary>
/// PBKDF2 with the parameters ASP.NET Core Identity picked (HMAC-SHA512, 210k iterations, 128-bit
/// salt), which is a reviewed implementation rather than one written here. The interface exists
/// so tests and future migrations have one seam.
/// </summary>
public sealed class AspNetPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<object> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(new object(), password);

    public bool Verify(string hash, string password) =>
        _hasher.VerifyHashedPassword(new object(), hash, password) != PasswordVerificationResult.Failed;
}
