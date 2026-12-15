using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;

namespace SocManagement.Api.Services;

public interface ITenantService
{
    Task<List<int>> GetAllowedCustomerIdsAsync(Guid userId);

    Task<List<CustomerDto>?> GetCustomersForUserAsync(Guid userId);

    Task<TenantAccessResult> GrantAsync(Guid userId, int customerId, AccessLevel accessLevel = AccessLevel.ReadOnly);

    Task<bool> RevokeAsync(Guid userId, int customerId);
}

public enum TenantAccessResult
{
    Granted,
    UserNotFound,
    CustomerNotFound,
    NotAnEmployee
}