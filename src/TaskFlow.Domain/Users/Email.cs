using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Users;

public sealed record Email
{
    public const int MaxLength = 256;

    private Email(string value) => Value = value;

    public string Value { get; }

    public static Result<Email> Create(string value)
    {
        var email = (value ?? string.Empty).Trim();

        if (email.Length == 0)
        {
            return UserErrors.EmailEmpty;
        }

        if (email.Length > MaxLength)
        {
            return UserErrors.EmailTooLong;
        }

        if (!HasValidFormat(email))
        {
            return UserErrors.EmailInvalidFormat;
        }

        return new Email(email.ToLowerInvariant());
    }

    public override string ToString() => Value;

    private static bool HasValidFormat(string email)
    {
        if (email.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var atIndex = email.IndexOf('@');
        if (atIndex <= 0 || atIndex != email.LastIndexOf('@'))
        {
            return false;
        }

        var domain = email[(atIndex + 1)..];
        return domain.Contains('.') && domain[0] != '.' && domain[^1] != '.';
    }
}
