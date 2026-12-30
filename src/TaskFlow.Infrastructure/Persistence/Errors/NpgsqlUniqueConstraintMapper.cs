using System.Collections.Frozen;
using System.Data.Common;
using Npgsql;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Tenants;
using TaskFlow.Domain.Users;

namespace TaskFlow.Infrastructure.Persistence.Errors;

internal sealed class NpgsqlUniqueConstraintMapper : IUniqueConstraintMapper
{
    internal const string TenantSlugIndex = "IX_Tenants_Slug";
    internal const string UserEmailIndex = "IX_Users_Email";

    private const string UniqueViolationSqlState = PostgresErrorCodes.UniqueViolation;

    private static readonly FrozenDictionary<string, Error> ErrorsByConstraint = new Dictionary<string, Error>
    {
        [TenantSlugIndex] = TenantErrors.SlugAlreadyTaken,
        [UserEmailIndex] = UserErrors.EmailAlreadyInUse,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public Error? TryMap(DbException exception) =>
        exception is PostgresException { SqlState: UniqueViolationSqlState, ConstraintName: { } constraint }
        && ErrorsByConstraint.TryGetValue(constraint, out var error)
            ? error
            : null;
}
