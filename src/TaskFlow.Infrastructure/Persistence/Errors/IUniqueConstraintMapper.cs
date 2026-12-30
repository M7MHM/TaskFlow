using System.Data.Common;
using TaskFlow.Domain.Common;

namespace TaskFlow.Infrastructure.Persistence.Errors;

public interface IUniqueConstraintMapper
{
    Error? TryMap(DbException exception);
}
