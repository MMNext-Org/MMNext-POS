using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class ReportMenusServiceTests
    {
        [Fact]
        public async Task MenuWrites_AuditAuthenticatedSessionActor()
        {
            const int actorId = 704;
            const string actorName = "leo";
            var created = new ReportMenus { Id = 41, Code = "NEW_REPORT", Name = "New report" };
            var existing = new ReportMenus { Id = 31, Code = "OLD_REPORT", Name = "Old report" };
            var repository = new Mock<IReportMenusRepository>();
            repository
                .Setup(repo => repo.AddAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(created);
            repository
                .Setup(repo => repo.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            repository
                .Setup(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            repository
                .Setup(repo => repo.DeleteIfNotDeletedAsync(existing.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var auditService = new Mock<IAuditService>();
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = actorId, Username = actorName }
            };
            var service = new ReportMenusService(repository.Object, auditService.Object, userSession);

            await service.AddAsync(new ReportMenus { Code = created.Code, Name = created.Name });
            await service.UpdateAsync(new ReportMenus { Id = existing.Id, Code = "UPDATED_REPORT", Name = "Updated report" });
            await service.DeleteAsync(existing.Id);

            auditService.Verify(audit => audit.LogAsync(
                nameof(ReportMenus), created.Id, "Create", It.IsAny<object>(), It.IsAny<object>(),
                actorId, actorName, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            auditService.Verify(audit => audit.LogAsync(
                nameof(ReportMenus), existing.Id, "Update", It.IsAny<object>(), It.IsAny<object>(),
                actorId, actorName, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            auditService.Verify(audit => audit.LogAsync(
                nameof(ReportMenus), existing.Id, "Delete", It.IsAny<object>(), It.IsAny<object>(),
                actorId, actorName, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.UpdateAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            repository.Verify(repo => repo.DeleteIfNotDeletedAsync(existing.Id, It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.DeleteAsync(existing.Id, It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task UpdateAsync_MenuDeletedAfterItWasLoaded_DoesNotResurrectOrAudit(bool deletedMenuIsReturned)
        {
            const int menuId = 81;
            var repository = new Mock<IReportMenusRepository>();
            ReportMenus? lookupResult = deletedMenuIsReturned
                ? new ReportMenus { Id = menuId, IsDeleted = true }
                : null;
            repository
                .Setup(repo => repo.GetByIdAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(lookupResult);
            var auditService = new Mock<IAuditService>();
            var service = new ReportMenusService(repository.Object, auditService.Object, new UserSession());
            var staleEdit = new ReportMenus { Id = menuId, Code = "STALE", Name = "Stale edit" };

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.UpdateAsync(staleEdit));

            repository.Verify(repo => repo.UpdateAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            repository.Verify(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_MenuDeletedAfterLookup_DoesNotResurrectOrAudit()
        {
            const int menuId = 82;
            var repository = new Mock<IReportMenusRepository>();
            repository
                .Setup(repo => repo.GetByIdAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ReportMenus { Id = menuId, Code = "ACTIVE", Name = "Active before concurrent delete" });
            repository
                .Setup(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            var auditService = new Mock<IAuditService>();
            var service = new ReportMenusService(repository.Object, auditService.Object, new UserSession());

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.UpdateAsync(
                new ReportMenus { Id = menuId, Code = "STALE", Name = "Stale edit" }));

            repository.Verify(repo => repo.UpdateIfNotDeletedAsync(
                It.Is<ReportMenus>(menu => menu.Id == menuId && !menu.IsDeleted), It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.UpdateAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteAsync_MissingMenu_DoesNotDeleteOrAudit()
        {
            const int menuId = 83;
            var repository = new Mock<IReportMenusRepository>();
            repository
                .Setup(repo => repo.GetByIdAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((ReportMenus?)null);
            var auditService = new Mock<IAuditService>();
            var service = new ReportMenusService(repository.Object, auditService.Object, new UserSession());

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DeleteAsync(menuId));

            repository.Verify(repo => repo.DeleteAsync(menuId, It.IsAny<CancellationToken>()), Times.Never);
            repository.Verify(repo => repo.DeleteIfNotDeletedAsync(menuId, It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteAsync_MenuDeletedAfterLookup_DoesNotAuditSecondDelete()
        {
            const int menuId = 84;
            var repository = new Mock<IReportMenusRepository>();
            repository
                .Setup(repo => repo.GetByIdAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ReportMenus { Id = menuId, Code = "ACTIVE", Name = "Active before concurrent delete" });
            repository
                .Setup(repo => repo.DeleteIfNotDeletedAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            var auditService = new Mock<IAuditService>();
            var service = new ReportMenusService(repository.Object, auditService.Object, new UserSession());

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DeleteAsync(menuId));

            repository.Verify(repo => repo.DeleteIfNotDeletedAsync(menuId, It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.DeleteAsync(menuId, It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
