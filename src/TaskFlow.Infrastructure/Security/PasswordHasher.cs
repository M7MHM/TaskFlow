using Microsoft.AspNetCore.Identity;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Security;

internal sealed class PasswordHasher : IPasswordHasher
{
    private static readonly object User = new();

    private readonly PasswordHasher<object> _inner = new();

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);

        return _inner.HashPassword(User, password);
    }

    public bool Verify(string password, string passwordHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(passwordHash))
        {
            return false;
        }

        try
        {
            var result = _inner.VerifyHashedPassword(User, passwordHash, password);
            return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
