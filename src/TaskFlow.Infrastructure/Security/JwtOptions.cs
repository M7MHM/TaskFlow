using System.Collections.Frozen;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace TaskFlow.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public const string MissingOrPubliclyKnownSecretMessage =
        "Jwt:Secret is missing or is a publicly known value. " +
        "Set it with dotnet user-secrets or the Jwt__Secret environment variable.";

    public const string SecretTooShortMessage =
        "Jwt:Secret must be at least 32 characters long. " +
        "Set it with dotnet user-secrets or the Jwt__Secret environment variable.";

    // Leaked in git history, so it must stay rejected forever. Add any secret that leaks, here and in the Notifications
    // JwtSettings.
    private static readonly FrozenSet<string> PubliclyKnownSecrets = FrozenSet.Create(
        StringComparer.Ordinal,
        "CHANGE_ME_DEV_ONLY_32_CHARS_MINIMUM_KEY");

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    [Required(ErrorMessage = MissingOrPubliclyKnownSecretMessage)]
    [MinLength(32, ErrorMessage = SecretTooShortMessage)]
    public string Secret { get; set; } = string.Empty;

    [Range(1, 1440)]
    public int ExpiryMinutes { get; set; }

    public static bool IsPubliclyKnownSecret(string? secret) =>
        secret is not null && PubliclyKnownSecrets.Contains(secret);

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(Secret));
}
