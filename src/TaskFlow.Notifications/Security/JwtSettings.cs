using System.Collections.Frozen;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace TaskFlow.Notifications.Security;

/// <summary>
/// Validation settings for the access tokens issued by the TaskFlow API (configuration section "Jwt").
/// </summary>
/// <remarks>
/// <para>
/// Must hold the SAME Issuer, Audience and Secret as the API: this service does not issue tokens, it only accepts the
/// API's. Kept as its own small type on purpose: the service shares nothing with TaskFlow but the message contracts.
/// </para>
/// <para>
/// <see cref="Secret"/> is deliberately empty in appsettings.json: whoever knows it can forge a token for any tenant.
/// Supply it from outside the repository, with the same value as the API:
/// </para>
/// <list type="bullet">
///   <item>Development: <c>dotnet user-secrets set "Jwt:Secret" "&lt;value&gt;" --project src/TaskFlow.Notifications</c>.</item>
///   <item>Deployment: the <c>Jwt__Secret</c> environment variable (fed from the platform's secret store).</item>
/// </list>
/// <para>
/// The value that used to be committed to appsettings.json remains in git history, so it is public forever: it is in
/// <see cref="PubliclyKnownSecrets"/> and permanently rejected at startup. Keep this list in step with the API's
/// (TaskFlow.Infrastructure.Security.JwtOptions).
/// </para>
/// </remarks>
public sealed class JwtSettings
{
    public const string SectionName = "Jwt";

    public const string MissingOrPubliclyKnownSecretMessage =
        "Jwt:Secret is missing or is a publicly known value. " +
        "Set it with dotnet user-secrets or the Jwt__Secret environment variable.";

    public const string SecretTooShortMessage =
        "Jwt:Secret must be at least 32 characters long. " +
        "Set it with dotnet user-secrets or the Jwt__Secret environment variable.";

    /// <summary>
    /// Signing secrets that have been exposed and must never be accepted again. Add any value that ever leaks.
    /// Compared ordinally: an HMAC key is its exact bytes, so no case or culture folding.
    /// </summary>
    private static readonly FrozenSet<string> PubliclyKnownSecrets = FrozenSet.Create(
        StringComparer.Ordinal,
        "CHANGE_ME_DEV_ONLY_32_CHARS_MINIMUM_KEY"); // committed to appsettings.json, so it is in git history

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    [Required(ErrorMessage = MissingOrPubliclyKnownSecretMessage)]
    [MinLength(32, ErrorMessage = SecretTooShortMessage)]
    public string Secret { get; set; } = string.Empty;

    public static bool IsPubliclyKnownSecret(string? secret) =>
        secret is not null && PubliclyKnownSecrets.Contains(secret);

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(Secret));
}
