using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Tenants;

public sealed class Tenant : AggregateRoot
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 100;

    private Tenant()
    {
    }

    private Tenant(string name, TenantSlug slug, DateTime utcNow)
        : base(NewId(utcNow))
    {
        Name = name;
        Slug = slug;
        IsActive = true;
        CreatedAtUtc = utcNow;
    }

    public string Name { get; private set; } = null!;

    public TenantSlug Slug { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public static Result<Tenant> Create(string name, string slug, DateTime utcNow)
    {
        var trimmedName = (name ?? string.Empty).Trim();

        if (trimmedName.Length == 0)
        {
            return TenantErrors.NameEmpty;
        }

        if (trimmedName.Length < NameMinLength)
        {
            return TenantErrors.NameTooShort;
        }

        if (trimmedName.Length > NameMaxLength)
        {
            return TenantErrors.NameTooLong;
        }

        var slugResult = TenantSlug.Create(slug);
        if (slugResult.IsFailure)
        {
            return slugResult.Error;
        }

        return new Tenant(trimmedName, slugResult.Value, utcNow);
    }

    public Result Deactivate()
    {
        if (!IsActive)
        {
            return TenantErrors.AlreadyInactive;
        }

        IsActive = false;
        return Result.Success();
    }
}
