namespace TaskFlow.Application.Features.Auth;

public sealed record AuthResponse(string AccessToken, Guid UserId, Guid TenantId, string Email, string Role);
