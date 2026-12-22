using System;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class TenantIsolationTests : IDisposable
    {
        public TenantIsolationTests() => TenantContext.ResetCurrent();
        public void Dispose() => TenantContext.ResetCurrent();

        [Fact]
        public void DefaultTenant_IsOne_WhenUnset()
        {
            Assert.Equal(TenantConstants.DefaultTenantId, TenantContext.CurrentTenantIdValue);
            Assert.Equal(1, new Category().TenantId);
            Assert.Equal(1, new SaleDetail().TenantId);
            Assert.Equal(1, new Product().TenantId);
        }

        [Fact]
        public void TenantContext_RejectsNonPositive_FallsBackToDefault()
        {
            TenantContext.CurrentTenantIdValue = 0;
            Assert.Equal(TenantConstants.DefaultTenantId, TenantContext.CurrentTenantIdValue);
            TenantContext.CurrentTenantIdValue = -5;
            Assert.Equal(TenantConstants.DefaultTenantId, TenantContext.CurrentTenantIdValue);
        }

        [Fact]
        public void UserSession_LoginSetsTenantFromUserTenantId_LogoutResets()
        {
            var session = new UserSession();
            session.CurrentUser = new User { Id = 7, TenantId = 42, CompanyId = 99 };
            Assert.Equal(42, TenantContext.CurrentTenantIdValue);

            session.Clear();
            Assert.Equal(TenantConstants.DefaultTenantId, TenantContext.CurrentTenantIdValue);
        }

        [Fact]
        public void UserSession_DefaultTenantUser_UsesDefaultTenant()
        {
            var session = new UserSession();
            session.CurrentUser = new User { Id = 7, CompanyId = null };
            Assert.Equal(TenantConstants.DefaultTenantId, TenantContext.CurrentTenantIdValue);
        }
    }
}
