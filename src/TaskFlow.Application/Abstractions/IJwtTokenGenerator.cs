using TaskFlow.Domain.Users;

namespace TaskFlow.Application.Abstractions;

public interface IJwtTokenGenerator
{
    string Generate(Guid userId, Guid tenantId, string email, UserRole role);
}
