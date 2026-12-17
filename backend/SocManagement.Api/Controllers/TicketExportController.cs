using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/tickets")]
public class TicketExportController : ControllerBase
{
    private const int MaxExportRows = 5000;

    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;

    public TicketExportController(SocDbContext context, ICustomerScope customerScope, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
    }

    [HttpGet("export")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<IActionResult> ExportCsv([FromQuery] TicketFilterDto filter, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(filter.Status) && !TicketStatuses.All.Contains(filter.Status))
        {
            return BadRequest($"Status must be {string.Join(", ", TicketStatuses.All)}.");
        }

        if (filter.From > filter.To)
        {
            return BadRequest("From must be before to.");
        }

        if (filter.CustomerId.HasValue)
        {
            if (!await _context.Customers.AnyAsync(c => c.Id == filter.CustomerId.Value, cancellationToken))
            {
                return NotFound();
            }

            if (!await _customerScope.CanAccessAsync(User, filter.CustomerId.Value))
            {
                return Forbid();
            }
        }

        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        IQueryable<Ticket> query = _context.Tickets.AsNoTracking();

        if (allowed != null)
        {
            query = query.Where(t => allowed.Contains(t.CustomerId));
        }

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
            var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            query = query.Where(t => t.AssignedUserId == userId);
        }

        var tickets = await query
            .OrderBy(t => t.Id)
            .Take(MaxExportRows)
            .Select(t => new
            {
                t.Id,
                t.Title,
                CustomerName = t.Customer.Name,
                t.Status,
                t.Priority,
                t.Severity,
                t.Tier,
                AssignedUserName = t.AssignedUser != null ? t.AssignedUser.Name : string.Empty,
                AlertCount = t.Alerts.Count,
                t.CreatedAt,
                t.ClosedAt
            })
            .ToListAsync(cancellationToken);

        var csv = new StringBuilder();
        csv.AppendLine("Case,Title,Customer,Status,Priority,Severity,Tier,Assigned to,Alerts,Created (UTC),Closed (UTC)");
        foreach (var ticket in tickets)
        {
            var cells = new List<string>
            {
                Csv(AuditTargets.CaseReference(ticket.Id)),
                Csv(ticket.Title),
                Csv(ticket.CustomerName),
                Csv(ticket.Status),
                Csv(ticket.Priority),
                Csv(ticket.Severity.ToString()),
                Csv(ticket.Tier.ToString()),
                Csv(ticket.AssignedUserName),
                Csv(ticket.AlertCount.ToString()),
                Csv(ticket.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss")),
                Csv(ticket.ClosedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? string.Empty)
            };
            csv.AppendLine(string.Join(',', cells));
        }

        await _audit.WriteAsync(new AuditEvent(AuditCategory.Case, AuditActions.CasesExported)
        {
            TargetType = AuditTargets.Case,
            TargetName = "Case list",
            CustomerId = filter.CustomerId,
            Details = $"{tickets.Count} cases exported as CSV"
        }, cancellationToken);

        // GetPreamble geeft de BOM, zodat Excel de tekens goed leest
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(bytes, "text/csv", $"cases-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
    }

    private static string Csv(string value)
    {
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && "=+-@\t\r|%".Contains(trimmed[0]))
        {
            value = "'" + value;
        }

        value = value.Replace("\r", " ").Replace("\n", " ");
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
