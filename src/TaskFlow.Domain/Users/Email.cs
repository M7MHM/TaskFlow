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

    /// <summary>
    /// RFC-style parsing by <see cref="MailAddress"/>, plus what it allows but a deliverable address never has: a display
    /// name or comments around the address, a dotless domain ("ann@localhost"), or a domain that is not a valid host
    /// name ("ann@-.com", one-letter top-level domains such as "a@b.c").
    /// </summary>
    private static bool HasValidFormat(string email)
    {
        if (email.Any(char.IsWhiteSpace))
        {
            return false;
        }

        // The parsed address must be the whole input: "Ann <ann@example.com>" parses, but is not a bare address.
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

    // RFC 1123 host label: 1-63 letters, digits or '-', not starting or ending with '-'. char.IsLetterOrDigit (not
    // ASCII-only) so internationalized domain names written in Unicode are still accepted.
    private static bool IsValidHostLabel(string label) =>
        label.Length is >= 1 and <= 63
        && label[0] != '-'
        && label[^1] != '-'
        && label.All(c => char.IsLetterOrDigit(c) || c == '-');
}
