using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Tenants;

public static class TenantErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Tenant.NotFound", "The tenant was not found.");

    public static readonly Error AlreadyInactive =
        Error.Conflict("Tenant.AlreadyInactive", "The tenant is already inactive.");

    public static readonly Error NameEmpty =
        Error.Validation("Tenant.NameEmpty", "Tenant name is required.");

    public static readonly Error NameTooShort =
        Error.Validation("Tenant.NameTooShort", $"Tenant name must be at least {Tenant.NameMinLength} characters.");

    public static readonly Error NameTooLong =
        Error.Validation("Tenant.NameTooLong", $"Tenant name must be at most {Tenant.NameMaxLength} characters.");

    public static readonly Error SlugEmpty =
        Error.Validation("Tenant.SlugEmpty", "Tenant slug is required.");

    public static readonly Error SlugTooShort =
        Error.Validation("Tenant.SlugTooShort", $"Tenant slug must be at least {TenantSlug.MinLength} characters.");

    public static readonly Error SlugTooLong =
        Error.Validation("Tenant.SlugTooLong", $"Tenant slug must be at most {TenantSlug.MaxLength} characters.");

    public static readonly Error SlugInvalidFormat =
        Error.Validation(
            "Tenant.SlugInvalidFormat",
            "Tenant slug may contain only lowercase letters, digits and '-', and cannot start or end with '-'.");
    public static readonly Error SlugAlreadyTaken =
        Error.Conflict("Tenant.SlugAlreadyTaken", "This slug is already taken.");
}
