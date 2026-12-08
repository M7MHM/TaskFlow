using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Users;

public static class UserErrors
{
    public static readonly Error NotFound =
        Error.NotFound("User.NotFound", "The user was not found.");

    public static readonly Error EmailEmpty =
        Error.Validation("User.EmailEmpty", "Email is required.");

    public static readonly Error EmailTooLong =
        Error.Validation("User.EmailTooLong", $"Email must be at most {Email.MaxLength} characters.");

    public static readonly Error EmailAlreadyInUse =
        Error.Conflict("User.EmailAlreadyInUse", "This email is already in use.");

    public static readonly Error EmailInvalidFormat =
        Error.Validation("User.EmailInvalidFormat", "Email format is invalid.");

    public static readonly Error FullNameEmpty =
        Error.Validation("User.FullNameEmpty", "Full name is required.");

    public static readonly Error FullNameTooLong =
        Error.Validation("User.FullNameTooLong", $"Full name must be at most {User.FullNameMaxLength} characters.");
}
