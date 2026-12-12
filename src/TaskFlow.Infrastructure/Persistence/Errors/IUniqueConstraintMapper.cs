using System.Data.Common;
using TaskFlow.Domain.Common;

namespace TaskFlow.Infrastructure.Persistence.Errors;

/// <summary>
/// Translates a database unique-constraint violation into the domain error for the field that collided.
/// </summary>
/// <remarks>
/// Handlers check uniqueness before saving, but two concurrent requests can both pass that check; the unique index then
/// rejects the loser. This mapper lets that race path answer with the same error as the pre-check, so clients see one
/// code per conflict whichever path caught it. Lives here so the API never needs a provider-specific reference.
/// </remarks>
public interface IUniqueConstraintMapper
{
    /// <summary>The error for the violated constraint, or <see langword="null"/> when it is not a known one.</summary>
    Error? TryMap(DbException exception);
}
