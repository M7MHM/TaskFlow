using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Tenants;

public sealed record TenantSlug
{
    public const int MinLength = 3;
    public const int MaxLength = 50;

    private TenantSlug(string value) => Value = value;

    public string Value { get; }

    public static Result<TenantSlug> Create(string value)
    {
        var slug = (value ?? string.Empty).Trim();

        if (slug.Length == 0)
        {
            return TenantErrors.SlugEmpty;
        }

        if (slug.Length < MinLength)
        {
            return TenantErrors.SlugTooShort;
        }

        if (slug.Length > MaxLength)
        {
            return TenantErrors.SlugTooLong;
        }

        if (slug[0] == '-' || slug[^1] == '-' || !slug.All(IsAllowedChar))
        {
            return TenantErrors.SlugInvalidFormat;
        }

        return new TenantSlug(slug);
    }

    public override string ToString() => Value;

    private static bool IsAllowedChar(char c) => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-';
}
