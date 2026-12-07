using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Tenancy
{
    internal sealed class TenantProvider : ITenantProvider, ITenantSetter
    {
        private Guid? _tenantId;

        public bool HasTenant => _tenantId.HasValue;

        public Guid TenantId =>
            _tenantId ?? throw new InvalidOperationException(
                "Tenant has not been resolved for this request.");

        public void SetTenant(Guid tenantId)
        {
            if (tenantId == Guid.Empty)
                throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));

            if (_tenantId.HasValue && _tenantId.Value != tenantId)
                throw new InvalidOperationException("Tenant is already set for this request.");

            _tenantId = tenantId;
        }
    }
}