using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Moq;
using Xunit;

namespace MMNextPOS.WinForms.Tests
{
    public sealed class ExpenseSummaryNavigationTests
    {
        [Theory]
        [InlineData(true, "Admin", true, false, true)]
        [InlineData(true, "Manager", true, false, true)]
        [InlineData(true, "Cashier", true, false, false)]
        [InlineData(false, "Manager", true, false, false)]
        [InlineData(true, "Admin", false, false, false)]
        [InlineData(true, "Admin", true, true, false)]
        public void HasExpenseSummaryNavigationAccess_RequiresAuthenticatedActiveAdminOrManager(
            bool isAuthenticated,
            string roleCode,
            bool isActive,
            bool isDeleted,
            bool expected)
        {
            var session = new Mock<IUserSession>();
            session.SetupGet(userSession => userSession.IsAuthenticated).Returns(isAuthenticated);
            session.SetupGet(userSession => userSession.Roles).Returns(new[]
            {
                new Role { Code = roleCode, IsActive = isActive, IsDeleted = isDeleted }
            });

            Assert.Equal(expected, MainForm.HasExpenseSummaryNavigationAccess(session.Object));
        }
    }
}
