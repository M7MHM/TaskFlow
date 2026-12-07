using Microsoft.EntityFrameworkCore;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Abstractions;

public interface ITenantDbContext
{
    DbSet<Project> Projects { get; }

    DbSet<TaskItem> Tasks { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
