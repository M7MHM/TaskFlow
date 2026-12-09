using System.Collections.Frozen;
using System.Data.Common;
using Npgsql;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Tenants;
using TaskFlow.Domain.Users;

namespace TaskFlow.Infrastructure.Persistence.Errors;

/// <summary>PostgreSQL implementation of <see cref="IUniqueConstraintMapper"/>, keyed by index name.</summary>
internal sealed class NpgsqlUniqueConstraintMapper : IUniqueConstraintMapper
{
    // Index names as created by the catalog migrations (EF Core's IX_{Table}_{Column} convention).
    // UniqueConstraintTests race real requests against both indexes, so a renamed index fails a test.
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
