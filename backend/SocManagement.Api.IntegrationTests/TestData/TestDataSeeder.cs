using System.Collections.Concurrent;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.TestData;

public static class TestDataSeeder
{
    private static readonly ConcurrentDictionary<string, string> PasswordHashes = new();

    public static async Task SeedAsync(SocDbContext context, IServiceProvider services)
    {
        var data = TestDataSet.Current;
        var protector = services.GetRequiredService<IDataProtectionProvider>().CreateProtector("SocManagement.MfaSecrets.v1");
        var roles = await context.Roles.Include(role => role.Permissions).ToDictionaryAsync(role => role.Key);
        var permissions = await context.Permissions.ToDictionaryAsync(permission => permission.Key);

        foreach (var (role, keys) in data.RolePermissions)
        {
            roles[role].Permissions = keys.Select(key => permissions[key]).ToList();
        }

        var customers = data.Customers.ToDictionary(name => name, name => new Customer { Name = name, Status = CustomerStatus.Active });
        context.Customers.AddRange(customers.Values);

        foreach (var account in data.Accounts)
        {
            context.Users.Add(new User
            {
                Id = Guid.NewGuid(),
                Name = account.Name,
                Email = account.Email,
                PasswordHash = PasswordHashes.GetOrAdd(account.Password,
                    password => new PasswordHasher<User>().HashPassword(new User(), password)),
                AccessRole = roles[account.Role],
                DirectPermissions = account.DirectPermissions.Select(key => permissions[key]).ToList(),
                Status = account.Status,
                MfaEnabled = account.MfaEnabled,
                MfaConfirmed = account.MfaSecret is not null,
                MfaSecret = account.MfaSecret is null ? null : protector.Protect(account.MfaSecret),
                Customer = account.Customer is null ? null : customers[account.Customer],
                TenantAccesses = account.CustomerAccess.Select(access => new TenantAccess
                {
                    Customer = customers[access.Customer],
                    AccessLevel = access.AccessLevel,
                    GrantedAt = DateTime.UtcNow.AddDays(-30),
                    ExpiresAt = access.Expired ? DateTime.UtcNow.AddDays(-1) : null
                }).ToList()
            });
        }

        await context.SaveChangesAsync();
    }
}
