using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Users;

public sealed class User : AggregateRoot
{
    public const int FullNameMaxLength = 100;

    private User()
    {
    }

    private User(Guid tenantId, Email email, string passwordHash, string fullName, UserRole role, DateTime utcNow)
        : base(NewId(utcNow))
    {
        TenantId = tenantId;
        Email = email;
        PasswordHash = passwordHash;
        FullName = fullName;
        Role = role;
        CreatedAtUtc = utcNow;
    }

    public Guid TenantId { get; private set; }

    public Email Email { get; private set; } = null!;

    public string PasswordHash { get; private set; } = null!;

    public string FullName { get; private set; } = null!;

    public UserRole Role { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public static Result<User> Create(
        Guid tenantId,
        string email,
        string passwordHash,
        string fullName,
        UserRole role,
        DateTime utcNow)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainException("A user must belong to a tenant.");
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainException("A user must have a password hash.");
        }

        var emailResult = Email.Create(email);
        if (emailResult.IsFailure)
        {
            return emailResult.Error;
        }

        var trimmedFullName = (fullName ?? string.Empty).Trim();

        if (trimmedFullName.Length == 0)
        {
            return UserErrors.FullNameEmpty;
        }

        if (trimmedFullName.Length > FullNameMaxLength)
        {
            return UserErrors.FullNameTooLong;
        }

        return new User(tenantId, emailResult.Value, passwordHash, trimmedFullName, role, utcNow);
    }
}
