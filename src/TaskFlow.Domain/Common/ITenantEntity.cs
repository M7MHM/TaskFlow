using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TaskFlow.Domain.Common
{
    public interface ITenantEntity
    {
        Guid TenantId { get; }
        void SetTenant(Guid TenantId);
    }
}