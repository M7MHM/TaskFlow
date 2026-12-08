using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace TaskFlow.Notifications.Security;

/// <summary>
/// Validation settings for the access tokens issued by the TaskFlow API (configuration section "Jwt").
/// </summary>
/// <remarks>
/// Must hold the SAME Issuer, Audience and Secret as the API: this service does not issue tokens, it only accepts the
/// API's. Kept as its own small type on purpose: the service shares nothing with TaskFlow but the message contracts.
/// </remarks>
public sealed class JwtSettings
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    [Required]
    [MinLength(32)]
    public string Secret { get; set; } = string.Empty;

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(Secret));
}
