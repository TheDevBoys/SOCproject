using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/search")]
public class SearchController : ControllerBase
{
    private const int MaxResults = 10;

    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;

    public SearchController(SocDbContext context, ICustomerScope customerScope)
    {
        _context = context;
        _customerScope = customerScope;
    }

    [HttpGet]
    public async Task<ActionResult<SearchResultDto>> Search([FromQuery] string? q)
    {
        var search = (q ?? string.Empty).Trim();

        if (search.Length < 2)
        {
            return BadRequest("Search text must be at least 2 characters.");
        }

        if (search.Length > SearchLimits.MaxLength)
        {
            return BadRequest(SearchLimits.TooLongMessage);
        }

        // HasClaim kijkt of de ingelogde gebruiker dit recht heeft
        var canReadAlerts = User.HasClaim(Permissions.ClaimType, Permissions.Alerts.Read);
        var canReadCases = User.HasClaim(Permissions.ClaimType, Permissions.Tickets.Read);

        if (!canReadAlerts && !canReadCases)
        {
            return Forbid();
        }

        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        // int.TryParse kijkt of de zoektekst een getal is, zodat je ook op id kunt zoeken
        var isAlertId = int.TryParse(WithoutPrefix(search, "ALR-"), out var alertId);
        var isCaseId = int.TryParse(WithoutPrefix(search, "CASE-"), out var caseId);

        var result = new SearchResultDto { Query = search };

        if (canReadAlerts)
        {
            IQueryable<Alert> alerts = _context.Alerts;

            if (allowed != null)
            {
                alerts = alerts.Where(a => allowed.Contains(a.CustomerId));
            }

            var observableAlertIds = await alerts
                .Where(a => a.Observables.Any(o => o.Value.StartsWith(search)))
                .OrderByDescending(a => a.Timestamp)
                .Take(MaxResults)
                .Select(a => a.Id)
                .ToListAsync();

            result.Alerts = await alerts
                .Where(a =>
                    a.Title.Contains(search) ||
                    a.SourceDetail.Contains(search) ||
                    observableAlertIds.Contains(a.Id) ||
                    (isAlertId && a.Id == alertId))
                .OrderByDescending(a => a.Timestamp)
                .Take(MaxResults)
                .Select(a => new SearchAlertDto
                {
                    Id = a.Id,
                    Title = a.Title,
                    Severity = a.Severity,
                    Status = a.Status,
                    SourceDetail = a.SourceDetail,
                    CustomerName = a.Customer.Name,
                    Timestamp = a.Timestamp
                })
                .ToListAsync();
        }

        if (canReadCases)
        {
            IQueryable<Ticket> tickets = _context.Tickets;
            var observables = _context.Observables.Where(o => o.TicketId != null);

            if (allowed != null)
            {
                tickets = tickets.Where(t => allowed.Contains(t.CustomerId));
                observables = observables.Where(o => allowed.Contains(o.Ticket!.CustomerId));
            }

            var observableCaseIds = await tickets
                .Where(t => t.Alerts.Any(a => a.Observables.Any(o => o.Value.StartsWith(search))))
                .OrderByDescending(t => t.CreatedAt)
                .Take(MaxResults)
                .Select(t => t.Id)
                .ToListAsync();

            result.Cases = await tickets
                .Where(t =>
                    t.Title.Contains(search) ||
                    t.Description.Contains(search) ||
                    observableCaseIds.Contains(t.Id) ||
                    (isCaseId && t.Id == caseId))
                .OrderByDescending(t => t.CreatedAt)
                .Take(MaxResults)
                .Select(t => new SearchCaseDto
                {
                    Id = t.Id,
                    Title = t.Title,
                    Severity = t.Severity,
                    Status = t.Status,
                    CustomerName = t.Customer.Name,
                    CreatedAt = t.CreatedAt
                })
                .ToListAsync();

            result.Observables = await observables
                .Where(o => o.Value.Contains(search))
                .OrderByDescending(o => o.CreatedAt)
                .Take(MaxResults)
                .Select(o => new SearchObservableDto
                {
                    Id = o.Id,
                    Type = o.Type,
                    Value = o.Value,
                    Verdict = o.Verdict,
                    TicketId = o.TicketId!.Value,
                    TicketTitle = o.Ticket!.Title,
                    CustomerName = o.Ticket.Customer.Name
                })
                .ToListAsync();
        }

        return Ok(result);
    }

    private static string WithoutPrefix(string search, string prefix) =>
        search.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? search[prefix.Length..] : search;
}
