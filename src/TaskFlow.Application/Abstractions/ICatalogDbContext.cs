using Microsoft.EntityFrameworkCore;
using TaskFlow.Domain.Tenants;
using TaskFlow.Domain.Users;

namespace TaskFlow.Application.Abstractions;

public interface ICatalogDbContext
{
    DbSet<Tenant> Tenants { get; }

    DbSet<User> Users { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
