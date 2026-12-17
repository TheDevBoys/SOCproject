using System.Security.Claims;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public static class TicketFilters
{
    public static string? Validate(TicketFilterDto filter)
    {
        if (!string.IsNullOrWhiteSpace(filter.Status) && !TicketStatuses.All.Contains(filter.Status))
        {
            return $"Status must be {string.Join(", ", TicketStatuses.All)}.";
        }

        if (filter.From > filter.To)
        {
            return "From must be before to.";
        }

        return null;
    }

    public static async Task<IQueryable<Ticket>> ApplyAsync(IQueryable<Ticket> query, TicketFilterDto filter,
        ICustomerScope customerScope, ClaimsPrincipal user)
    {
        // Welke klanten mag deze gebruiker zien? (null = alle)
        var allowed = await customerScope.GetAllowedCustomerIdsAsync(user);

        if (allowed != null)
        {
            // Contains wordt in SQL: WHERE CustomerId IN (1, 4, 7)
            query = query.Where(t => allowed.Contains(t.CustomerId));
        }

        // De filters komen bovenop de klantscheiding: filteren op een klant zonder toegang geeft een lege lijst.
        if (filter.CustomerId.HasValue)
        {
            query = query.Where(t => t.CustomerId == filter.CustomerId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            query = query.Where(t => t.Status == filter.Status);
        }

        if (filter.Priority.HasValue)
        {
            var priority = filter.Priority.Value.ToString();
            query = query.Where(t => t.Priority == priority);
        }

        if (filter.From.HasValue)
        {
            query = query.Where(t => t.CreatedAt >= filter.From.Value);
        }

        if (filter.To.HasValue)
        {
            query = query.Where(t => t.CreatedAt <= filter.To.Value);
        }

        if (filter.AssignedToMe)
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            query = query.Where(t => t.AssignedUserId == userId);
        }

        return query;
    }
}
