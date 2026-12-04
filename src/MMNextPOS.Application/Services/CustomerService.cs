using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class CustomerService : ICustomerService
    {
        private readonly ICustomerRepository _customerRepo;
        private readonly IMenuRoleService _menuRoleService;
        private readonly IUserSession _userSession;

        public CustomerService(ICustomerRepository customerRepo, IMenuRoleService menuRoleService, IUserSession userSession)
        {
            _customerRepo = customerRepo ?? throw new ArgumentNullException(nameof(customerRepo));
            _menuRoleService = menuRoleService ?? throw new ArgumentNullException(nameof(menuRoleService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        public Task<Customer> AddAsync(Customer customer, CancellationToken cancellationToken = default)
        {
            return _customerRepo.AddAsync(customer, cancellationToken);
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            if (!_userSession.IsAuthenticated || _userSession.Roles == null)
            {
                throw new UnauthorizedAccessException("The current user is not allowed to delete customers.");
            }

            var roleIds = _userSession.Roles
                .Where(role => role.Id > 0 && role.IsActive && !role.IsDeleted)
                .Select(role => role.Id)
                .ToHashSet();
            if (roleIds.Count == 0)
            {
                throw new UnauthorizedAccessException("The current user is not allowed to delete customers.");
            }

            var menuRoles = await _menuRoleService.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var hasDeleteGrant = menuRoles.Any(permission =>
                !permission.IsDeleted
                && permission.CanDelete
                && roleIds.Contains(permission.RoleId)
                && string.Equals(permission.MenuCode, "CUSTOMER", StringComparison.OrdinalIgnoreCase));
            if (!hasDeleteGrant)
            {
                throw new UnauthorizedAccessException("The current user is not allowed to delete customers.");
            }

            await _customerRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _customerRepo.GetAllAsync(cancellationToken);
        }

        public Task<Customer?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _customerRepo.GetByIdAsync(id, cancellationToken);
        }

        public Task UpdateAsync(Customer customer, CancellationToken cancellationToken = default)
        {
            return _customerRepo.UpdateAsync(customer, cancellationToken);
        }
    }
}
