using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TaskFlow.Application.Abstractions
{
    public interface ITenantProvider
    {
        Guid TenantId { get; }
        bool HasTenant { get; }
    }

    public interface ITenantSetter
    {
        void SetTenant(Guid tenantId);
    }
}