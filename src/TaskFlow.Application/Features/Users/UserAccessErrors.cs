using TaskFlow.Domain.Common;

namespace TaskFlow.Application.Features.Users;

public static class UserAccessErrors
{
    public static readonly Error AddMemberForbidden =
        Error.Forbidden("User.AddMemberForbidden", "Only administrators can add members.");
}
