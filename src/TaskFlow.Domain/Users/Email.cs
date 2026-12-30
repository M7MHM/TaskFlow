using System.Net.Mail;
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

        if (!MailAddress.TryCreate(email, out var parsed)
            || !string.Equals(parsed.Address, email, StringComparison.Ordinal))
        {
            return false;
        }

        var labels = parsed.Host.Split('.');

        return labels.Length >= 2
               && labels.All(IsValidHostLabel)
               && labels[^1].Length >= 2
               && !labels[^1].All(char.IsAsciiDigit);
    }

    private static bool IsValidHostLabel(string label) =>
        label.Length is >= 1 and <= 63
        && label[0] != '-'
        && label[^1] != '-'
        && label.All(c => char.IsLetterOrDigit(c) || c == '-');
}
